using Microsoft.EntityFrameworkCore;
using Pressing.Core.Data;
using Pressing.Core.Dtos;
using Pressing.Core.Entities;
using Pressing.Core.Entities.Complaints;
using Pressing.Core.Security;

namespace Pressing.Core.Services;

public class ComplaintService
{
    private readonly PressingDbContext _db;
    private readonly TimeProvider _time;

    public ComplaintService(PressingDbContext db, TimeProvider time)
    {
        _db = db;
        _time = time;
    }

    public async Task<IReadOnlyList<ComplaintDto>> GetAsync(
        ComplaintStatus? status = null,
        int? orderId = null,
        CancellationToken ct = default)
    {
        IQueryable<Complaint> query = _db.Complaints
            .AsNoTracking()
            .Include(c => c.Order).ThenInclude(o => o.Client)
            .Include(c => c.OrderItem).ThenInclude(i => i!.Category)
            .Include(c => c.AssignedStaff)
            .Include(c => c.CreatedByStaff)
            .Include(c => c.History).ThenInclude(h => h.StaffUser);

        if (status.HasValue)
            query = query.Where(c => c.Status == status.Value);

        if (orderId.HasValue)
            query = query.Where(c => c.OrderId == orderId.Value);

        List<Complaint> complaints = await query
            .OrderByDescending(c => c.CreatedAt)
            .ThenByDescending(c => c.Id)
            .Take(500)
            .ToListAsync(ct);

        return complaints.Select(ToDto).ToList();
    }

    public async Task<ComplaintDto> GetByIdAsync(int id, CancellationToken ct = default)
    {
        Complaint complaint = await QueryDetails()
            .FirstOrDefaultAsync(c => c.Id == id, ct)
            ?? throw new KeyNotFoundException("Réclamation introuvable.");

        return ToDto(complaint);
    }

    public async Task<ComplaintDto> CreateAsync(
        CreateComplaintRequest request,
        CurrentUser current,
        CancellationToken ct = default)
    {
        int staffId = RequireStaff(current);

        if (!Enum.IsDefined(typeof(ComplaintType), request.Type))
            throw new ArgumentException("Type de réclamation invalide.");

        string description = request.Description?.Trim() ?? string.Empty;
        if (description.Length == 0 || description.Length > 2000)
            throw new ArgumentException("La description est obligatoire et limitée à 2000 caractères.");

        string? comment = NormalizeComment(request.Comment);

        Order order = await _db.Orders
            .Include(o => o.Client)
            .FirstOrDefaultAsync(o => o.Id == request.OrderId, ct)
            ?? throw new KeyNotFoundException("Commande introuvable.");

        if (request.OrderItemId.HasValue)
        {
            bool itemBelongsToOrder = await _db.OrderItems.AnyAsync(
                i => i.Id == request.OrderItemId.Value && i.OrderId == request.OrderId, ct);

            if (!itemBelongsToOrder)
                throw new ArgumentException("L'article indiqué n'appartient pas à cette commande.");
        }

        await EnsureStaffExistsAsync(request.AssignedStaffId, ct);

        DateTime now = _time.GetLocalNow().DateTime;

        Complaint complaint = new()
        {
            OrderId = order.Id,
            OrderItemId = request.OrderItemId,
            AssignedStaffId = request.AssignedStaffId,
            CreatedByStaffId = staffId,
            Type = request.Type,
            Description = description,
            Status = ComplaintStatus.New,
            CreatedAt = now,
            UpdatedAt = now
        };

        complaint.History.Add(new ComplaintHistory
        {
            StaffUserId = staffId,
            PreviousStatus = null,
            NewStatus = ComplaintStatus.New,
            Comment = comment ?? "Réclamation créée.",
            CreatedAt = now
        });

        _db.Complaints.Add(complaint);
        await _db.SaveChangesAsync(ct);

        return await GetByIdAsync(complaint.Id, ct);
    }

