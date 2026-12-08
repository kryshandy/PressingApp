using System.ComponentModel.DataAnnotations;

namespace Pressing.Core.Entities;

/// <summary>Zone de collecte et de livraison (quartier, commune) avec ses frais.</summary>
public class DeliveryZone
{
    public int Id { get; set; }

    [MaxLength(80)]
    public string Name { get; set; } = string.Empty;

    public decimal Fee { get; set; }

    public int SortOrder { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>Livreur (salarié ou coursier) : n'a pas besoin d'un compte de connexion.</summary>
public class Courier
{
    public int Id { get; set; }

    [MaxLength(120)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(30)]
    public string? Phone { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>
/// Mission de collecte (chercher le linge chez le client) ou de livraison (rapporter une commande prête).
/// Planifiée sur un jour et un créneau, attribuée à un livreur, clôturée avec une preuve de remise.
/// Une livraison terminée enregistre le retrait de la commande (et l'encaissement éventuel) comme au comptoir.
/// </summary>
public class DeliveryMission
{
    public int Id { get; set; }

    public DeliveryKind Kind { get; set; }

    public DeliveryStatus Status { get; set; } = DeliveryStatus.Requested;

    public DeliverySource Source { get; set; } = DeliverySource.Staff;

    public int ClientId { get; set; }

    /// <summary>Commande livrée (obligatoire pour une livraison, facultative pour une collecte).</summary>
    public int? OrderId { get; set; }

    public int? ZoneId { get; set; }

    public int? CourierId { get; set; }

    [MaxLength(300)]
    public string Address { get; set; } = string.Empty;

    /// <summary>Point de repère (« face pharmacie du carrefour ») : souvent plus utile que l'adresse.</summary>
    [MaxLength(200)]
    public string? Landmark { get; set; }

    [MaxLength(30)]
    public string ContactPhone { get; set; } = string.Empty;

    public DateTime ScheduledDate { get; set; }

    public DeliverySlot Slot { get; set; }

    /// <summary>Ordre de passage dans la tournée du livreur.</summary>
    public int Sequence { get; set; }

    /// <summary>Frais prévus (indicatifs : les frais facturés sont ceux de la commande).</summary>
    public decimal Fee { get; set; }

    [MaxLength(500)]
    public string? Notes { get; set; }

    [MaxLength(120)]
    public string? ProofRecipient { get; set; }

    [MaxLength(300)]
    public string? ProofNote { get; set; }

    public decimal CollectedAmount { get; set; }

    [MaxLength(300)]
    public string? FailureReason { get; set; }

    public DateTime? CompletedAt { get; set; }

    public int? CreatedByStaffId { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public DateTime UpdatedAt { get; set; } = DateTime.Now;
}
