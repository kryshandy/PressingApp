using Pressing.Core.Dtos;
using Pressing.Core.Hosting;
using Pressing.Core.Options;

namespace Pressing.Api.Endpoints;

public static class ServerInfoEndpoints
{
    public static IEndpointRouteBuilder MapServerInfoEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/admin/server-info", (OnlinePaymentOptions options) =>
        {
            string baseUrl = options.WebhookBaseUrl.TrimEnd('/');
            bool tunnel = !string.IsNullOrWhiteSpace(options.PublicWebhookUrl);
            return Results.Ok(new ServerInfoDto(
                baseUrl,
                tunnel ? "PRESSING_PUBLIC_WEBHOOK_URL" : "PRESSING_PUBLIC_API_URL",
                baseUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase),
                new[]
                {
                    new WebhookAddressDto("CamerPay", WebhookRoutes.Combine(baseUrl, WebhookRoutes.CamerPay)),
                    new WebhookAddressDto("SasPay", WebhookRoutes.Combine(baseUrl, WebhookRoutes.SasPay))
                }));
        })
        .WithTags("Serveur")
        .RequireAuthorization("AdminOnly");

        return app;
    }
}
