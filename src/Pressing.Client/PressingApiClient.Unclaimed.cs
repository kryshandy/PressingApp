using Pressing.Core.Dtos;

namespace Pressing.Client;

public sealed partial class PressingApiClient
{
    public Task<List<UnclaimedItemDto>?> GetUnclaimedItemsAsync(
        int take = 200,
        CancellationToken ct = default) =>
        GetAsync<List<UnclaimedItemDto>>(
            "api/orders/unclaimed-items" + Query(("take", take)), ct);

    /// <summary>Articles non réclamés avec la politique appliquée (date de sortie possible, dernier avis, blocage).</summary>
    public Task<List<UnclaimedItemDto>?> GetUnclaimedAsync(int take = 200, CancellationToken ct = default) =>
        GetAsync<List<UnclaimedItemDto>>("api/unclaimed" + Query(("take", take)), ct);

    public Task<UnclaimedPolicyDto?> GetUnclaimedPolicyAsync(CancellationToken ct = default) =>
        GetAsync<UnclaimedPolicyDto>("api/unclaimed/policy", ct);

    public Task<UnclaimedNoticeResultDto?> SendUnclaimedNoticeAsync(int orderId, UnclaimedNoticeRequest request, CancellationToken ct = default) =>
        PostAsync<UnclaimedNoticeResultDto>($"api/unclaimed/orders/{orderId}/notice", request, ct);

    public Task<UnclaimedDisposalDto?> DisposeUnclaimedAsync(int itemId, DisposeItemRequest request, CancellationToken ct = default) =>
        PostAsync<UnclaimedDisposalDto>($"api/unclaimed/items/{itemId}/dispose", request, ct);

    public Task<List<UnclaimedDisposalDto>?> GetUnclaimedDisposalsAsync(DateTime from, DateTime to, CancellationToken ct = default) =>
        GetAsync<List<UnclaimedDisposalDto>>($"api/unclaimed/disposals?from={Day(from)}&to={Day(to)}", ct);
}