    public async Task<ComplaintDto> UpdateAsync(
        int id,
        UpdateComplaintRequest request,
        CurrentUser current,
        CancellationToken ct = default)
    {
        int staffId = RequireStaff(current);

        if (!Enum.IsDefined(typeof(ComplaintStatus), request.Status))
            throw new ArgumentException("Statut de réclamation invalide.");

        string? resolution = string.IsNullOrWhiteSpace(request.Resolution)
            ? null
            : request.Resolution.Trim();

        if (resolution is { Length: > 2000 })
            throw new ArgumentException("La résolution ne doit pas dépasser 2000 caractères.");

        if (request.Status == ComplaintStatus.Resolved && resolution is null)
            throw new ArgumentException("Une résolution doit être renseignée avant de clôturer la réclamation.");

        string? comment = NormalizeComment(request.Comment);

        Complaint complaint = await _db.Complaints
            .Include(c => c.History)
            .FirstOrDefaultAsync(c => c.Id == id, ct)
            ?? throw new KeyNotFoundException("Réclamation introuvable.");

        await EnsureStaffExistsAsync(request.AssignedStaffId, ct);

        ComplaintStatus previousStatus = complaint.Status;
        DateTime now = _time.GetLocalNow().DateTime;

        complaint.Status = request.Status;
        complaint.Resolution = resolution;
        complaint.AssignedStaffId = request.AssignedStaffId;
        complaint.UpdatedAt = now;

        if (request.Status == ComplaintStatus.Resolved)
        {
            complaint.ResolvedAt ??= now;
        }
        else
        {
            complaint.ResolvedAt = null;
        }

        complaint.History.Add(new ComplaintHistory
        {
            StaffUserId = staffId,
            PreviousStatus = previousStatus,
            NewStatus = request.Status,
            Comment = comment ?? "Réclamation mise à jour.",
            CreatedAt = now
        });

        await _db.SaveChangesAsync(ct);

        return await GetByIdAsync(id, ct);
    }

    private IQueryable<Complaint> QueryDetails() =>
        _db.Complaints
            .AsNoTracking()
            .Include(c => c.Order).ThenInclude(o => o.Client)
            .Include(c => c.OrderItem).ThenInclude(i => i!.Category)
            .Include(c => c.AssignedStaff)
            .Include(c => c.CreatedByStaff)
            .Include(c => c.History).ThenInclude(h => h.StaffUser);

    private static int RequireStaff(CurrentUser current) =>
        current.StaffId ?? throw new UnauthorizedAccessException(
            "Un compte du personnel est nécessaire pour gérer les réclamations.");

    private async Task EnsureStaffExistsAsync(int? staffId, CancellationToken ct)
    {
        if (!staffId.HasValue)
            return;

        bool exists = await _db.Set<StaffUser>()
            .AnyAsync(s => s.Id == staffId.Value && s.IsActive, ct);

        if (!exists)
            throw new ArgumentException("Le membre du personnel affecté est introuvable ou inactif.");
    }

    private static string? NormalizeComment(string? comment)
    {
        string? value = string.IsNullOrWhiteSpace(comment) ? null : comment.Trim();

        if (value is { Length: > 1000 })
            throw new ArgumentException("Le commentaire ne doit pas dépasser 1000 caractères.");

        return value;
    }

    private static ComplaintDto ToDto(Complaint c)
    {
        return new ComplaintDto(
            c.Id,
            c.OrderId,
            c.Order.TicketNumber,
            $"{c.Order.Client.FirstName} {c.Order.Client.LastName}".Trim(),
            c.Order.Client.Phone,
            c.OrderItemId,
            c.OrderItem?.Description,
            c.OrderItem?.Category?.Name,
            c.Type,
            c.Description,
            c.Status,
            c.Resolution,
            c.AssignedStaffId,
            c.AssignedStaff?.FullName,
            c.CreatedByStaffId,
            c.CreatedByStaff?.FullName,
            c.CreatedAt,
            c.UpdatedAt,
            c.ResolvedAt,
            c.History
                .OrderByDescending(h => h.CreatedAt)
                .ThenByDescending(h => h.Id)
                .Select(h => new ComplaintHistoryDto(
                    h.Id,
                    h.StaffUserId,
                    h.StaffUser?.FullName,
                    h.PreviousStatus,
                    h.NewStatus,
                    h.Comment,
                    h.CreatedAt))
                .ToList());
    }
}
