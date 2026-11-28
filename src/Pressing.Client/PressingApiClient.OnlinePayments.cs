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
    public Task<StartOnlinePaymentResponse?> StartPortalPaymentAsync(int orderId, string? method = null, string? payerPhone = null, CancellationToken ct = default, string? provider = null) =>
        PostAsync<StartOnlinePaymentResponse>($"api/portal/orders/{orderId}/pay", new StartOnlinePaymentRequest(method, payerPhone, provider), ct);

    /// <summary>Adresse stable du QR « payer le solde » de la commande d'un client connecté (null si rien à payer).</summary>
    public Task<PayLinkUrlDto?> GetPortalPayLinkAsync(int orderId, CancellationToken ct = default) =>
        GetAsync<PayLinkUrlDto>($"api/portal/orders/{orderId}/pay-link", ct);

    /// <summary>Page « payer le solde » ouverte par le jeton du QR ; 400 si le lien est invalide ou expiré.</summary>
    public Task<PayLinkInfoDto?> GetPayLinkInfoAsync(string token, CancellationToken ct = default) =>
        GetAsync<PayLinkInfoDto>("api/public/pay" + Query(("token", token)), ct);

    /// <summary>Démarre le paiement du solde depuis le jeton du QR (sans connexion).</summary>
    public Task<StartOnlinePaymentResponse?> StartPayLinkAsync(string token, string? provider, CancellationToken ct = default) =>
        PostAsync<StartOnlinePaymentResponse>("api/public/pay", new StartPayLinkRequest(token, provider), ct, anonymous: true);

    /// <summary>Suivi d'un paiement démarré depuis le QR (relit le statut chez le fournisseur).</summary>
    public async Task<PayLinkPaymentDto?> GetPayLinkPaymentAsync(string token, int id, CancellationToken ct = default)
    {
        try { return await GetAsync<PayLinkPaymentDto>($"api/public/pay/payments/{id}" + Query(("token", token)), ct); }
        catch (ApiException ex) when (ex.IsNotFound) { return null; }
    }

    /// <summary>Paiement du solde démarré par le personnel (QR code au comptoir) ; retourne l'adresse de la page de paiement.</summary>
    public Task<StartOnlinePaymentResponse?> StartStaffOnlinePaymentAsync(int orderId, string? provider, CancellationToken ct = default) =>
        PostAsync<StartOnlinePaymentResponse>($"api/orders/{orderId}/online-payments", new StartOnlinePaymentRequest(Provider: provider), ct);

    /// <summary>Configuration vue par le personnel : fournisseurs actifs et adresse du lien SasPay fixe.</summary>
    public Task<OnlinePaymentConfigDto?> GetStaffOnlinePaymentConfigAsync(CancellationToken ct = default) =>
        GetAsync<OnlinePaymentConfigDto>("api/online-payments/config", ct);

    /// <summary>Confirme un paiement par lien SasPay reçu (responsable ou administrateur) : référence SasPay obligatoire.</summary>
    public Task<OnlinePaymentDto?> ConfirmOnlinePaymentAsync(int id, string reference, CancellationToken ct = default) =>
        PostAsync<OnlinePaymentDto>($"api/online-payments/{id}/confirm", new ConfirmManualPaymentRequest(reference), ct);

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
