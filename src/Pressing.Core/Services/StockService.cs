using Microsoft.EntityFrameworkCore;
using Pressing.Core.Data;
using Pressing.Core.Dtos;
using Pressing.Core.Entities;
using Pressing.Core.Security;

namespace Pressing.Core.Services;

/// <summary>
/// Stock de consommables : fiche article (unité, seuil d'alerte), mouvements (achat, consommation, inventaire,
/// perte), historique, synthèse et alerte au personnel quand un article passe sous son seuil.
/// </summary>
public sealed class StockService
{
    public const decimal MaxQuantity = 1_000_000m;

    private readonly PressingDbContext _db;
    private readonly NotificationService _notifications;
    private readonly AuditService _audit;
    private readonly ExpenseService _expenses;

    public StockService(PressingDbContext db, NotificationService notifications, AuditService audit, ExpenseService expenses)
    {
        _db = db;
        _notifications = notifications;
        _audit = audit;
        _expenses = expenses;
    }

    public async Task<IReadOnlyList<StockItemDto>> ListAsync(bool includeInactive = false, CancellationToken ct = default)
    {
        IQueryable<StockItem> query = _db.StockItems.AsNoTracking();
        if (!includeInactive) query = query.Where(i => i.IsActive);
        List<StockItem> items = await query.OrderBy(i => i.Category).ThenBy(i => i.Name).ToListAsync(ct);
        Dictionary<int, decimal> used = await UsageLast30DaysAsync(ct);
        return items.Select(i => ToDto(i, used.GetValueOrDefault(i.Id))).ToList();
    }

    public async Task<StockItemDto> SaveAsync(int? id, SaveStockItemRequest request, CurrentUser user, CancellationToken ct = default)
    {
        string name = Clean(request.Name, 120, "Le nom de l'article");
        string unit = Clean(request.Unit, 20, "L'unité");
        if (!StockCategories.All.Contains(request.Category)) throw new ArgumentException("Catégorie de consommable inconnue.");
        if (request.AlertThreshold < 0 || request.AlertThreshold > MaxQuantity) throw new ArgumentException("Le seuil d'alerte est invalide.");
        if (await _db.StockItems.AnyAsync(i => i.Id != (id ?? 0) && i.Name.ToLower() == name.ToLower(), ct))
            throw new InvalidOperationException("Un article de stock porte déjà ce nom.");

        StockItem item = id is int existing
            ? await _db.StockItems.FirstOrDefaultAsync(i => i.Id == existing, ct) ?? throw new KeyNotFoundException("Article introuvable.")
            : _db.StockItems.Add(new StockItem { CreatedAt = DateTime.Now }).Entity;
        item.Name = name;
        item.Category = request.Category;
        item.Unit = unit;
        item.AlertThreshold = Math.Round(request.AlertThreshold, 2, MidpointRounding.AwayFromZero);
        item.IsActive = request.IsActive;
        item.UpdatedAt = DateTime.Now;
        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync(user, id is null ? "create" : "update", nameof(StockItem), item.Id.ToString(),
            $"Article de stock « {item.Name} » ({item.Unit}, seuil {item.AlertThreshold:0.##})", ct: ct);
        return ToDto(item, 0);
    }

    /// <summary>Enregistre un mouvement ; une sortie ne peut pas rendre le stock négatif.</summary>
    public async Task<StockItemDto> MoveAsync(int itemId, StockMovementRequest request, CurrentUser user, CancellationToken ct = default)
    {
        if (!Enum.IsDefined(request.Type)) throw new ArgumentException("Type de mouvement inconnu.");
        decimal quantity = Math.Round(request.Quantity, 2, MidpointRounding.AwayFromZero);
        if (quantity < 0 || quantity > MaxQuantity || (quantity == 0 && request.Type != StockMovementType.Adjustment))
            throw new ArgumentException("La quantité doit être positive.");
        InputLimits.RequireAmountInRange(request.UnitCost, "Le coût unitaire");

        StockItem item = await _db.StockItems.FirstOrDefaultAsync(i => i.Id == itemId, ct)
            ?? throw new KeyNotFoundException("Article introuvable.");
        if (!item.IsActive) throw new InvalidOperationException($"« {item.Name} » n'est plus suivi en stock.");

        decimal delta = request.Type switch
        {
            StockMovementType.Purchase => quantity,
            StockMovementType.Adjustment => quantity - item.Quantity,
            _ => -quantity
        };
        if (request.CreateExpense && (request.Type != StockMovementType.Purchase || request.UnitCost <= 0))
        {
            throw new ArgumentException("Seul un achat avec un coût unitaire peut être enregistré en dépense.");
        }

        if (item.Quantity + delta < 0)
        {
            throw new InvalidOperationException(
                $"Stock insuffisant : il reste {item.Quantity:0.##} {item.Unit} de « {item.Name} ». Faites un inventaire si le stock réel diffère.");
        }

        bool wasLow = item.AlertThreshold > 0 && item.Quantity <= item.AlertThreshold;
        item.Quantity += delta;
        if (request.Type == StockMovementType.Purchase && request.UnitCost > 0) item.UnitCost = request.UnitCost;
        item.UpdatedAt = DateTime.Now;
        var movement = new StockMovement
        {
            StockItemId = item.Id,
            Type = request.Type,
            Quantity = delta,
            QuantityAfter = item.Quantity,
            UnitCost = request.Type == StockMovementType.Purchase ? request.UnitCost : item.UnitCost,
            Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim()[..Math.Min(300, request.Note.Trim().Length)],
            StaffUserId = user.StaffId,
            StaffName = string.IsNullOrWhiteSpace(user.Name) ? null : user.Name,
            CreatedAt = DateTime.Now
        };
        _db.StockMovements.Add(movement);

        // Achat payé : la dépense est créée dans la même transaction (refusée si la caisse du jour est déjà clôturée).
        await using var transaction = await _db.Database.BeginTransactionAsync(ct);
        await _db.SaveChangesAsync(ct);
        if (request.CreateExpense)
        {
            ExpenseDto expense = await _expenses.CreateAsync(new CreateExpenseRequest(
                DateTime.Today, "Produits et consommables", $"{item.Name} : {quantity:0.##} {item.Unit}"[..Math.Min(120, $"{item.Name} : {quantity:0.##} {item.Unit}".Length)],
                Math.Round(quantity * request.UnitCost, 0, MidpointRounding.AwayFromZero), request.ExpenseMethod,
                request.ExpenseFromTill, request.Supplier), user, ct);
            movement.ExpenseId = expense.Id;
            await _db.SaveChangesAsync(ct);
        }

        await transaction.CommitAsync(ct);

        bool isLow = item.AlertThreshold > 0 && item.Quantity <= item.AlertThreshold;
        if (isLow && !wasLow)
        {
            await _notifications.NotifyAsync("Stock bas",
                $"{item.Name} : {item.Quantity:0.##} {item.Unit} restant(s) (seuil {item.AlertThreshold:0.##})", NotificationKind.Warning, null, ct);
        }

        await _audit.LogAsync(user, "stock-" + request.Type.ToString().ToLowerInvariant(), nameof(StockItem), item.Id.ToString(),
            $"{request.Type.Label()} « {item.Name} » : {delta:+0.##;-0.##} {item.Unit} → {item.Quantity:0.##}", ct: ct);
        return ToDto(item, (await UsageLast30DaysAsync(ct)).GetValueOrDefault(item.Id));
    }

