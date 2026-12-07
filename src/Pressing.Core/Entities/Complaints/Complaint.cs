
using System.ComponentModel.DataAnnotations;
using Pressing.Core.Entities;

namespace Pressing.Core.Entities.Complaints;

/// <summary>
/// Réclamation d'un client concernant une commande ou un article.
/// </summary>
public class Complaint
{
    public int Id { get; set; }

    public int OrderId { get; set; }
    public Order Order { get; set; } = null!;

    public int? OrderItemId { get; set; }
    public OrderItem? OrderItem { get; set; }

    public int? AssignedStaffId { get; set; }
    public StaffUser? AssignedStaff { get; set; }

    public int? CreatedByStaffId { get; set; }
    public StaffUser? CreatedByStaff { get; set; }

    public ComplaintType Type { get; set; }

    [Required]
    [MaxLength(2000)]
    public string Description { get; set; } = string.Empty;

    public ComplaintStatus Status { get; set; } = ComplaintStatus.New;

    [MaxLength(2000)]
    public string? Resolution { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public DateTime UpdatedAt { get; set; } = DateTime.Now;

    public DateTime? ResolvedAt { get; set; }

    public ICollection<ComplaintHistory> History { get; set; }
        = new List<ComplaintHistory>();
}

/// <summary>Nature du problème signalé.</summary>
public enum ComplaintType
{
    Stain = 0,
    Damaged = 1,
    Lost = 2,
    Late = 3,
    MissingItem = 4,
    Other = 5
}

/// <summary>État de traitement de la réclamation.</summary>
public enum ComplaintStatus
{
    New = 0,
    InProgress = 1,
    Resolved = 2,
    Rejected = 3
}

/// <summary>Historique des changements d'une réclamation.</summary>
public class ComplaintHistory
{
    public int Id { get; set; }

    public int ComplaintId { get; set; }
    public Complaint Complaint { get; set; } = null!;

    public int? StaffUserId { get; set; }
    public StaffUser? StaffUser { get; set; }

    public ComplaintStatus? PreviousStatus { get; set; }

    public ComplaintStatus NewStatus { get; set; }

    [MaxLength(1000)]
    public string? Comment { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;
}
