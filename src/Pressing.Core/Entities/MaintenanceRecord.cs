using System.ComponentModel.DataAnnotations;

namespace Pressing.Core.Entities;

public class MaintenanceRecord
{
    public int Id { get; set; }

    public int EquipmentId { get; set; }

    public Equipment Equipment { get; set; } = null!;

    public DateTime MaintenanceDate { get; set; } = DateTime.Now;

    [MaxLength(1000)]
    public string Description { get; set; } = string.Empty;

    public decimal? Cost { get; set; }

    public DateTime? NextMaintenanceAt { get; set; }

    [MaxLength(500)]
    public string? Notes { get; set; }
}