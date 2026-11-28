using Pressing.Core.Entities;

namespace Pressing.Core.Dtos;

/// <summary>Demande de paiement du solde : méthode facultative (orange_money, mtn_momo…) et numéro Mobile Money du payeur.</summary>
public record StartOnlinePaymentRequest(string? Method = null, string? PayerPhone = null);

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
    bool IsFinal);

/// <summary>Réponse à « payer en ligne » : adresse de la page de paiement à ouvrir.</summary>
public record StartOnlinePaymentResponse(int Id, string PayUrl, OnlinePaymentStatus Status);

/// <summary>Paiement en ligne disponible ? (le site masque le bouton sinon) ; « simulated » = démonstration sans argent réel.</summary>
public record OnlinePaymentConfigDto(bool Enabled, string Provider);
