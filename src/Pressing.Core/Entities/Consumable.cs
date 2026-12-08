using System.ComponentModel.DataAnnotations;

namespace Pressing.Core.Entities;

/// <summary>
/// Produit consommable utilise dans les activites du pressing.
/// </summary>
public class Consumable
{
    public int Id { get; set; }

    [MaxLength(120)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(60)]
    public string Category { get; set; } = string.Empty;

    [MaxLength(30)]
    public string Unit { get; set; } = string.Empty;

    public decimal QuantityOnHand { get; set; }

    public decimal MinimumQuantity { get; set; }
    public bool IsLowStock =>
    IsActive && QuantityOnHand <= MinimumQuantity;

    public decimal UnitCost { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public DateTime? UpdatedAt { get; set; }
}
