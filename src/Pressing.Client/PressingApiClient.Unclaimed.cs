using Pressing.Core.Dtos;

namespace Pressing.Client;

public sealed partial class PressingApiClient
{
    public Task<List<UnclaimedItemDto>?> GetUnclaimedItemsAsync(
        int take = 200,
        CancellationToken ct = default) =>
        GetAsync<List<UnclaimedItemDto>>(
            "api/orders/unclaimed-items" + Query(("take", take)), ct);
}
