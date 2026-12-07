using Microsoft.EntityFrameworkCore;
using Pressing.Core.Data;
using Pressing.Core.Dtos;
using Pressing.Core.Entities;
using Pressing.Core.Security;

namespace Pressing.Core.Services;

/// <summary>Dépenses du pressing et résultat de la période (encaissements nets − dépenses).</summary>
public sealed class ExpenseService
{
    private readonly PressingDbContext _db;
    private readonly AuditService _audit;
    private readonly TimeProvider _time;

    public ExpenseService(PressingDbContext db, AuditService audit, TimeProvider time)
    {
        _db = db;
        _audit = audit;
        _time = time;
    }

    public async Task<List<ExpenseDto>> ListAsync(DateTime from, DateTime to, CancellationToken ct = default)
    {
        (DateTime start, DateTime end) = Range(from, to);
        List<Expense> rows = await _db.Expenses.AsNoTracking()
            .Where(e => e.Date >= start && e.Date < end)
            .ToListAsync(ct);
        return rows.OrderByDescending(e => e.Date).ThenByDescending(e => e.Id).Select(ToDto).ToList();
    }

    public async Task<ExpenseDto> CreateAsync(CreateExpenseRequest request, CurrentUser user, CancellationToken ct = default)
    {
        if (!user.StaffId.HasValue) throw new InvalidOperationException("Seul le personnel peut enregistrer une dépense.");
        DateTime day = request.Date.Date;
        DateTime today = _time.GetLocalNow().Date;
        if (day > today) throw new ArgumentException("La date d'une dépense ne peut pas être dans le futur.");
        if (day < today.AddYears(-1)) throw new ArgumentException("La date d'une dépense ne peut pas remonter à plus d'un an.");
        if (!ExpenseCategories.All.Contains(request.Category)) throw new ArgumentException("Catégorie de dépense inconnue.");
        string label = (request.Label ?? string.Empty).Trim();
        if (label.Length is 0 or > 120) throw new ArgumentException("Le libellé est obligatoire (120 caractères au plus).");
        if (request.Amount <= 0) throw new ArgumentException("Le montant d'une dépense doit être positif.");
        if (request.Method == PaymentMethod.Wallet) throw new ArgumentException("Une dépense ne se paie pas avec un porte-monnaie client.");
        InputLimits.RequireAmountInRange(request.Amount, "Le montant de la dépense");
        string? supplier = string.IsNullOrWhiteSpace(request.Supplier) ? null : request.Supplier.Trim();
        if (supplier is { Length: > 80 }) throw new ArgumentException("Le fournisseur ne peut pas dépasser 80 caractères.");
        bool fromTill = request.FromTill && request.Method == PaymentMethod.Cash;
        if (fromTill) await RequireOpenDayAsync(day, ct);

        var expense = new Expense
        {
            Date = day, Category = request.Category, Label = label, Amount = request.Amount, Method = request.Method,
            FromTill = fromTill, Supplier = supplier, CreatedByStaffId = user.StaffId, CreatedByName = user.Name
        };
        _db.Expenses.Add(expense);
        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync(user, "create", "Expense", expense.Id.ToString(),
            $"Dépense {expense.Amount:N0} · {expense.Category} · {expense.Label}{(fromTill ? " (caisse)" : string.Empty)}", ct: ct);
        return ToDto(expense);
    }

    public async Task DeleteAsync(int id, CurrentUser user, CancellationToken ct = default)
    {
        Expense expense = await _db.Expenses.FirstOrDefaultAsync(e => e.Id == id, ct)
                          ?? throw new KeyNotFoundException("Dépense introuvable.");
        if (expense.FromTill) await RequireOpenDayAsync(expense.Date, ct);
        _db.Expenses.Remove(expense);
        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync(user, "delete", "Expense", id.ToString(),
            $"Dépense supprimée : {expense.Amount:N0} · {expense.Category} · {expense.Label}", ct: ct);
    }

    public async Task<ExpenseSummaryDto> SummaryAsync(DateTime from, DateTime to, CancellationToken ct = default)
    {
        (DateTime start, DateTime end) = Range(from, to);
        var expenses = await _db.Expenses.AsNoTracking()
            .Where(e => e.Date >= start && e.Date < end)
            .Select(e => new { e.Category, e.Amount })
            .ToListAsync(ct);
        var payments = await _db.Payments.AsNoTracking()
            .Where(p => p.PaidAt >= start && p.PaidAt < end)
            .Select(p => new { p.Amount, p.Type })
            .ToListAsync(ct);

        decimal revenue = payments.Sum(p => p.Type == PaymentType.Refund ? -p.Amount : p.Amount);
        decimal spent = expenses.Sum(e => e.Amount);
        List<ExpenseCategoryTotalDto> byCategory = expenses
            .GroupBy(e => e.Category)
            .Select(g => new ExpenseCategoryTotalDto(g.Key, g.Sum(e => e.Amount), g.Count()))
            .OrderByDescending(c => c.Amount)
            .ToList();
        return new ExpenseSummaryDto(start, end.AddDays(-1), revenue, spent, revenue - spent, byCategory);
    }

    /// <summary>Espèces sorties du tiroir ce jour-là (déduites des espèces attendues à la clôture).</summary>
    public static async Task<decimal> CashFromTillAsync(PressingDbContext db, DateTime day, CancellationToken ct)
    {
        DateTime start = day.Date, end = start.AddDays(1);
        List<decimal> amounts = await db.Expenses.AsNoTracking()
            .Where(e => e.FromTill && e.Method == PaymentMethod.Cash && e.Date >= start && e.Date < end)
            .Select(e => e.Amount)
            .ToListAsync(ct);
        return amounts.Sum();
    }

    private async Task RequireOpenDayAsync(DateTime day, CancellationToken ct)
    {
        bool closed = await _db.CashClosings.AnyAsync(c => c.BusinessDate == day && c.Status == CashClosingStatus.Validated, ct);
        if (closed)
            throw new InvalidOperationException(
                $"La caisse du {day:dd/MM/yyyy} est déjà clôturée et validée : une sortie de caisse ne peut plus y être ajoutée ni retirée.");
    }

    private static (DateTime Start, DateTime End) Range(DateTime from, DateTime to)
    {
        DateTime start = from.Date, end = to.Date.AddDays(1);
        if (end <= start) throw new ArgumentException("La période est invalide.");
        if ((end - start).TotalDays > 400) throw new ArgumentException("La période ne peut pas dépasser 400 jours.");
        return (start, end);
    }

    private static ExpenseDto ToDto(Expense e) =>
        new(e.Id, e.Date, e.Category, e.Label, e.Amount, e.Method, e.FromTill, e.Supplier, e.CreatedByName, e.CreatedAt);
}