    public async Task<IReadOnlyList<StockMovementDto>> HistoryAsync(int? itemId, DateTime from, DateTime to, CancellationToken ct = default)
    {
        DateTime start = from.Date, end = to.Date.AddDays(1);
        if (end <= start || (end - start).TotalDays > 400) throw new ArgumentException("La période est invalide (400 jours au plus).");
        var rows = await _db.StockMovements.AsNoTracking()
            .Where(m => m.CreatedAt >= start && m.CreatedAt < end && (itemId == null || m.StockItemId == itemId))
            .Join(_db.StockItems.AsNoTracking(), m => m.StockItemId, i => i.Id, (m, i) => new { m, i.Name, i.Unit })
            .ToListAsync(ct);
        return rows.OrderByDescending(r => r.m.CreatedAt).ThenByDescending(r => r.m.Id).Take(500)
            .Select(r => new StockMovementDto(r.m.Id, r.m.StockItemId, r.Name, r.Unit, r.m.Type, r.m.Type.Label(), r.m.Quantity,
                r.m.QuantityAfter, r.m.UnitCost, r.m.ExpenseId, r.m.Note, r.m.StaffName, r.m.CreatedAt))
            .ToList();
    }

    public async Task<StockSummaryDto> SummaryAsync(CancellationToken ct = default)
    {
        List<StockItem> items = await _db.StockItems.AsNoTracking().Where(i => i.IsActive).ToListAsync(ct);
        DateTime monthStart = new(DateTime.Today.Year, DateTime.Today.Month, 1);
        var month = await _db.StockMovements.AsNoTracking()
            .Where(m => m.CreatedAt >= monthStart)
            .Select(m => new { m.Type, m.Quantity, m.UnitCost })
            .ToListAsync(ct);
        return new StockSummaryDto(
            items.Sum(i => Math.Max(0, i.Quantity) * i.UnitCost),
            items.Count(i => i.AlertThreshold > 0 && i.Quantity <= i.AlertThreshold),
            month.Where(m => m.Type == StockMovementType.Purchase).Sum(m => m.Quantity * m.UnitCost),
            month.Where(m => m.Type is StockMovementType.Usage or StockMovementType.Loss).Sum(m => -m.Quantity * m.UnitCost));
    }

    private async Task<Dictionary<int, decimal>> UsageLast30DaysAsync(CancellationToken ct)
    {
        DateTime since = DateTime.Today.AddDays(-30);
        var rows = await _db.StockMovements.AsNoTracking()
            .Where(m => m.CreatedAt >= since && m.Type == StockMovementType.Usage)
            .Select(m => new { m.StockItemId, m.Quantity })
            .ToListAsync(ct);
        return rows.GroupBy(r => r.StockItemId).ToDictionary(g => g.Key, g => -g.Sum(r => r.Quantity));
    }

    private static string Clean(string? value, int max, string label)
    {
        string v = (value ?? string.Empty).Trim();
        if (v.Length == 0 || v.Length > max) throw new ArgumentException($"{label} est obligatoire ({max} caractères au plus).");
        return v;
    }

    private static StockItemDto ToDto(StockItem i, decimal used) =>
        new(i.Id, i.Name, i.Category, i.Unit, i.Quantity, i.AlertThreshold, i.UnitCost, i.IsActive, i.UpdatedAt, used);
}
