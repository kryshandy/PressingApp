using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Pressing.Core.Data;
using Pressing.Core.Dtos;
using Pressing.Core.Entities;
using Pressing.Core.Security;

namespace Pressing.Core.Services;

/// <summary>
/// Articles non réclamés : liste avec la date à partir de laquelle chaque article peut sortir, dernier avis au client
/// (message ou avis noté), sortie (don, vente, destruction) tracée et irréversible, historique des sorties.
/// Une sortie exige : délai de garde écoulé depuis la date de retrait prévue, et dernier avis donné depuis assez longtemps.
/// </summary>
public sealed class UnclaimedService
{
    private readonly PressingDbContext _db;
    private readonly SettingsService _settings;
    private readonly ReminderService _reminders;
    private readonly AuditService _audit;
    private readonly TimeProvider _time;

    public UnclaimedService(PressingDbContext db, SettingsService settings, ReminderService reminders, AuditService audit, TimeProvider? time = null)
    {
        _db = db;
        _settings = settings;
        _reminders = reminders;
        _audit = audit;
        _time = time ?? TimeProvider.System;
    }

    private DateTime Now => _time.GetLocalNow().DateTime;

    public async Task<UnclaimedPolicyDto> PolicyAsync(CancellationToken ct = default) =>
        new(await IntAsync(SettingsKeys.UnclaimedDisposalDays, 90, ct), await IntAsync(SettingsKeys.UnclaimedNoticeDays, 15, ct));

    public async Task<IReadOnlyList<UnclaimedItemDto>> ListAsync(int take = 200, CancellationToken ct = default)
    {
        take = Math.Clamp(take, 1, 1000);
        UnclaimedPolicyDto policy = await PolicyAsync(ct);
        DateTime now = Now;

        List<OrderItem> items = await _db.OrderItems.AsNoTracking()
            .Include(i => i.Order).ThenInclude(o => o.Client)
            .Include(i => i.Category)
            .Where(i => i.DueDate.HasValue && i.DueDate.Value < now &&
                        i.PickedUpQuantity + i.DisposedQuantity < i.Quantity &&
                        i.Status != ItemStatus.Cancelled && i.Order.Status != OrderStatus.Cancelled)
            .OrderBy(i => i.DueDate)
            .Take(take)
            .ToListAsync(ct);

        return items.Select(i =>
        {
            (DateTime from, string? blocker) = Eligibility(i, i.Order, policy, now);
            return new UnclaimedItemDto(
                i.OrderId, i.Order.TicketNumber, i.Order.Client.FullName, i.Order.Client.Phone, i.Id,
                i.Category.Name, i.Description, i.ServiceType, i.Status, i.DueDate!.Value,
                Math.Max(0, (now.Date - i.DueDate.Value.Date).Days), i.Quantity, i.PickedUpQuantity, i.RemainingQuantity,
                i.Order.UnclaimedNoticeAt, from, blocker is null, blocker);
        }).ToList();
    }

    /// <summary>
    /// Date à partir de laquelle l'article peut sortir (la plus tardive entre fin du délai de garde et fin du délai
    /// après avis) et raison du blocage s'il ne peut pas encore sortir.
    /// </summary>
    public static (DateTime From, string? Blocker) Eligibility(OrderItem item, Order order, UnclaimedPolicyDto policy, DateTime now)
    {
        DateTime keepUntil = item.DueDate!.Value.Date.AddDays(policy.DisposalDays);
        if (order.UnclaimedNoticeAt is not DateTime notice)
            return (keepUntil, "Dernier avis au client non donné.");

        DateTime afterNotice = notice.Date.AddDays(policy.NoticeDays);
        DateTime from = keepUntil > afterNotice ? keepUntil : afterNotice;
        if (now.Date < keepUntil)
            return (from, $"Délai de garde de {policy.DisposalDays} jours non écoulé (jusqu'au {keepUntil:dd/MM/yyyy}).");
        if (now.Date < afterNotice)
            return (from, $"Avis donné le {notice:dd/MM/yyyy} : attendre le {afterNotice:dd/MM/yyyy}.");
        return (from, null);
    }

    public async Task<UnclaimedNoticeResultDto> NoticeAsync(int orderId, UnclaimedNoticeRequest request, CurrentUser user, CancellationToken ct = default)
    {
        Order order = await _db.Orders.Include(o => o.Client).Include(o => o.Items)
            .FirstOrDefaultAsync(o => o.Id == orderId, ct)
            ?? throw new KeyNotFoundException("Commande introuvable.");
        DateTime now = Now;
        List<OrderItem> waiting = order.Items
            .Where(i => i.Status != ItemStatus.Cancelled && i.RemainingQuantity > 0 && i.DueDate < now)
            .ToList();
        if (order.Status == OrderStatus.Cancelled || waiting.Count == 0)
            throw new InvalidOperationException("Cette commande n'a aucun article non réclamé.");

        UnclaimedPolicyDto policy = await PolicyAsync(ct);
        DateTime keepUntil = waiting.Min(i => i.DueDate!.Value.Date).AddDays(policy.DisposalDays);
        DateTime afterNotice = now.Date.AddDays(policy.NoticeDays);
        DateTime deadline = keepUntil > afterNotice ? keepUntil : afterNotice;

        string channel;
        string? note = request.Note?.Trim();
        if (request.Manual)
        {
            if (string.IsNullOrWhiteSpace(note))
                throw new ArgumentException("Précisez comment le client a été prévenu (appel, visite, lettre…).");
            if (note.Length > 300) throw new ArgumentException("La note de l'avis est limitée à 300 caractères.");
            channel = "manuel";
        }
        else
        {
            channel = ReminderService.ChannelLabel(await _reminders.SendUnclaimedNoticeAsync(order, waiting.Sum(i => i.RemainingQuantity), deadline, ct));
        }

        order.UnclaimedNoticeAt = now;
        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync(user, "unclaimed-notice", nameof(Order), order.Id.ToString(),
            $"Dernier avis {order.TicketNumber} ({channel}{(request.Manual ? " : " + note : string.Empty)}), sortie possible à partir du {deadline:dd/MM/yyyy}", ct: ct);
        return new UnclaimedNoticeResultDto(order.Id, order.TicketNumber, now, channel, deadline);
    }

