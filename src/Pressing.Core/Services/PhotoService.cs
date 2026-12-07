using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Pressing.Core.Data;
using Pressing.Core.Dtos;
using Pressing.Core.Entities;
using Pressing.Core.Options;
using Pressing.Core.Security;

namespace Pressing.Core.Services;

/// <summary>Fichier d'une photo prêt à être servi.</summary>
public sealed record PhotoFile(string Path, string ContentType);

/// <summary>Reconnaissance du format d'une image par la signature de ses premiers octets (jamais par l'extension).</summary>
public static class PhotoSignature
{
    public static (string ContentType, string Extension)? Detect(ReadOnlySpan<byte> head)
    {
        if (head.Length >= 3 && head[0] == 0xFF && head[1] == 0xD8 && head[2] == 0xFF)
            return ("image/jpeg", ".jpg");

        ReadOnlySpan<byte> png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        if (head.Length >= 8 && head[..8].SequenceEqual(png))
            return ("image/png", ".png");

        // WEBP : « RIFF » + taille sur 4 octets + « WEBP ».
        if (head.Length >= 12 &&
            head[..4].SequenceEqual("RIFF"u8) &&
            head.Slice(8, 4).SequenceEqual("WEBP"u8))
            return ("image/webp", ".webp");

        return null;
    }
}

