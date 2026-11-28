using Pressing.Core;
using Pressing.Core.Dtos;
using Pressing.Core.Entities;

namespace Pressing.Client;

// Paiement du solde en ligne (CamerPay) : espace client et suivi par le personnel.
public sealed partial class PressingApiClient
{
    /// <summary>Le paiement en ligne est-il disponible ? (le site masque le bouton sinon).</summary>
    public Task<OnlinePaymentConfigDto?> GetOnlinePaymentConfigAsync(CancellationToken ct = default) =>
        GetAsync<OnlinePaymentConfigDto>("api/portal/payments/config", ct);

    /// <summary>Démarre le paiement du solde d'une commande du client connecté ; retourne l'adresse de la page de paiement.</summary>
    public Task<StartOnlinePaymentResponse?> StartPortalPaymentAsync(int orderId, string? method = null, string? payerPhone = null, CancellationToken ct = default) =>
        PostAsync<StartOnlinePaymentResponse>($"api/portal/orders/{orderId}/pay", new StartOnlinePaymentRequest(method, payerPhone), ct);

    /// <summary>Paiement en ligne du client connecté (relit le statut chez l'agrégateur si besoin) ; <c>null</c> si introuvable.</summary>
    public async Task<OnlinePaymentDto?> GetPortalPaymentAsync(int id, bool refresh = true, CancellationToken ct = default)
    {
        try { return await GetAsync<OnlinePaymentDto>($"api/portal/payments/{id}" + Query(("refresh", refresh)), ct); }
        catch (ApiException ex) when (ex.IsNotFound) { return null; }
    }

    /// <summary>Paiements en ligne (responsable ou administrateur).</summary>
    public Task<PagedResult<OnlinePaymentDto>?> GetOnlinePaymentsAsync(OnlinePaymentStatus? status = null, int page = 1, int pageSize = 50, CancellationToken ct = default) =>
        GetAsync<PagedResult<OnlinePaymentDto>>("api/online-payments" + Query(("status", status), ("page", page), ("pageSize", pageSize)), ct);

    /// <summary>Paiements en ligne d'une commande.</summary>
    public Task<List<OnlinePaymentDto>?> GetOrderOnlinePaymentsAsync(int orderId, CancellationToken ct = default) =>
        GetAsync<List<OnlinePaymentDto>>($"api/orders/{orderId}/online-payments", ct);

    /// <summary>Relit le statut d'un paiement en ligne chez l'agrégateur et applique le résultat.</summary>
    public Task<OnlinePaymentDto?> CheckOnlinePaymentAsync(int id, CancellationToken ct = default) =>
        PostAsync<OnlinePaymentDto>($"api/online-payments/{id}/check", null, ct);
}
