using System.Net;
using Microsoft.AspNetCore.Mvc;
using Pressing.Client;
using Pressing.Web.Infrastructure;
using Pressing.Web.Models;

namespace Pressing.Web.Controllers;

public sealed class HomeController : Controller
{
    private readonly PortalApi _portal;
    private readonly ShopDirectory _shop;
    private readonly ILogger<HomeController> _logger;

    public HomeController(PortalApi portal, ShopDirectory shop, ILogger<HomeController> logger)
    {
        _portal = portal;
        _shop = shop;
        _logger = logger;
    }

    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct) =>
        View(new HomeViewModel(await _shop.GetAsync(ct)));

    /// <summary>Logo de l'enseigne (marque blanche), mis en cache par le navigateur grâce au paramètre de version.</summary>
    [HttpGet("marque/logo")]
    public async Task<IActionResult> Logo(string? v, CancellationToken ct)
    {
        BrandingInfo branding = await _shop.GetBrandingAsync(ct);
        if (branding.LogoVersion is null) return NotFound();
        byte[]? bytes = await _shop.GetLogoAsync(branding.LogoVersion, ct);
        if (bytes is null || bytes.Length == 0) return NotFound();
        Response.Headers.CacheControl = "public, max-age=604800";
        bool png = bytes.Length > 3 && bytes[0] == 0x89 && bytes[1] == 0x50;
        return File(bytes, png ? "image/png" : "image/jpeg");
    }

    [HttpGet("tarifs")]
    public async Task<IActionResult> Tarifs(CancellationToken ct) =>
        View(new TarifsViewModel(await _shop.GetAsync(ct)));

    [HttpGet("suivi")]
    public async Task<IActionResult> Suivi(string? ticket, string? phone, CancellationToken ct)
    {
        var vm = new SuiviViewModel { Ticket = (ticket ?? "").Trim(), Phone = (phone ?? "").Trim() };
        // Première ouverture : aucun paramètre dans l'URL. Une recherche avec des champs vides
        // envoie bien ?ticket=&phone= : ASP.NET lie alors ces valeurs vides à null, mais les clés existent.
        if (!Request.Query.ContainsKey("ticket") && !Request.Query.ContainsKey("phone")) return View(vm);

        if (string.IsNullOrEmpty(vm.Ticket) && string.IsNullOrEmpty(vm.Phone))
        {
            vm.Searched = true;
            vm.Error = SuiviViewModel.RequiredMessage;
            return View(vm);
        }

        vm.Searched = true;
        if (string.IsNullOrEmpty(vm.Ticket) || string.IsNullOrEmpty(vm.Phone))
        {
            vm.Error = SuiviViewModel.PartialMessage;
            return View(vm);
        }

        try
        {
            vm.Result = await _portal.Api.TrackOrderAsync(vm.Ticket.ToUpperInvariant(), vm.Phone, ct);
        }
        catch (ApiException ex) when (ex.StatusCode is not (HttpStatusCode.ServiceUnavailable or HttpStatusCode.PaymentRequired) && !ex.IsUnauthorized)
        {
            // Un 500 peut contenir un détail technique : on ne l'affiche pas, on le journalise seulement.
            vm.Error = (int)ex.StatusCode >= 500
                ? "Un incident imprévu s'est produit de notre côté. Réessayez dans un instant."
                : ex.Message;
            if ((int)ex.StatusCode >= 500)
                _logger.LogError(ex, "Erreur API sur le suivi {Ticket} : {Detail}", vm.Ticket, ex.Detail ?? ex.Message);
        }
        return View(vm);
    }

    [HttpGet("contact")]
    public async Task<IActionResult> Contact(CancellationToken ct) =>
        View(RetryForm.Restore(TempData, new ContactViewModel { Shop = await _shop.GetShopAsync(ct) }));

    [HttpPost("contact")]
    public async Task<IActionResult> Contact(ContactForm form, CancellationToken ct)
    {
        // Champ piège rempli : on fait semblant que tout va bien.
        if (!string.IsNullOrEmpty(form.Website))
        {
            TempData["Success"] = "Merci, votre message a bien été envoyé.";
            return RedirectToAction(nameof(Contact));
        }

        if (ModelState.IsValid)
        {
            try
            {
                var message = await _portal.Api.SendContactAsync(
                    form.Name.Trim(), form.Email.Trim(), string.IsNullOrWhiteSpace(form.Phone) ? null : form.Phone.Trim(),
                    form.Message.Trim(), ct);
                TempData["Success"] = string.IsNullOrWhiteSpace(message)
                    ? "Merci, votre message a bien été envoyé. Nous vous répondons très vite."
                    : message;
                return RedirectToAction(nameof(Contact));
            }
            catch (ApiException ex) when (ex.StatusCode == HttpStatusCode.ServiceUnavailable)
            {
                ModelState.AddModelError("", "Le service est temporairement indisponible. Votre message est conservé dans le formulaire ; vous pouvez réessayer.");
            }
            catch (ApiException ex) when (ex.StatusCode != HttpStatusCode.ServiceUnavailable && !ex.IsUnauthorized)
            {
                ModelState.AddModelError("", ex.Message);
            }
        }

        return View(new ContactViewModel { Form = form, Shop = await _shop.GetShopAsync(ct) });
    }

    [HttpGet("desabonnement")]
    public async Task<IActionResult> Desabonnement(string? token, CancellationToken ct)
    {
        var vm = new UnsubscribeViewModel { Token = token ?? "" };
        if (string.IsNullOrWhiteSpace(token)) return View(vm);

        try
        {
            vm.Active = (await _portal.Api.GetUnsubscribeStatusAsync(token, ct))?.Active;
        }
        catch (ApiException ex) when (ex.StatusCode == HttpStatusCode.BadRequest)
        {
            vm.Active = null;
        }
        return View(vm);
    }

    [HttpPost("desabonnement")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Desabonnement(UnsubscribeViewModel form, CancellationToken ct)
    {
        var vm = new UnsubscribeViewModel { Token = form.Token ?? "" };
        try
        {
            vm.Done = await _portal.Api.UnsubscribeAsync(vm.Token, ct);
            vm.Active = false;
        }
        catch (ApiException ex) when (ex.StatusCode == HttpStatusCode.BadRequest)
        {
            vm.Active = null;
        }
        return View(vm);
    }

    // Enquête de satisfaction : lien reçu par WhatsApp ou e-mail 2 h après le retrait (jeton signé de 14 jours).
    [HttpGet("avis")]
    public async Task<IActionResult> Avis(string? token, CancellationToken ct)
    {
        var vm = new AvisViewModel { Token = token ?? "" };
        if (string.IsNullOrWhiteSpace(token)) return View(vm);

        try
        {
            vm.Form = await _portal.Api.GetFeedbackFormAsync(token, ct);
        }
        catch (ApiException ex) when (ex.StatusCode == HttpStatusCode.BadRequest)
        {
            vm.Form = null;
        }
        return View(vm);
    }

    [HttpPost("avis")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Avis(AvisViewModel posted, CancellationToken ct)
    {
        var vm = new AvisViewModel { Token = posted.Token ?? "", Note = posted.Note, Comment = posted.Comment };
        try
        {
            vm.Form = await _portal.Api.GetFeedbackFormAsync(vm.Token, ct);
            if (vm.Form is { AlreadyAnswered: false })
            {
                vm.Done = await _portal.Api.SubmitFeedbackAsync(vm.Token, posted.Note ?? 0, posted.Comment, ct);
            }
        }
        catch (ApiException ex) when (ex.StatusCode == HttpStatusCode.BadRequest)
        {
            // Lien invalide (Form reste nul) ou saisie refusée (note, longueur) : message de l'API, formulaire conservé.
            vm.Error = vm.Form is null ? null : ex.Message;
        }
        catch (ApiException ex) when (ex.StatusCode == HttpStatusCode.Conflict)
        {
            vm.Form = vm.Form is null ? null : vm.Form with { AlreadyAnswered = true };
        }
        return View(vm);
    }

    [HttpGet("mentions-legales")]
    public async Task<IActionResult> MentionsLegales(CancellationToken ct) =>
        View(await _shop.GetShopAsync(ct));

    [HttpGet("erreur/{code:int}")]
    [HttpPost("erreur/{code:int}")]
    [IgnoreAntiforgeryToken]
    public IActionResult Erreur(int code)
    {
        Response.StatusCode = code is >= 400 and <= 599 ? code : 500;
        return code switch
        {
            404 => View("NotFound"),
            _ => View("Error", new ErrorViewModel(code, null))
        };
    }
}
