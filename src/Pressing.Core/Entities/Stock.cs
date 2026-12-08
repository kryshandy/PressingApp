using System.ComponentModel.DataAnnotations;

namespace Pressing.Core.Entities;

/// <summary>
/// Consommable suivi en stock (détergent, cintres, housses, sacs…) : quantité courante, unité, seuil d'alerte
/// et dernier coût d'achat. La quantité ne change que par des mouvements (<see cref="StockMovement"/>).
/// </summary>
public class StockItem
{
    public int Id { get; set; }

    [MaxLength(120)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(40)]
    public string Category { get; set; } = string.Empty;

    /// <summary>Unité de comptage : L, kg, pièce, rouleau, carton…</summary>
    [MaxLength(20)]
    public string Unit { get; set; } = string.Empty;

    public decimal Quantity { get; set; }

    /// <summary>En dessous (ou à) ce niveau, l'article est signalé « à racheter » ; 0 = pas d'alerte.</summary>
    public decimal AlertThreshold { get; set; }

    /// <summary>Dernier coût unitaire d'achat (valorisation du stock).</summary>
    public decimal UnitCost { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public DateTime UpdatedAt { get; set; } = DateTime.Now;
}

/// <summary>Entrée ou sortie de stock, avec la quantité obtenue (historique vérifiable).</summary>
public class StockMovement
{
    public int Id { get; set; }

    public int StockItemId { get; set; }

    public StockMovementType Type { get; set; }

    /// <summary>Quantité signée : positive = entrée, négative = sortie.</summary>
    public decimal Quantity { get; set; }

    public decimal QuantityAfter { get; set; }

    public decimal UnitCost { get; set; }

    /// <summary>Dépense créée pour un achat (suivi du résultat et de la caisse).</summary>
    public int? ExpenseId { get; set; }

    [MaxLength(300)]
    public string? Note { get; set; }

    public int? StaffUserId { get; set; }

    [MaxLength(120)]
    public string? StaffName { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;
}
