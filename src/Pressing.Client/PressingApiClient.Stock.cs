using Pressing.Core.Dtos;

namespace Pressing.Client;

/// <summary>Stock de consommables.</summary>
public sealed partial class PressingApiClient
{
    public Task<List<string>?> GetStockCategoriesAsync(CancellationToken ct = default) =>
        GetAsync<List<string>>("api/stock/categories", ct);

    public Task<List<StockItemDto>?> GetStockAsync(bool includeInactive = false, CancellationToken ct = default) =>
        GetAsync<List<StockItemDto>>($"api/stock?includeInactive={(includeInactive ? "true" : "false")}", ct);

    public Task<StockSummaryDto?> GetStockSummaryAsync(CancellationToken ct = default) =>
        GetAsync<StockSummaryDto>("api/stock/summary", ct);

    public Task<List<StockMovementDto>?> GetStockMovementsAsync(int? itemId, DateTime from, DateTime to, CancellationToken ct = default) =>
        GetAsync<List<StockMovementDto>>($"api/stock/movements?from={Day(from)}&to={Day(to)}" + (itemId is null ? string.Empty : $"&itemId={itemId}"), ct);

    public Task<StockItemDto?> SaveStockItemAsync(int? id, SaveStockItemRequest request, CancellationToken ct = default) =>
        id is int existing
            ? PutAsync<StockItemDto>($"api/stock/{existing}", request, ct)
            : PostAsync<StockItemDto>("api/stock", request, ct);

    public Task<StockItemDto?> MoveStockAsync(int id, StockMovementRequest request, CancellationToken ct = default) =>
        PostAsync<StockItemDto>($"api/stock/{id}/movements", request, ct);
}
