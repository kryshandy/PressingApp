using System.ComponentModel.DataAnnotations;

namespace Pressing.Core.Entities;

/// <summary>
/// Dépense du pressing (produits, électricité, loyer…). Une dépense « payée en espèces depuis la caisse » diminue
/// les espèces attendues dans le tiroir à la clôture du jour.
/// </summary>
public class Expense
{
    public int Id { get; set; }

    /// <summary>Jour de la dépense (date de caisse, sans heure).</summary>
    public DateTime Date { get; set; }

    [MaxLength(40)]
    public string Category { get; set; } = string.Empty;

    [MaxLength(120)]
    public string Label { get; set; } = string.Empty;

    public decimal Amount { get; set; }

    public PaymentMethod Method { get; set; } = PaymentMethod.Cash;

    /// <summary>Espèces prises dans le tiroir-caisse (comptées à la clôture du jour).</summary>
    public bool FromTill { get; set; }

    [MaxLength(80)]
    public string? Supplier { get; set; }

    public int? CreatedByStaffId { get; set; }

    [MaxLength(120)]
    public string CreatedByName { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.Now;
}
