using Pressing.Api.Infrastructure;
using Pressing.Core.Dtos;
using Pressing.Core.Security;
using Pressing.Core.Services;

namespace Pressing.Api.Endpoints;

/// <summary>
/// Porte-monnaie prépayé et forfaits. Recharge et vente de forfait au comptoir (personnel) ; bonus, retrait,
/// ajustement, catalogue des forfaits et annulation d'un forfait réservés aux managers.
/// </summary>
public static class PrepaidEndpoints
{
    public static IEndpointRouteBuilder MapPrepaidEndpoints(this IEndpointRouteBuilder app)
    {
        var wallet = app.MapGroup("/api/clients/{clientId:int}").WithTags("Prépayé");

        wallet.MapGet("/wallet", async (int clientId, PrepaidService service, CancellationToken ct) =>
            Results.Ok(await service.GetWalletAsync(clientId, ct))).RequireAuthorization("StaffOnly");

        wallet.MapPost("/wallet/top-up", async (int clientId, WalletTopUpRequest request, CurrentUser user, PrepaidService service, CancellationToken ct) =>
            Results.Ok(await service.TopUpAsync(clientId, request, user, ct))).RequireAuthorization("StaffOnly").RequireLicenseOperational();

        wallet.MapPost("/wallet/withdraw", async (int clientId, WalletWithdrawRequest request, CurrentUser user, PrepaidService service, CancellationToken ct) =>
            Results.Ok(await service.WithdrawAsync(clientId, request, user, ct))).RequireAuthorization("ManagerOrAdmin");

        wallet.MapPost("/wallet/adjust", async (int clientId, WalletAdjustRequest request, CurrentUser user, PrepaidService service, CancellationToken ct) =>
            Results.Ok(await service.AdjustAsync(clientId, request, user, ct))).RequireAuthorization("ManagerOrAdmin");

        wallet.MapPost("/packages", async (int clientId, SellPackageRequest request, CurrentUser user, PrepaidService service, CancellationToken ct) =>
            Results.Ok(await service.SellPackageAsync(clientId, request, user, ct))).RequireAuthorization("StaffOnly").RequireLicenseOperational();

        app.MapPost("/api/client-packages/{id:int}/cancel", async (int id, CancelClientPackageRequest request, CurrentUser user,
                PrepaidService service, CancellationToken ct) =>
            Results.Ok(await service.CancelPackageAsync(id, request, user, ct)))
            .WithTags("Prépayé").RequireAuthorization("ManagerOrAdmin");

        var catalog = app.MapGroup("/api/prepaid-packages").WithTags("Prépayé");

        catalog.MapGet("/", async (bool? includeInactive, PrepaidService service, CancellationToken ct) =>
            Results.Ok(await service.ListPackagesAsync(includeInactive ?? false, ct))).RequireAuthorization("StaffOnly");

        catalog.MapPost("/", async (SavePrepaidPackageRequest request, CurrentUser user, PrepaidService service, CancellationToken ct) =>
        {
            PrepaidPackageDto dto = await service.SavePackageAsync(null, request, user, ct);
            return Results.Created($"/api/prepaid-packages/{dto.Id}", dto);
        }).RequireAuthorization("ManagerOrAdmin").RequireLicenseOperational();

        catalog.MapPut("/{id:int}", async (int id, SavePrepaidPackageRequest request, CurrentUser user, PrepaidService service, CancellationToken ct) =>
            Results.Ok(await service.SavePackageAsync(id, request, user, ct))).RequireAuthorization("ManagerOrAdmin");

        return app;
    }
}
