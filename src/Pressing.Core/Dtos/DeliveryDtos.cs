namespace Pressing.Core.Dtos;

public record DeliveryZoneDto(int Id, string Name, decimal Fee, int SortOrder, bool IsActive);

public record SaveDeliveryZoneRequest(string Name, decimal Fee, int SortOrder, bool IsActive);

public record CourierDto(int Id, string Name, string? Phone, bool IsActive, int MissionsToday);

public record SaveCourierRequest(string Name, string? Phone, bool IsActive);

public record DeliveryMissionDto(
    int Id,
    DeliveryKind Kind,
    string KindLabel,
    DeliveryStatus Status,
    string StatusLabel,
    DeliverySource Source,
    int ClientId,
    string ClientName,
    string ClientPhone,
    int? OrderId,
    string? TicketNumber,
    int? ZoneId,
    string? ZoneName,
    int? CourierId,
    string? CourierName,
    string Address,
    string? Landmark,
    string ContactPhone,
    DateTime ScheduledDate,
    DeliverySlot Slot,
    string SlotLabel,
    int Sequence,
    decimal Fee,
    decimal AmountToCollect,
    string? Notes,
    string? ProofRecipient,
    string? ProofNote,
    decimal CollectedAmount,
    string? FailureReason,
    DateTime? CompletedAt,
    DateTime CreatedAt)
{
    public bool IsOpen => Status is DeliveryStatus.Requested or DeliveryStatus.Scheduled or DeliveryStatus.OnTheWay;
}

/// <summary>Création par le personnel ; <c>OrderId</c> est obligatoire pour une livraison.</summary>
public record CreateDeliveryRequest(
    DeliveryKind Kind,
    int ClientId,
    int? OrderId,
    string Address,
    string? Landmark,
    string? ContactPhone,
    DateTime ScheduledDate,
    DeliverySlot Slot,
    int? ZoneId,
    int? CourierId,
    decimal? Fee,
    string? Notes);

/// <summary>Planification : date, créneau, livreur, zone, ordre de passage (une mission « à confirmer » devient « planifiée »).</summary>
public record UpdateDeliveryRequest(
    DateTime ScheduledDate,
    DeliverySlot Slot,
    int? ZoneId,
    int? CourierId,
    decimal Fee,
    string Address,
    string? Landmark,
    string ContactPhone,
    string? Notes,
    int Sequence);

/// <summary>Preuve de remise (nom de la personne qui a reçu) et somme encaissée par le livreur.</summary>
public record CompleteDeliveryRequest(string Recipient, string? Note, decimal CollectedAmount, PaymentMethod Method);

public record DeliveryReasonRequest(string Reason);

public record DeliverySlotDto(DateTime Date, DeliverySlot Slot, string SlotLabel, int Capacity, int Booked, bool Available);

/// <summary>Demande de collecte ou de livraison depuis l'espace client (à confirmer par le pressing).</summary>
public record PortalDeliveryRequest(
    DeliveryKind Kind,
    int? OrderId,
    string Address,
    string? Landmark,
    string? ContactPhone,
    DateTime ScheduledDate,
    DeliverySlot Slot,
    int? ZoneId,
    string? Notes);

/// <summary>Zones desservies et créneaux des 14 prochains jours, pour le formulaire de l'espace client.</summary>
public record PortalDeliveryOptionsDto(IReadOnlyList<DeliveryZoneDto> Zones, IReadOnlyList<DeliverySlotDto> Slots);
