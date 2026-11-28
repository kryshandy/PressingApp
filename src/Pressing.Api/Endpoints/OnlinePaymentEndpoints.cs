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
        });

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

        var staff = app.MapGroup("/api").WithTags("Paiement en ligne");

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
