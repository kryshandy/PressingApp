using System.ComponentModel.DataAnnotations;

namespace Pressing.Core.Entities;

/// <summary>Sortie d'un article non réclamé après le délai légal : don, vente ou destruction.</summary>
public enum DisposalMethod
{
    Donated = 0,
    Sold = 1,
    Destroyed = 2
}

/// <summary>
/// Trace légale de la sortie d'un article non réclamé : quantité, mode, bénéficiaire ou acheteur, montant d'une vente,
/// employé et date. Jamais supprimée ni modifiée.
/// </summary>
public class UnclaimedDisposal
{
    public int Id { get; set; }

    public int OrderItemId { get; set; }

    public int OrderId { get; set; }

    public int Quantity { get; set; }

    public DisposalMethod Method { get; set; }

    /// <summary>Montant encaissé pour une vente (0 pour un don ou une destruction).</summary>
    public decimal Amount { get; set; }

    /// <summary>Association bénéficiaire, acheteur ou prestataire de destruction.</summary>
    [MaxLength(160)]
    public string? Recipient { get; set; }

    [MaxLength(500)]
    public string? Note { get; set; }

    public int? StaffUserId { get; set; }

    [MaxLength(120)]
    public string? StaffName { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;
}
