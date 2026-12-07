namespace Pressing.Core.Dtos;

public record ItemPhotoDto(
    int Id,
    int OrderId,
    int OrderItemId,
    string ContentType,
    long SizeBytes,
    string? Caption,
    string? TakenByName,
    DateTime CreatedAt);
