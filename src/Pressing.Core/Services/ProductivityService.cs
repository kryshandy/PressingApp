using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Pressing.Core.Data;
using Pressing.Core.Dtos;
using Pressing.Core.Entities;
using Pressing.Core.Security;

namespace Pressing.Core.Services;

/// <summary>
/// Productivité par employé sur un mois : dépôts enregistrés, articles, chiffre d'affaires, encaissements, retraits,
/// et avancement des objectifs mensuels fixés par un manager.
/// </summary>
public sealed class ProductivityService
{
    public const int MaxOrderTarget = 100_000;
    public const decimal MaxSalesTarget = 1_000_000_000m;

    private readonly PressingDbContext _db;
    private readonly AuditService _audit;
    private readonly TimeProvider _time;

    public ProductivityService(PressingDbContext db, AuditService audit, TimeProvider? time = null)
    {
        _db = db;
        _audit = audit;
        _time = time ?? TimeProvider.System;
    }

    /// <summary>Mois « aaaa-MM » (null = mois en cours) → bornes [début, fin[.</summary>
    public (DateTime From, DateTime To, string Label) ParseMonth(string? month)
    {
        DateTime start;
        if (string.IsNullOrWhiteSpace(month))
        {
            DateTime today = _time.GetLocalNow().Date;
            start = new DateTime(today.Year, today.Month, 1);
        }
        else if (!DateTime.TryParseExact(month.Trim(), "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out start))
        {
            throw new ArgumentException("Mois attendu au format aaaa-MM (ex. 2026-12).");
        }

        return (start, start.AddMonths(1), start.ToString("yyyy-MM", CultureInfo.InvariantCulture));
    }

    public async Task<ProductivityReportDto> ReportAsync(string? month, CancellationToken ct = default)
    {
        (DateTime from, DateTime to, string label) = ParseMonth(month);

        List<StaffUser> staff = await _db.StaffUsers.AsNoTracking().OrderBy(s => s.FullName).ToListAsync(ct);

        var orders = await _db.Orders.AsNoTracking()
            .Where(o => o.CreatedByStaffId != null && o.CreatedAt >= from && o.CreatedAt < to && o.Status != OrderStatus.Cancelled)
            .Select(o => new { StaffId = o.CreatedByStaffId!.Value, o.Total, Items = o.Items.Sum(i => i.Quantity) })
            .ToListAsync(ct);

        var payments = await _db.Payments.AsNoTracking()
            .Where(p => p.StaffUserId != null && p.PaidAt >= from && p.PaidAt < to)
            .Select(p => new { StaffId = p.StaffUserId!.Value, p.Amount, p.Type })
            .ToListAsync(ct);

        var pickups = await _db.Pickups.AsNoTracking()
            .Where(p => p.StaffUserId != null && p.PickedUpAt >= from && p.PickedUpAt < to)
            .GroupBy(p => p.StaffUserId!.Value)
            .Select(g => new { StaffId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.StaffId, g => g.Count, ct);

        var rows = new List<StaffProductivityDto>();
        foreach (StaffUser user in staff)
        {
            var mine = orders.Where(o => o.StaffId == user.Id).ToList();
            decimal collected = payments.Where(p => p.StaffId == user.Id)
                .Sum(p => p.Type == PaymentType.Refund ? -Math.Abs(p.Amount) : p.Amount);
            int pickupCount = pickups.GetValueOrDefault(user.Id);

            // Un employé inactif sans activité ce mois-ci n'encombre pas le tableau.
            if (!user.IsActive && mine.Count == 0 && collected == 0 && pickupCount == 0) continue;

            decimal sales = mine.Sum(o => o.Total);
            rows.Add(new StaffProductivityDto(
                user.Id, user.FullName, RoleLabel(user.Role), user.IsActive,
                mine.Count, mine.Sum(o => o.Items), sales, collected, pickupCount,
                mine.Count == 0 ? 0 : Math.Round(sales / mine.Count, 0),
                user.MonthlyOrderTarget, user.MonthlySalesTarget,
                Progress(mine.Count, user.MonthlyOrderTarget),
                Progress(sales, user.MonthlySalesTarget)));
        }

        return new ProductivityReportDto(
            label, from, to.AddDays(-1), ExpectedProgress(from, to),
            rows.OrderByDescending(r => r.Sales).ThenBy(r => r.FullName).ToList(),
            rows.Sum(r => r.Orders), rows.Sum(r => r.Items), rows.Sum(r => r.Sales), rows.Sum(r => r.Collected));
    }

    public async Task<StaffProductivityDto> SetObjectivesAsync(int staffId, StaffObjectivesRequest request, CurrentUser user, CancellationToken ct = default)
    {
        if (request.MonthlyOrderTarget is < 0 or > MaxOrderTarget)
            throw new ArgumentException($"Objectif de dépôts : entre 0 et {MaxOrderTarget:N0} par mois.");
        if (request.MonthlySalesTarget < 0 || request.MonthlySalesTarget > MaxSalesTarget)
            throw new ArgumentException("Objectif de chiffre d'affaires : montant positif, 1 milliard au plus.");

        StaffUser staff = await _db.StaffUsers.FirstOrDefaultAsync(s => s.Id == staffId, ct)
            ?? throw new KeyNotFoundException("Employé introuvable.");
        staff.MonthlyOrderTarget = request.MonthlyOrderTarget;
        staff.MonthlySalesTarget = Math.Round(request.MonthlySalesTarget, 0);
        staff.UpdatedAt = _time.GetLocalNow().DateTime;
        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync(user, "staff-objectives", nameof(StaffUser), staff.Id.ToString(),
            $"Objectifs de {staff.FullName} : {staff.MonthlyOrderTarget} dépôts, {staff.MonthlySalesTarget:N0} FCFA par mois", ct: ct);

        ProductivityReportDto report = await ReportAsync(null, ct);
        return report.Staff.FirstOrDefault(r => r.StaffId == staff.Id)
               ?? new StaffProductivityDto(staff.Id, staff.FullName, RoleLabel(staff.Role), staff.IsActive, 0, 0, 0, 0, 0, 0,
                   staff.MonthlyOrderTarget, staff.MonthlySalesTarget,
                   Progress(0, staff.MonthlyOrderTarget), Progress(0m, staff.MonthlySalesTarget));
    }

    public static decimal? Progress(decimal done, decimal target) =>
        target <= 0 ? null : Math.Round(done * 100m / target, 1);

    private decimal ExpectedProgress(DateTime from, DateTime to)
    {
        DateTime now = _time.GetLocalNow().DateTime;
        if (now >= to) return 100m;
        if (now <= from) return 0m;
        return Math.Round((decimal)((now - from).TotalHours / (to - from).TotalHours) * 100m, 1);
    }

    private static string RoleLabel(UserRole role) => role switch
    {
        UserRole.Admin => "Administrateur",
        UserRole.Manager => "Manager",
        _ => "Caissier"
    };
}
