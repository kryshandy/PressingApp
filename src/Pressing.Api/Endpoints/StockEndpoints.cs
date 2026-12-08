using Pressing.Api.Infrastructure;
using Pressing.Core.Dtos;
using Pressing.Core.Security;
using Pressing.Core.Services;

namespace Pressing.Api.Endpoints;

/// <summary>Stock de consommables : consultation et mouvements pour le personnel, fiches articles pour les managers.</summary>
public static class StockEndpoints
{
    public static IEndpointRouteBuilder MapStockEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/stock").WithTags("Stock");

        group.MapGet("/categories", () => Results.Ok(StockCategories.All)).RequireAuthorization("StaffOnly");

        group.MapGet("/", async (bool? includeInactive, StockService stock, CancellationToken ct) =>
            Results.Ok(await stock.ListAsync(includeInactive ?? false, ct))).RequireAuthorization("StaffOnly");

        group.MapGet("/summary", async (StockService stock, CancellationToken ct) =>
            Results.Ok(await stock.SummaryAsync(ct))).RequireAuthorization("StaffOnly");

        group.MapGet("/movements", async (int? itemId, DateTime? from, DateTime? to, StockService stock, CancellationToken ct) =>
            Results.Ok(await stock.HistoryAsync(itemId, from ?? DateTime.Today.AddDays(-29), to ?? DateTime.Today, ct)))
            .RequireAuthorization("StaffOnly");

        group.MapPost("/", async (SaveStockItemRequest request, CurrentUser user, StockService stock, CancellationToken ct) =>
        {
            StockItemDto dto = await stock.SaveAsync(null, request, user, ct);
            return Results.Created($"/api/stock/{dto.Id}", dto);
        }).RequireAuthorization("ManagerOrAdmin").RequireLicenseOperational();

        group.MapPut("/{id:int}", async (int id, SaveStockItemRequest request, CurrentUser user, StockService stock, CancellationToken ct) =>
            Results.Ok(await stock.SaveAsync(id, request, user, ct))).RequireAuthorization("ManagerOrAdmin");

        group.MapPost("/{id:int}/movements", async (int id, StockMovementRequest request, CurrentUser user, StockService stock, CancellationToken ct) =>
            Results.Ok(await stock.MoveAsync(id, request, user, ct))).RequireAuthorization("StaffOnly");

        return app;
    }
}
