using Pressing.Api.Infrastructure;
using Pressing.Core.Licensing;
using Microsoft.EntityFrameworkCore;
using Pressing.Core.Data;
using Pressing.Core.Dtos;
using Pressing.Core.Entities;
using Pressing.Core.Options;
using Pressing.Core.Payments;
using Pressing.Core.Security;
using Pressing.Core.Services;

namespace Pressing.Api.Endpoints;

/// <summary>Paiement du solde en ligne (CamerPay) : espace client, webhook signé et suivi par le personnel.</summary>
public static class OnlinePaymentEndpoints
{
    public static IEndpointRouteBuilder MapOnlinePaymentEndpoints(this IEndpointRouteBuilder app)
    {
        var portal = app.MapGroup("/api/portal").WithTags("Paiement en ligne").RequireAuthorization("ClientOnly");

        portal.MapGet("/payments/config", (OnlinePaymentService payments) => Results.Ok(payments.GetConfig()));

        portal.MapPost("/orders/{id:int}/pay", async (
            int id,
            StartOnlinePaymentRequest? request,
            CurrentUser current,
            OnlinePaymentService payments,
            OnlinePaymentOptions options,
            CancellationToken ct) =>
        {
            if (!current.ClientId.HasValue) return Results.Unauthorized();
            if (!options.IsEnabled)
                return Results.Json(new { message = "Le paiement en ligne n'est pas disponible pour le moment." },
                    statusCode: StatusCodes.Status503ServiceUnavailable);

            StartOnlinePaymentResponse started = await payments.StartAsync(current.ClientId.Value, id, request, ct);
            return Results.Ok(new { payUrl = started.PayUrl, id = started.Id, status = started.Status });
        }).RequireLicenseFeature(LicenseFeatures.OnlinePayments);

        portal.MapGet("/payments/{id:int}", async (
            int id, bool? refresh, CurrentUser current, OnlinePaymentService payments, CancellationToken ct) =>
        {
            if (!current.ClientId.HasValue) return Results.Unauthorized();
            OnlinePaymentDto? dto = await payments.GetForClientAsync(current.ClientId.Value, id, refresh ?? true, ct);
            return dto is null ? Results.NotFound(new { message = "Paiement introuvable." }) : Results.Ok(dto);
        });

        // Webhook CamerPay : anonyme mais signé (HMAC-SHA256), limité en débit. Réponse rapide « OK » quand accepté.
        app.MapPost("/api/public/payments/camerpay/webhook", async (
            HttpRequest request,
            OnlinePaymentOptions options,
            OnlinePaymentService payments,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(options.WebhookSecret))
                return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);

            if (request.ContentLength is > 16_384 || !request.HasFormContentType)
                return Results.StatusCode(StatusCodes.Status400BadRequest);

            IFormCollection form = await request.ReadFormAsync(ct);
            string uuid = form["uuid"].ToString();
            string invoiceId = form["invoice_id"].ToString();
            string status = form["status"].ToString();
            string amount = form["amount"].ToString();
            string supplied = form["signature"].ToString();
            if (string.IsNullOrWhiteSpace(supplied)) supplied = request.Headers["X-CamerPay-Signature"].ToString();

            if (!CamerPaySignature.IsValid(options.WebhookSecret, uuid, invoiceId, status, amount, supplied))
                return Results.Unauthorized();

            bool known = await payments.HandleWebhookAsync(uuid, invoiceId, status, amount, Clean(form["failure_reason"].ToString()), ct);
            ILogger logger = loggerFactory.CreateLogger("OnlinePayments");
            if (known)
            {
                logger.LogInformation("Webhook CamerPay accepté pour la facture {Invoice} (statut {Status}).", Clean(invoiceId), Clean(status));
            }
            else
            {
                logger.LogWarning("Webhook CamerPay signé pour une facture inconnue ({Invoice}) : ignoré.", Clean(invoiceId));
            }

            return Results.Text("OK");
        }).WithTags("Public").RequireRateLimiting("webhook");

        // Webhook SasPay : anonyme mais signé (HMAC-SHA256 de « horodatage.corps brut », tolérance de 5 minutes), limité en
        // débit. Le contenu n'est jamais cru sur parole : un webhook valide déclenche la relecture du statut chez SasPay.
        app.MapPost("/api/public/payments/saspay/webhook", async (
            HttpRequest request,
            OnlinePaymentOptions options,
            OnlinePaymentService payments,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(options.SasPay.WebhookSecret))
                return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            if (request.ContentLength is > 65_536) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);

            using var buffer = new MemoryStream();
            await request.Body.CopyToAsync(buffer, ct);
            if (buffer.Length > 65_536) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
            byte[] raw = buffer.ToArray();

            if (!SasPaySignature.IsValid(options.SasPay.WebhookSecret, request.Headers[SasPaySignature.TimestampHeader].ToString(),
                    raw, request.Headers[SasPaySignature.SignatureHeader].ToString(), DateTimeOffset.UtcNow))
                return Results.Unauthorized();

            ILogger logger = loggerFactory.CreateLogger("OnlinePayments");
            string evt = Clean(request.Headers[SasPaySignature.EventHeader].ToString());
            if (evt.StartsWith("transaction.", StringComparison.Ordinal))
            {
                int changed = await payments.HandleSasPayWebhookAsync(ct);
                logger.LogInformation("Webhook SasPay accepté (événement {Event}) : {Count} paiement(s) mis à jour.", evt, changed);
            }
            else
            {
                logger.LogInformation("Webhook SasPay accepté (événement {Event}) : rien à faire.", evt);
            }

            return Results.Text("OK");
        }).WithTags("Public").RequireRateLimiting("webhook");

        // QR « Scannez pour payer le solde » : routes publiques protégées par le jeton « pay » (30 jours, une seule commande).
        var pay = app.MapGroup("/api/public/pay").WithTags("Public");
        pay.MapGet("/", async (string? token, PayLinkService links, CancellationToken ct) =>
            Results.Ok(await links.GetInfoAsync(token, ct))).RequireRateLimiting("tracking");
        pay.MapPost("/", async (StartPayLinkRequest request, PayLinkService links, CancellationToken ct) =>
        {
            (StartOnlinePaymentResponse started, _) = await links.StartAsync(request.Token, request.Provider, ct);
            return Results.Ok(new { payUrl = started.PayUrl, id = started.Id, status = started.Status });
        }).RequireRateLimiting("tracking").RequireLicenseFeature(LicenseFeatures.OnlinePayments);
        pay.MapGet("/payments/{id:int}", async (int id, string? token, PayLinkService links, CancellationToken ct) =>
        {
            PayLinkPaymentDto? dto = await links.GetPaymentAsync(token, id, ct);
            return dto is null ? Results.NotFound(new { message = "Paiement introuvable." }) : Results.Ok(dto);
        }).RequireRateLimiting("tracking");

        portal.MapGet("/orders/{id:int}/pay-link", async (
            int id, CurrentUser current, PressingDbContext db, PayLinkBuilder builder, CancellationToken ct) =>
        {
            if (!current.ClientId.HasValue) return Results.Unauthorized();
            Order? order = await db.Orders.AsNoTracking()
                .FirstOrDefaultAsync(o => o.Id == id && o.ClientId == current.ClientId.Value, ct);
            return order is null ? Results.NotFound() : Results.Ok(new PayLinkUrlDto(builder.BuildUrl(order)));
        }).RequireLicenseFeature(LicenseFeatures.OnlinePayments);

        var staff = app.MapGroup("/api").WithTags("Paiement en ligne");

        // Paiement du solde par QR code au comptoir : le personnel démarre le paiement du client de la commande.
        staff.MapPost("/orders/{orderId:int}/online-payments", async (
            int orderId, StartOnlinePaymentRequest? request, CurrentUser current, OnlinePaymentService payments, CancellationToken ct) =>
        {
            StartOnlinePaymentResponse started = await payments.StartForStaffAsync(orderId, request, current, ct);
            return Results.Ok(new { payUrl = started.PayUrl, id = started.Id, status = started.Status });
        }).RequireAuthorization("StaffOnly").RequireLicenseFeature(LicenseFeatures.OnlinePayments);

        staff.MapGet("/online-payments/config", (OnlinePaymentService payments) => Results.Ok(payments.GetConfig(forStaff: true)))
            .RequireAuthorization("StaffOnly");

        staff.MapPost("/online-payments/{id:int}/confirm", async (
            int id, ConfirmManualPaymentRequest request, CurrentUser current, OnlinePaymentService payments, CancellationToken ct) =>
        {
            await payments.ConfirmManualAsync(id, request.Reference, current, ct);
            return Results.Ok(await payments.GetDtoAsync(id, ct));
        }).RequireAuthorization("ManagerOrAdmin");

        staff.MapGet("/online-payments", async (
            OnlinePaymentStatus? status, int? page, int? pageSize, OnlinePaymentService payments, CancellationToken ct) =>
            Results.Ok(await payments.GetAsync(status, page ?? 1, Math.Clamp(pageSize ?? 50, 1, 200), ct)))
            .RequireAuthorization("ManagerOrAdmin");

        staff.MapGet("/orders/{orderId:int}/online-payments", async (
            int orderId, OnlinePaymentService payments, CancellationToken ct) =>
            Results.Ok(await payments.GetForOrderAsync(orderId, ct)))
            .RequireAuthorization("StaffOnly");

        staff.MapPost("/online-payments/{id:int}/check", async (
            int id, OnlinePaymentService payments, CancellationToken ct) =>
        {
            await payments.CheckAsync(id, ct);
            return Results.Ok(await payments.GetDtoAsync(id, ct));
        }).RequireAuthorization("StaffOnly");

        return app;
    }

    private static string Clean(string value)
    {
        string text = new(value.Where(c => !char.IsControl(c)).ToArray());
        return text.Length <= 200 ? text : text[..200];
    }
}
