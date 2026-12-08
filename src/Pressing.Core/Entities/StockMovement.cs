using System.ComponentModel.DataAnnotations;

namespace Pressing.Core.Entities;

public class StockMovement
{
    public int Id { get; set; }

    public int ConsumableId { get; set; }

    public Consumable? Consumable { get; set; }

    public StockMovementType Type { get; set; }

    public decimal Quantity { get; set; }

    [MaxLength(300)]
    public string? Reason { get; set; }

    public DateTime MovementDate { get; set; } = DateTime.Now;

    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

public enum StockMovementType
{
    Entry,
    Exit,
    Adjustment
}