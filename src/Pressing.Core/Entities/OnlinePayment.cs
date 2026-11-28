using System.ComponentModel.DataAnnotations;

namespace Pressing.Core.Entities;

/// <summary>État d'un paiement en ligne (reprend les statuts de CamerPay, plus « montant insuffisant »).</summary>
public enum OnlinePaymentStatus
{
    Pending = 0,
    Processing = 1,
    Completed = 2,
    Failed = 3,
    Cancelled = 4,
    Refunded = 5,
    AmountMismatch = 6
}

/// <summary>
/// Tentative de paiement du solde d'une commande via un agrégateur (CamerPay). Le <see cref="Payment"/> n'est créé
/// qu'une seule fois, à la confirmation (<see cref="PaymentId"/> unique).
/// </summary>
public class OnlinePayment
{
    public int Id { get; set; }

    public int OrderId { get; set; }

    public Order Order { get; set; } = null!;

    public int ClientId { get; set; }

    public Client Client { get; set; } = null!;

    /// <summary>Montant demandé (solde restant au moment de la demande).</summary>
    public decimal Amount { get; set; }

    /// <summary>Identifiant marchand envoyé à l'agrégateur, unique (ex. PRESS-2026-00012-P01).</summary>
    [MaxLength(100)]
    public string InvoiceId { get; set; } = string.Empty;

    [MaxLength(100)]
    public string? TransactionUuid { get; set; }

    /// <summary>Fournisseur : camerpay (défaut des lignes existantes), saspay, saspay-link ou simulated.</summary>
    [MaxLength(30)]
    public string Provider { get; set; } = "camerpay";

    public OnlinePaymentStatus Status { get; set; } = OnlinePaymentStatus.Pending;

    [MaxLength(1000)]
    public string? PayUrl { get; set; }

    [MaxLength(40)]
    public string? Method { get; set; }

    [MaxLength(500)]
    public string? FailureReason { get; set; }

    public int? PaymentId { get; set; }

    public Payment? Payment { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public DateTime UpdatedAt { get; set; } = DateTime.Now;

    public DateTime? CompletedAt { get; set; }

    /// <summary>Dernière relecture du statut chez l'agrégateur (limite la fréquence des appels).</summary>
    public DateTime? LastCheckedAt { get; set; }
}