/// <summary>
/// Photos de l'état des articles au dépôt. Les fichiers vivent dans <see cref="PhotoOptions.RootPath"/> sous des noms
/// générés (GUID + extension déduite de la signature) : aucun chemin n'est construit à partir d'une saisie utilisateur.
/// Les images sont stockées telles quelles (aucune bibliothèque de redimensionnement n'est présente côté API) ;
/// les miniatures sont calculées par les clients à l'affichage.
/// </summary>
public class PhotoService
{
    private static readonly Regex StoredNamePattern = new("^[0-9a-f]{32}\\.(jpg|png|webp)$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private readonly PressingDbContext _db;
    private readonly PhotoOptions _options;
    private readonly AuditService _audit;

    public PhotoService(PressingDbContext db, PhotoOptions options, AuditService audit)
    {
        _db = db;
        _options = options;
        _audit = audit;
    }

    public async Task<ItemPhotoDto> AddAsync(
        int orderId,
        int itemId,
        Stream content,
        string? caption,
        CurrentUser user,
        CancellationToken ct = default)
    {
        OrderItem item = await _db.OrderItems.Include(i => i.Order)
            .FirstOrDefaultAsync(i => i.Id == itemId && i.OrderId == orderId, ct)
            ?? throw new KeyNotFoundException("Article introuvable.");

        string? cleanCaption = CleanCaption(caption);

        if (await _db.ItemPhotos.CountAsync(p => p.OrderItemId == itemId, ct) >= _options.MaxPerItem)
            throw new InvalidOperationException($"Cet article a déjà {_options.MaxPerItem} photos : c'est le maximum.");

        byte[] bytes = await ReadLimitedAsync(content, ct);
        (string contentType, string extension)? format = PhotoSignature.Detect(bytes);
        if (format is null)
            throw new InvalidOperationException("Format d'image non pris en charge : utilisez une photo JPEG, PNG ou WEBP.");

        string storedName = Guid.NewGuid().ToString("N") + format.Value.extension;
        string path = ResolvePath(storedName);
        Directory.CreateDirectory(_options.RootPath);
        await File.WriteAllBytesAsync(path, bytes, ct);

        var photo = new ItemPhoto
        {
            OrderItemId = itemId,
            StoredFileName = storedName,
            ContentType = format.Value.contentType,
            SizeBytes = bytes.Length,
            Caption = cleanCaption,
            TakenByStaffId = user.StaffId,
            TakenByName = string.IsNullOrWhiteSpace(user.Name) ? null : user.Name,
            CreatedAt = DateTime.Now
        };

        try
        {
            _db.ItemPhotos.Add(photo);
            await _db.SaveChangesAsync(ct);
        }
        catch
        {
            TryDelete(path);
            throw;
        }

        await _audit.LogAsync(user, "photo-add", nameof(Order), orderId.ToString(),
            $"Photo ajoutée sur {item.Order.TicketNumber}" + (cleanCaption is null ? string.Empty : $" ({cleanCaption})"), ct: ct);
        return ToDto(photo, orderId);
    }

    public async Task<IReadOnlyList<ItemPhotoDto>> GetForItemAsync(int orderId, int itemId, CancellationToken ct = default)
    {
        if (!await _db.OrderItems.AnyAsync(i => i.Id == itemId && i.OrderId == orderId, ct))
            throw new KeyNotFoundException("Article introuvable.");

        List<ItemPhoto> photos = await _db.ItemPhotos.AsNoTracking()
            .Where(p => p.OrderItemId == itemId)
            .OrderBy(p => p.CreatedAt).ThenBy(p => p.Id)
            .ToListAsync(ct);
        return photos.Select(p => ToDto(p, orderId)).ToList();
    }

    public async Task<IReadOnlyList<ItemPhotoDto>> GetForOrderAsync(int orderId, CancellationToken ct = default)
    {
        if (!await _db.Orders.AnyAsync(o => o.Id == orderId, ct))
            throw new KeyNotFoundException("Commande introuvable.");

        return await QueryForOrder(orderId, ct);
    }

    /// <summary>Photos d'une commande du client ; <c>null</c> si la commande n'est pas la sienne.</summary>
    public async Task<IReadOnlyList<ItemPhotoDto>?> GetForClientOrderAsync(int clientId, int orderId, CancellationToken ct = default)
    {
        if (!await _db.Orders.AnyAsync(o => o.Id == orderId && o.ClientId == clientId, ct))
            return null;

        return await QueryForOrder(orderId, ct);
    }

    /// <summary>Fichier d'une photo ; <c>clientId</c> limite l'accès aux commandes de ce client. <c>null</c> si introuvable.</summary>
    public async Task<PhotoFile?> GetFileAsync(int photoId, int? clientId, CancellationToken ct = default)
    {
        ItemPhoto? photo = await _db.ItemPhotos.AsNoTracking()
            .Include(p => p.OrderItem).ThenInclude(i => i.Order)
            .FirstOrDefaultAsync(p => p.Id == photoId, ct);
        if (photo is null) return null;
        if (clientId.HasValue && photo.OrderItem.Order.ClientId != clientId.Value) return null;

        string path;
        try
        {
            path = ResolvePath(photo.StoredFileName);
        }
        catch (InvalidOperationException)
        {
            return null;
        }

        return File.Exists(path) ? new PhotoFile(path, photo.ContentType) : null;
    }

    public async Task DeleteAsync(int photoId, CurrentUser user, CancellationToken ct = default)
    {
        ItemPhoto photo = await _db.ItemPhotos
            .Include(p => p.OrderItem).ThenInclude(i => i.Order)
            .FirstOrDefaultAsync(p => p.Id == photoId, ct)
            ?? throw new KeyNotFoundException("Photo introuvable.");

        string ticket = photo.OrderItem.Order.TicketNumber;
        int orderId = photo.OrderItem.OrderId;
        string stored = photo.StoredFileName;

        _db.ItemPhotos.Remove(photo);
        await _db.SaveChangesAsync(ct);

        try
        {
            TryDelete(ResolvePath(stored));
        }
        catch (InvalidOperationException)
        {
            // Nom invalide en base : rien à supprimer sur le disque.
        }

        await _audit.LogAsync(user, "photo-delete", nameof(Order), orderId.ToString(), $"Photo supprimée sur {ticket}", ct: ct);
    }

    /// <summary>
    /// Chemin disque d'un nom stocké. Le nom doit avoir la forme générée par ce service (GUID hexadécimal + extension
    /// connue) : tout autre nom (« ../x », séparateur, chemin absolu) est refusé, et le chemin final doit rester sous la racine.
    /// </summary>
    public string ResolvePath(string storedFileName)
    {
        if (!StoredNamePattern.IsMatch(storedFileName))
            throw new InvalidOperationException("Nom de fichier de photo invalide.");

        string root = Path.GetFullPath(_options.RootPath);
        string full = Path.GetFullPath(Path.Combine(root, storedFileName));
        if (!full.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Nom de fichier de photo invalide.");

        return full;
    }

    private async Task<IReadOnlyList<ItemPhotoDto>> QueryForOrder(int orderId, CancellationToken ct)
    {
        List<ItemPhoto> photos = await _db.ItemPhotos.AsNoTracking()
            .Where(p => p.OrderItem.OrderId == orderId)
            .OrderBy(p => p.OrderItemId).ThenBy(p => p.CreatedAt).ThenBy(p => p.Id)
            .ToListAsync(ct);
        return photos.Select(p => ToDto(p, orderId)).ToList();
    }

    private async Task<byte[]> ReadLimitedAsync(Stream content, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        byte[] chunk = new byte[81920];
        int read;
        while ((read = await content.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + read > _options.MaxBytes)
                throw new InvalidOperationException($"Photo trop lourde : {_options.MaxBytes / (1024 * 1024)} Mo au maximum.");
            buffer.Write(chunk, 0, read);
        }

        if (buffer.Length == 0)
            throw new InvalidOperationException("Le fichier est vide.");

        return buffer.ToArray();
    }

    private static string? CleanCaption(string? caption)
    {
        if (string.IsNullOrWhiteSpace(caption)) return null;
        string text = new(caption.Where(c => !char.IsControl(c)).ToArray());
        text = text.Trim();
        if (text.Length > 200)
            throw new ArgumentException("La légende ne peut pas dépasser 200 caractères.");
        return text.Length == 0 ? null : text;
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static ItemPhotoDto ToDto(ItemPhoto p, int orderId) => new(
        p.Id, orderId, p.OrderItemId, p.ContentType, p.SizeBytes, p.Caption, p.TakenByName, p.CreatedAt);
}
