using Pressing.Core.Entities.Complaints;

namespace Pressing.Core.Dtos;

public record CreateComplaintRequest(
    int OrderId,
    int? OrderItemId,
    ComplaintType Type,
    string Description,
    int? AssignedStaffId,
    string? Comment);

public record UpdateComplaintRequest(
    ComplaintStatus Status,
    string? Resolution,
    int? AssignedStaffId,
    string? Comment);

public record ComplaintHistoryDto(
    int Id,
    int? StaffUserId,
    string? StaffName,
    ComplaintStatus? PreviousStatus,
    ComplaintStatus NewStatus,
    string? Comment,
    DateTime CreatedAt);

public record ComplaintDto(
    int Id,
    int OrderId,
    string TicketNumber,
    string ClientName,
    string ClientPhone,
    int? OrderItemId,
    string? ItemDescription,
    string? CategoryName,
    ComplaintType Type,
    string Description,
    ComplaintStatus Status,
    string? Resolution,
    int? AssignedStaffId,
    string? AssignedStaffName,
    int? CreatedByStaffId,
    string? CreatedByStaffName,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    DateTime? ResolvedAt,
    IReadOnlyList<ComplaintHistoryDto> History);
