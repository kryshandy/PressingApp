using System.Net;
using Microsoft.AspNetCore.Mvc;
using Pressing.Client;
using Pressing.Core.Dtos;
using Pressing.Web.Infrastructure;
using Pressing.Web.Models;

namespace Pressing.Web.Controllers;

/// <summary>
/// « Scannez pour payer le solde » : adresse stable du QR du reçu PDF. Le jeton signé (type « pay », 30 jours) désigne
/// une seule commande ; le paiement se crée à la validation du formulaire, pas à l'ouverture de la page.
/// </summary>
public sealed class PayController : Controller
{
    private readonly PortalApi _portal;

    public PayController(PortalApi portal) => _portal = portal;

    private async Task<PayLinkViewModel> LoadAsync(string token, string? error, CancellationToken ct)
    {
        try
        {
            PayLinkInfoDto? info = await _portal.Api.GetPayLinkInfoAsync(token, ct);
            var config = info is { CanPay: true } ? await _portal.Api.GetOnlinePaymentConfigAsync(ct) : null;
            return new PayLinkViewModel(token, info, error, config?.Simulated == true);
        }
        catch (ApiException ex) when (ex.StatusCode == HttpStatusCode.BadRequest)
        {
            return new PayLinkViewModel(token, null, null);
        }
    }

    private void NoCache()
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers["Referrer-Policy"] = "no-referrer";
    }

    [HttpGet("payer/{token}")]
    public async Task<IActionResult> Pay(string token, CancellationToken ct)
    {
        NoCache();
        return View(await LoadAsync(token, null, ct));
    }

    [HttpPost("payer/{token}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Start(string token, string? provider, CancellationToken ct)
    {
        NoCache();
        try
        {
            var started = await _portal.Api.StartPayLinkAsync(token, provider, ct)
                ?? throw new ApiException(HttpStatusCode.BadGateway, "Réponse vide.");
            var payment = await _portal.Api.GetPayLinkPaymentAsync(token, started.Id, ct);
            if (payment is null) return NotFound();

            if (payment.NeedsManualConfirmation)
                return View("SasPayLink", new SasPayLinkViewModel(payment.TicketNumber, payment.Amount, started.PayUrl, payment.Id, token));

            // Page intermédiaire : la CSP (form-action 'self') interdit de rediriger la réponse d'un formulaire vers un
            // autre domaine, une redirection de page est permise.
            if (!Uri.TryCreate(started.PayUrl, UriKind.Absolute, out var target) ||
                (target.Scheme != Uri.UriSchemeHttps && target.Scheme != Uri.UriSchemeHttp))
                return Redirect($"/payer/retour/{started.Id}?t={Uri.EscapeDataString(token)}");

            ViewData["Refresh"] = "0;url=" + target.AbsoluteUri;
            return View("GoToPayment", target.AbsoluteUri);
        }
        catch (ApiException ex) when (ex.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound)
        {
            return View("Pay", await LoadAsync(token, ex.Message, ct));
        }
    }

    [HttpGet("payer/retour/{id:int}")]
    public async Task<IActionResult> Return(int id, [FromQuery(Name = "t")] string? token, CancellationToken ct)
    {
        NoCache();
        PayLinkPaymentDto? payment = null;
        try
        {
            if (!string.IsNullOrWhiteSpace(token)) payment = await _portal.Api.GetPayLinkPaymentAsync(token, id, ct);
        }
        catch (ApiException ex) when (ex.StatusCode == HttpStatusCode.BadRequest)
        {
        }

        if (payment is null) return View("PayReturn", new PayLinkReturnViewModel(token ?? "", null, false));
        if (!payment.IsFinal) ViewData["Refresh"] = "5";
        var config = await _portal.Api.GetOnlinePaymentConfigAsync(ct);
        return View("PayReturn", new PayLinkReturnViewModel(token!, payment, config?.Simulated == true));
    }
}