    public async Task<UnclaimedDisposalDto> DisposeAsync(int orderItemId, DisposeItemRequest request, CurrentUser user, CancellationToken ct = default)
    {
        if (!Enum.IsDefined(request.Method)) throw new ArgumentException("Mode de sortie inconnu.");
        if (request.Method == DisposalMethod.Sold && request.Amount <= 0)
            throw new ArgumentException("Indiquez le montant de la vente.");
        if (request.Method != DisposalMethod.Sold && request.Amount != 0)
            throw new ArgumentException("Seule une vente a un montant.");
        InputLimits.RequireAmountInRange(request.Amount, "Le montant de la vente");
        string? recipient = request.Recipient?.Trim();
        string? note = request.Note?.Trim();
        if (recipient?.Length > 160 || note?.Length > 500) throw new ArgumentException("Bénéficiaire (160) ou note (500) trop long.");
        if (request.Method == DisposalMethod.Donated && string.IsNullOrWhiteSpace(recipient))
            throw new ArgumentException("Indiquez l'association ou la personne qui reçoit le don.");

        OrderItem item = await _db.OrderItems.Include(i => i.Order).ThenInclude(o => o.Items)
            .Include(i => i.Order).ThenInclude(o => o.Client)
            .Include(i => i.Category)
            .FirstOrDefaultAsync(i => i.Id == orderItemId, ct)
            ?? throw new KeyNotFoundException("Article introuvable.");
        if (item.Status == ItemStatus.Cancelled || item.Order.Status == OrderStatus.Cancelled)
            throw new InvalidOperationException("Article annulé : aucune sortie possible.");
        if (request.Quantity < 1 || request.Quantity > item.RemainingQuantity)
            throw new ArgumentException($"Quantité à sortir : entre 1 et {item.RemainingQuantity}.");
        if (item.DueDate is null || item.DueDate >= Now)
            throw new InvalidOperationException("Cet article n'est pas encore non réclamé.");

        (_, string? blocker) = Eligibility(item, item.Order, await PolicyAsync(ct), Now);
        if (blocker is not null) throw new InvalidOperationException("Sortie impossible : " + blocker);

        var disposal = new UnclaimedDisposal
        {
            OrderItemId = item.Id,
            OrderId = item.OrderId,
            Quantity = request.Quantity,
            Method = request.Method,
            Amount = request.Amount,
            Recipient = string.IsNullOrWhiteSpace(recipient) ? null : recipient,
            Note = string.IsNullOrWhiteSpace(note) ? null : note,
            StaffUserId = user.StaffId,
            StaffName = user.Name,
            CreatedAt = Now
        };
        _db.UnclaimedDisposals.Add(disposal);
        item.DisposedQuantity += request.Quantity;
        if (item.RemainingQuantity == 0) item.Status = ItemStatus.PickedUp;   // l'article a quitté le pressing
        OrderService.RecomputeStatus(item.Order);
        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync(user, "unclaimed-dispose", nameof(OrderItem), item.Id.ToString(),
            $"{request.Method.Label()} de {request.Quantity} × {item.Category.Name} ({item.Order.TicketNumber})" +
            (request.Method == DisposalMethod.Sold ? $" pour {request.Amount.ToString("N0", CultureInfo.GetCultureInfo("fr-FR"))} FCFA" : string.Empty) +
            (recipient is { Length: > 0 } ? $" · {recipient}" : string.Empty), ct: ct);
        return ToDto(disposal, item);
    }

    public async Task<IReadOnlyList<UnclaimedDisposalDto>> HistoryAsync(DateTime from, DateTime to, CancellationToken ct = default)
    {
        DateTime end = to.Date.AddDays(1);
        List<UnclaimedDisposal> disposals = await _db.UnclaimedDisposals.AsNoTracking()
            .Where(d => d.CreatedAt >= from.Date && d.CreatedAt < end)
            .OrderByDescending(d => d.CreatedAt)
            .Take(1000)
            .ToListAsync(ct);
        List<int> ids = disposals.Select(d => d.OrderItemId).Distinct().ToList();
        Dictionary<int, OrderItem> items = await _db.OrderItems.AsNoTracking()
            .Include(i => i.Category)
            .Include(i => i.Order).ThenInclude(o => o.Client)
            .Where(i => ids.Contains(i.Id))
            .ToDictionaryAsync(i => i.Id, ct);
        return disposals.Where(d => items.ContainsKey(d.OrderItemId)).Select(d => ToDto(d, items[d.OrderItemId])).ToList();
    }

    private static UnclaimedDisposalDto ToDto(UnclaimedDisposal d, OrderItem i) => new(
        d.Id, d.OrderId, i.Order.TicketNumber, d.OrderItemId, i.Category.Name, i.Order.Client.FullName, d.Quantity,
        d.Method, d.Method.Label(), d.Amount, d.Recipient, d.Note, d.StaffName, d.CreatedAt);

    private Task<int> IntAsync(string key, int fallback, CancellationToken ct) => _settings.GetIntAsync(key, fallback, ct);
}
