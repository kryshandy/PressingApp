using System.ComponentModel.DataAnnotations;

namespace Pressing.Core.Entities;

/// <summary>
/// Mouvement du porte-monnaie prépayé d'un client. Le solde courant est porté par <see cref="Client.WalletBalance"/> ;
/// chaque mouvement garde le solde obtenu (<see cref="BalanceAfter"/>) pour un historique vérifiable.
/// Recharges et retraits en espèces entrent dans la clôture de caisse du jour, selon leur mode de paiement.
/// </summary>
public class WalletTransaction
{
    public int Id { get; set; }

    public int ClientId { get; set; }

    public WalletTransactionType Type { get; set; }

    /// <summary>Montant signé : positif = crédit du porte-monnaie, négatif = débit.</summary>
    public decimal Amount { get; set; }

    public decimal BalanceAfter { get; set; }

    /// <summary>Mode de paiement de l'argent reçu ou rendu (recharge, retrait) ; Wallet pour un paiement de commande.</summary>
    public PaymentMethod Method { get; set; }

    public int? OrderId { get; set; }

    [MaxLength(120)]
    public string? Reference { get; set; }

    [MaxLength(300)]
    public string? Note { get; set; }

    public int? StaffUserId { get; set; }

    [MaxLength(120)]
    public string? StaffName { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>Forfait prépayé proposé à la vente : un nombre d'articles d'une catégorie et d'un service (« 10 chemises »).</summary>
public class PrepaidPackage
{
    public int Id { get; set; }

    [MaxLength(120)]
    public string Name { get; set; } = string.Empty;

    public int CategoryId { get; set; }

    public ServiceType ServiceType { get; set; }

    /// <summary>Nombre d'articles compris dans le forfait.</summary>
    public int Quantity { get; set; }

    /// <summary>Prix de vente du forfait.</summary>
    public decimal Price { get; set; }

    /// <summary>Durée de validité après l'achat, en jours.</summary>
    public int ValidityDays { get; set; } = 90;

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>Forfait acheté par un client : articles restants, échéance, consommation automatique au dépôt.</summary>
public class ClientPackage
{
    public int Id { get; set; }

    public int ClientId { get; set; }

    public int? PrepaidPackageId { get; set; }

    [MaxLength(120)]
    public string Name { get; set; } = string.Empty;

    public int CategoryId { get; set; }

    public ServiceType ServiceType { get; set; }

    public int TotalQuantity { get; set; }

    public int RemainingQuantity { get; set; }

    public decimal PricePaid { get; set; }

    public PaymentMethod Method { get; set; }

    [MaxLength(120)]
    public string? Reference { get; set; }

    public DateTime PurchasedAt { get; set; } = DateTime.Now;

    public DateTime ExpiresAt { get; set; }

    public DateTime? CancelledAt { get; set; }

    /// <summary>Montant rendu au client à l'annulation (sorti de la caisse ce jour-là).</summary>
    public decimal RefundAmount { get; set; }

    public PaymentMethod? RefundMethod { get; set; }

    public int? StaffUserId { get; set; }
}

/// <summary>Consommation d'un forfait par une commande (restituée si la commande est annulée).</summary>
public class PackageUsage
{
    public int Id { get; set; }

    public int ClientPackageId { get; set; }

    public int OrderId { get; set; }

    public int Quantity { get; set; }

    /// <summary>Valeur déduite de la commande (prix catalogue des articles couverts).</summary>
    public decimal Value { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public DateTime? ReversedAt { get; set; }
}
