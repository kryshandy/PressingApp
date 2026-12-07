using Pressing.Core.Dtos;

namespace Pressing.Client;

/// <summary>Porte-monnaie prépayé et forfaits.</summary>
public sealed partial class PressingApiClient
{
    public Task<WalletDto?> GetWalletAsync(int clientId, CancellationToken ct = default) =>
        GetAsync<WalletDto>($"api/clients/{clientId}/wallet", ct);

    public Task<WalletDto?> TopUpWalletAsync(int clientId, WalletTopUpRequest request, CancellationToken ct = default) =>
        PostAsync<WalletDto>($"api/clients/{clientId}/wallet/top-up", request, ct);

    public Task<WalletDto?> WithdrawWalletAsync(int clientId, WalletWithdrawRequest request, CancellationToken ct = default) =>
        PostAsync<WalletDto>($"api/clients/{clientId}/wallet/withdraw", request, ct);

    public Task<WalletDto?> AdjustWalletAsync(int clientId, WalletAdjustRequest request, CancellationToken ct = default) =>
        PostAsync<WalletDto>($"api/clients/{clientId}/wallet/adjust", request, ct);

    public Task<WalletDto?> SellPackageAsync(int clientId, SellPackageRequest request, CancellationToken ct = default) =>
        PostAsync<WalletDto>($"api/clients/{clientId}/packages", request, ct);

    public Task<WalletDto?> CancelClientPackageAsync(int clientPackageId, CancelClientPackageRequest request, CancellationToken ct = default) =>
        PostAsync<WalletDto>($"api/client-packages/{clientPackageId}/cancel", request, ct);

    public Task<List<PrepaidPackageDto>?> GetPrepaidPackagesAsync(bool includeInactive = false, CancellationToken ct = default) =>
        GetAsync<List<PrepaidPackageDto>>($"api/prepaid-packages?includeInactive={(includeInactive ? "true" : "false")}", ct);

    public Task<PrepaidPackageDto?> CreatePrepaidPackageAsync(SavePrepaidPackageRequest request, CancellationToken ct = default) =>
        PostAsync<PrepaidPackageDto>("api/prepaid-packages", request, ct);

    public Task<PrepaidPackageDto?> UpdatePrepaidPackageAsync(int id, SavePrepaidPackageRequest request, CancellationToken ct = default) =>
        PutAsync<PrepaidPackageDto>($"api/prepaid-packages/{id}", request, ct);

    /// <summary>Espace client : porte-monnaie et forfaits du client connecté.</summary>
    public Task<WalletDto?> GetPortalWalletAsync(CancellationToken ct = default) =>
        GetAsync<WalletDto>("api/portal/wallet", ct);
}
