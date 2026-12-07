using System.ComponentModel.DataAnnotations;

namespace Pressing.Core.Entities;

/// <summary>
/// Photo de l'état d'un article au dépôt (tache, accroc…). Le fichier est stocké sur le disque de l'API sous un nom
/// généré (<see cref="StoredFileName"/>) : le nom fourni par l'utilisateur n'est jamais conservé ni utilisé dans un chemin.
/// </summary>
public class ItemPhoto
{
    public int Id { get; set; }

    public int OrderItemId { get; set; }

    public OrderItem OrderItem { get; set; } = null!;

    /// <summary>Nom du fichier sur le disque : 32 caractères hexadécimaux + extension (jpg, png ou webp).</summary>
    [MaxLength(60)]
    public string StoredFileName { get; set; } = string.Empty;

    /// <summary>image/jpeg, image/png ou image/webp, déterminé par la signature des octets.</summary>
    [MaxLength(40)]
    public string ContentType { get; set; } = string.Empty;

    public long SizeBytes { get; set; }

    /// <summary>Légende facultative (« tache de vin », « accroc manche »).</summary>
    [MaxLength(200)]
    public string? Caption { get; set; }

    public int? TakenByStaffId { get; set; }

    public StaffUser? TakenByStaff { get; set; }

    [MaxLength(120)]
    public string? TakenByName { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;
}
