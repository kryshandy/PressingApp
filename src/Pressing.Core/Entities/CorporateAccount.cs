using System.ComponentModel.DataAnnotations;

namespace Pressing.Core.Entities;

/// <summary>
/// Compte entreprise (hôtel, restaurant, clinique…) : remise négociée, dépôts « sur compte » sans paiement
/// immédiat, plafond d'encours et facture mensuelle groupée payable à échéance.
/// Les clients rattachés (<see cref="Client.CorporateAccountId"/>) déposent au nom du compte.
/// </summary>
public class CorporateAccount
{
    public int Id { get; set; }

    [MaxLength(120)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(120)]
    public string? ContactName { get; set; }

    [MaxLength(30)]
    public string? Phone { get; set; }

    [MaxLength(160)]
    public string? Email { get; set; }

    [MaxLength(300)]
    public string? BillingAddress { get; set; }

    /// <summary>Identifiant fiscal (NIU, RCCM…) imprimé sur les factures.</summary>
    [MaxLength(60)]
    public string? TaxId { get; set; }

    /// <summary>Remise négociée appliquée aux dépôts sur compte (0 à 50 %).</summary>
    public decimal DiscountPercent { get; set; }

    /// <summary>Délai de paiement des factures, en jours (0 = à réception).</summary>
    public int PaymentTermsDays { get; set; } = 30;

    /// <summary>Encours maximal autorisé (dépôts non réglés) ; 0 = sans plafond.</summary>
    public decimal CreditLimit { get; set; }

    public bool IsActive { get; set; } = true;

    [MaxLength(1000)]
    public string? Notes { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public DateTime UpdatedAt { get; set; } = DateTime.Now;
}

/// <summary>
/// Facture groupée d'un compte entreprise : regroupe les dépôts sur compte non réglés d'une période.
/// Le montant restant se lit sur les commandes rattachées (un paiement au comptoir d'une commande facturée
/// diminue donc aussi le reste de la facture).
/// </summary>
public class CorporateInvoice
{
    public int Id { get; set; }

    /// <summary>Numéro continu par année : FAC-2026-0001.</summary>
    [MaxLength(30)]
    public string Number { get; set; } = string.Empty;

    public int CorporateAccountId { get; set; }

    public DateTime PeriodStart { get; set; }

    public DateTime PeriodEnd { get; set; }

    public DateTime IssuedAt { get; set; } = DateTime.Now;

    public DateTime DueDate { get; set; }

    /// <summary>Montant facturé (soldes des commandes à l'émission).</summary>
    public decimal Total { get; set; }

    /// <summary>Encaissements saisis sur la facture elle-même.</summary>
    public decimal PaidAmount { get; set; }

    public CorporateInvoiceStatus Status { get; set; } = CorporateInvoiceStatus.Issued;

    public DateTime? PaidAt { get; set; }

    public DateTime? CancelledAt { get; set; }

    [MaxLength(500)]
    public string? Notes { get; set; }

    public int? CreatedByStaffId { get; set; }

    [MaxLength(120)]
    public string CreatedByName { get; set; } = string.Empty;
}
