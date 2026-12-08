using Pressing.Core.Dtos;
using Pressing.Core.Security;
using Pressing.Core.Services;

namespace Pressing.Api.Endpoints;

/// <summary>Articles non réclamés : liste et dernier avis pour le personnel, sortie et historique pour les managers.</summary>
public static class UnclaimedEndpoints
{
    public static IEndpointRouteBuilder MapUnclaimedEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/unclaimed").WithTags("Articles non réclamés");

        group.MapGet("/", async (int? take, UnclaimedService unclaimed, CancellationToken ct) =>
            Results.Ok(await unclaimed.ListAsync(take ?? 200, ct))).RequireAuthorization("StaffOnly");

        group.MapGet("/policy", async (UnclaimedService unclaimed, CancellationToken ct) =>
            Results.Ok(await unclaimed.PolicyAsync(ct))).RequireAuthorization("StaffOnly");

        group.MapPost("/orders/{orderId:int}/notice", async (int orderId, UnclaimedNoticeRequest request, CurrentUser user,
                UnclaimedService unclaimed, CancellationToken ct) =>
            Results.Ok(await unclaimed.NoticeAsync(orderId, request, user, ct))).RequireAuthorization("StaffOnly");

        group.MapPost("/items/{itemId:int}/dispose", async (int itemId, DisposeItemRequest request, CurrentUser user,
                UnclaimedService unclaimed, CancellationToken ct) =>
            Results.Ok(await unclaimed.DisposeAsync(itemId, request, user, ct))).RequireAuthorization("ManagerOrAdmin");

        group.MapGet("/disposals", async (DateTime? from, DateTime? to, UnclaimedService unclaimed, CancellationToken ct) =>
            Results.Ok(await unclaimed.HistoryAsync(from ?? DateTime.Today.AddDays(-89), to ?? DateTime.Today, ct)))
            .RequireAuthorization("ManagerOrAdmin");

        return app;
    }
}
