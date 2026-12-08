using System.ComponentModel.DataAnnotations;

namespace Pressing.Core.Entities;

public class Supplier
{
    public int Id { get; set; }

    [MaxLength(150)]
    public string CompanyName { get; set; } = string.Empty;

    [MaxLength(120)]
    public string ContactName { get; set; } = string.Empty;

    [MaxLength(30)]
    public string Phone { get; set; } = string.Empty;

    [MaxLength(30)]
    public string WhatsApp { get; set; } = string.Empty;

    [MaxLength(160)]
    public string? Email { get; set; }

    [MaxLength(300)]
    public string? Address { get; set; }

    [MaxLength(100)]
    public string? SuppliedProducts { get; set; }

    [MaxLength(1000)]
    public string? Notes { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public DateTime UpdatedAt { get; set; } = DateTime.Now;
}
