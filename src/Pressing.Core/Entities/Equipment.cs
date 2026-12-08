using System.ComponentModel.DataAnnotations;

namespace Pressing.Core.Entities;

public enum EquipmentStatus
{
    Available = 0,
    OutOfService = 1,
    UnderMaintenance = 2
}

public class Equipment
{
    public int Id { get; set; }

    [MaxLength(120)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(100)]
    public string? Brand { get; set; }

    [MaxLength(100)]
    public string? Model { get; set; }

    [MaxLength(100)]
    public string? SerialNumber { get; set; }

    public EquipmentStatus Status { get; set; } = EquipmentStatus.Available;

    public DateTime? PurchasedAt { get; set; }

    public DateTime? NextMaintenanceAt { get; set; }

    [MaxLength(1000)]
    public string? Notes { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public ICollection<MaintenanceRecord> MaintenanceRecords { get; set; }
        = new List<MaintenanceRecord>();
}