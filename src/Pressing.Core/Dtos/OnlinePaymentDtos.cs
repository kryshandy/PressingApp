using Pressing.Core.Entities;

namespace Pressing.Core.Dtos;

/// <summary>Demande de paiement du solde : méthode facultative (orange_money, mtn_momo…) et numéro Mobile Money du payeur.</summary>
public record StartOnlinePaymentRequest(string? Method = null, string? PayerPhone = null, string? Provider = null);

/// <summary>Fournisseur proposé au client (identifiant, libellé, description, confirmation manuelle par le personnel).</summary>
public record PaymentProviderDto(string Id, string Label, string Description, bool ManualConfirmation);

/// <summary>Confirmation manuelle d'un paiement par lien SasPay : référence SasPay lue sur la transaction.</summary>
public record ConfirmManualPaymentRequest(string Reference);

public record OnlinePaymentDto(
    int Id,
    int OrderId,
    string TicketNumber,
    int ClientId,
    string ClientName,
    decimal Amount,
    string InvoiceId,
    string? TransactionUuid,
    OnlinePaymentStatus Status,
    string StatusLabel,
    string? PayUrl,
    string? Method,
    string? FailureReason,
    int? PaymentId,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    DateTime? CompletedAt,
    bool IsFinal,
    string Provider = "camerpay",
    string ProviderLabel = "CamerPay",
    bool NeedsManualConfirmation = false);

/// <summary>Réponse à « payer en ligne » : adresse de la page de paiement à ouvrir.</summary>
public record StartOnlinePaymentResponse(int Id, string PayUrl, OnlinePaymentStatus Status);

/// <summary>Paiement en ligne disponible ? (le site masque le bouton sinon) ; « simulated » = démonstration sans argent réel.</summary>
public record OnlinePaymentConfigDto(bool Enabled, string Provider, IReadOnlyList<PaymentProviderDto>? Providers = null, bool Simulated = false, string? PaymentLinkUrl = null);

/// <summary>Page « Payer le solde » ouverte par QR code : ce que le jeton « pay » permet de voir (jamais les coordonnées du client).</summary>
public record PayLinkInfoDto(
    string TicketNumber,
    decimal Balance,
    string Currency,
    bool CanPay,
    string? Message,
    IReadOnlyList<PaymentProviderDto> Providers,
    bool Simulated = false);

/// <summary>Demande de paiement par jeton « pay » : fournisseur choisi (facultatif s'il n'y en a qu'un).</summary>
public record StartPayLinkRequest(string Token, string? Provider = null);

/// <summary>Paiement suivi via un jeton « pay » (page de retour sans connexion).</summary>
public record PayLinkPaymentDto(
    int Id,
    string TicketNumber,
    decimal Amount,
    OnlinePaymentStatus Status,
    string StatusLabel,
    bool IsFinal,
    string Provider,
    string ProviderLabel,
    bool NeedsManualConfirmation,
    string? FailureReason,
    bool Simulated = false);

/// <summary>Adresse stable du QR « payer le solde » d'une commande (null si rien à payer ou paiement en ligne inactif).</summary>
public record PayLinkUrlDto(string? Url);
