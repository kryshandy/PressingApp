using Microsoft.EntityFrameworkCore;
using Pressing.Core.Data;
using Pressing.Core.Dtos;
using Pressing.Core.Entities;
using Pressing.Core.Options;
using Pressing.Core.Reports;
using Pressing.Core.Security;

namespace Pressing.Core.Services;

/// <summary>
/// Collecte et livraison : zones et frais, livreurs, créneaux (capacité par créneau), missions planifiées,
/// demandes depuis l'espace client, feuille de tournée et preuve de remise. Une livraison terminée enregistre
/// le retrait des articles prêts et l'encaissement éventuel via <see cref="OrderService.PickupAsync"/>.
/// </summary>
public sealed class DeliveryService
{
    private static readonly DeliveryStatus[] Booked =
        [DeliveryStatus.Requested, DeliveryStatus.Scheduled, DeliveryStatus.OnTheWay, DeliveryStatus.Done];

    private readonly PressingDbContext _db;
    private readonly OrderService _orders;
    private readonly SettingsService _settings;
    private readonly NotificationService _notifications;
    private readonly AuditService _audit;

    public DeliveryService(PressingDbContext db, OrderService orders, SettingsService settings,
        NotificationService notifications, AuditService audit)
    {
        _db = db;
        _orders = orders;
        _settings = settings;
        _notifications = notifications;
        _audit = audit;
    }

    // ------------------------------------------------------------------ zones et livreurs

    public async Task<IReadOnlyList<DeliveryZoneDto>> ListZonesAsync(bool includeInactive = false, CancellationToken ct = default)
    {
        IQueryable<DeliveryZone> query = _db.DeliveryZones.AsNoTracking();
        if (!includeInactive) query = query.Where(z => z.IsActive);
        return (await query.OrderBy(z => z.SortOrder).ThenBy(z => z.Name).ToListAsync(ct)).Select(ToDto).ToList();
    }

    public async Task<DeliveryZoneDto> SaveZoneAsync(int? id, SaveDeliveryZoneRequest request, CurrentUser user, CancellationToken ct = default)
    {
        string name = Required(request.Name, 80, "Le nom de la zone");
        InputLimits.RequireAmountInRange(request.Fee, "Les frais de la zone");
        if (await _db.DeliveryZones.AnyAsync(z => z.Id != (id ?? 0) && z.Name.ToLower() == name.ToLower(), ct))
            throw new InvalidOperationException("Une zone porte déjà ce nom.");
        DeliveryZone zone = id is int existing
            ? await _db.DeliveryZones.FirstOrDefaultAsync(z => z.Id == existing, ct) ?? throw new KeyNotFoundException("Zone introuvable.")
            : _db.DeliveryZones.Add(new DeliveryZone { CreatedAt = DateTime.Now }).Entity;
        zone.Name = name;
        zone.Fee = request.Fee;
        zone.SortOrder = request.SortOrder;
        zone.IsActive = request.IsActive;
        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync(user, id is null ? "create" : "update", nameof(DeliveryZone), zone.Id.ToString(),
            $"Zone « {zone.Name} » : {zone.Fee:N0}", ct: ct);
        return ToDto(zone);
    }

    public async Task<IReadOnlyList<CourierDto>> ListCouriersAsync(bool includeInactive = false, CancellationToken ct = default)
    {
        IQueryable<Courier> query = _db.Couriers.AsNoTracking();
        if (!includeInactive) query = query.Where(c => c.IsActive);
        List<Courier> couriers = await query.OrderBy(c => c.Name).ToListAsync(ct);
        DateTime today = DateTime.Today;
        Dictionary<int, int> today_ = await _db.DeliveryMissions.AsNoTracking()
            .Where(m => m.CourierId != null && m.ScheduledDate == today && Booked.Contains(m.Status))
            .GroupBy(m => m.CourierId!.Value)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Count, ct);
        return couriers.Select(c => new CourierDto(c.Id, c.Name, c.Phone, c.IsActive, today_.GetValueOrDefault(c.Id))).ToList();
    }

    public async Task<CourierDto> SaveCourierAsync(int? id, SaveCourierRequest request, CurrentUser user, CancellationToken ct = default)
    {
        string name = Required(request.Name, 120, "Le nom du livreur");
        Courier courier = id is int existing
            ? await _db.Couriers.FirstOrDefaultAsync(c => c.Id == existing, ct) ?? throw new KeyNotFoundException("Livreur introuvable.")
            : _db.Couriers.Add(new Courier { CreatedAt = DateTime.Now }).Entity;
        courier.Name = name;
        courier.Phone = Optional(request.Phone, 30, "Le téléphone");
        courier.IsActive = request.IsActive;
        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync(user, id is null ? "create" : "update", nameof(Courier), courier.Id.ToString(), $"Livreur « {courier.Name} »", ct: ct);
        return new CourierDto(courier.Id, courier.Name, courier.Phone, courier.IsActive, 0);
    }

    // ------------------------------------------------------------------ créneaux

    /// <summary>Disponibilité des créneaux sur <paramref name="days"/> jours à partir de <paramref name="from"/>.</summary>
    public async Task<IReadOnlyList<DeliverySlotDto>> GetSlotsAsync(DateTime from, int days, CancellationToken ct = default)
    {
        DateTime start = from.Date < DateTime.Today ? DateTime.Today : from.Date;
        days = Math.Clamp(days, 1, 31);
        DateTime end = start.AddDays(days);
        int capacity = await _settings.GetIntAsync(SettingsKeys.DeliverySlotCapacity, 10, ct);
        var counts = await _db.DeliveryMissions.AsNoTracking()
            .Where(m => m.ScheduledDate >= start && m.ScheduledDate < end && Booked.Contains(m.Status))
            .GroupBy(m => new { m.ScheduledDate, m.Slot })
            .Select(g => new { g.Key.ScheduledDate, g.Key.Slot, Count = g.Count() })
            .ToListAsync(ct);
        var result = new List<DeliverySlotDto>();
        for (DateTime day = start; day < end; day = day.AddDays(1))
        {
            foreach (DeliverySlot slot in Enum.GetValues<DeliverySlot>())
            {
                int booked = counts.FirstOrDefault(c => c.ScheduledDate == day && c.Slot == slot)?.Count ?? 0;
                bool past = day == DateTime.Today && SlotEnded(slot);
                result.Add(new DeliverySlotDto(day, slot, slot.Label(), capacity, booked, !past && (capacity <= 0 || booked < capacity)));
            }
        }

        return result;
    }

    // ------------------------------------------------------------------ missions

    public async Task<IReadOnlyList<DeliveryMissionDto>> ListAsync(DateTime from, DateTime to, DeliveryStatus? status = null,
        int? courierId = null, int? clientId = null, CancellationToken ct = default)
    {
        DateTime start = from.Date, end = to.Date.AddDays(1);
        if (end <= start || (end - start).TotalDays > 120) throw new ArgumentException("La période est invalide (120 jours au plus).");
        IQueryable<DeliveryMission> query = _db.DeliveryMissions.AsNoTracking()
            .Where(m => m.ScheduledDate >= start && m.ScheduledDate < end);
        if (status.HasValue) query = query.Where(m => m.Status == status.Value);
        if (courierId.HasValue) query = query.Where(m => m.CourierId == courierId.Value);
        if (clientId.HasValue) query = query.Where(m => m.ClientId == clientId.Value);
        List<DeliveryMission> missions = await query.ToListAsync(ct);
        return await ToDtosAsync(missions
            .OrderBy(m => m.ScheduledDate).ThenBy(m => m.Slot).ThenBy(m => m.CourierId ?? int.MaxValue).ThenBy(m => m.Sequence).ThenBy(m => m.Id)
            .ToList(), ct);
    }

    /// <summary>Demandes « à confirmer » (site client), toutes dates confondues.</summary>
    public async Task<IReadOnlyList<DeliveryMissionDto>> PendingRequestsAsync(CancellationToken ct = default) =>
        await ToDtosAsync(await _db.DeliveryMissions.AsNoTracking()
            .Where(m => m.Status == DeliveryStatus.Requested)
            .OrderBy(m => m.ScheduledDate).ThenBy(m => m.Slot)
            .ToListAsync(ct), ct);

    public async Task<DeliveryMissionDto> GetAsync(int id, CancellationToken ct = default) =>
        (await ToDtosAsync([await FindAsync(id, ct, track: false)], ct))[0];

    public async Task<DeliveryMissionDto> CreateAsync(CreateDeliveryRequest request, CurrentUser user, CancellationToken ct = default)
    {
        if (!user.StaffId.HasValue) throw new InvalidOperationException("Seul le personnel peut planifier une mission.");
        DeliveryMission mission = await BuildAsync(request.Kind, request.ClientId, request.OrderId, request.Address, request.Landmark,
            request.ContactPhone, request.ScheduledDate, request.Slot, request.ZoneId, request.Notes, DeliverySource.Staff, ct);
        if (request.CourierId is int courierId) mission.CourierId = (await ActiveCourierAsync(courierId, ct)).Id;
        if (request.Fee is decimal fee)
        {
            InputLimits.RequireAmountInRange(fee, "Les frais");
            mission.Fee = fee;
        }

        mission.Status = DeliveryStatus.Scheduled;
        mission.CreatedByStaffId = user.StaffId;
        _db.DeliveryMissions.Add(mission);
        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync(user, "create", nameof(DeliveryMission), mission.Id.ToString(), Describe(mission), ct: ct);
        return await GetAsync(mission.Id, ct);
    }

    /// <summary>Demande depuis l'espace client : elle reste « à confirmer » jusqu'à la planification par le pressing.</summary>
    public async Task<DeliveryMissionDto> RequestFromPortalAsync(int clientId, PortalDeliveryRequest request, CancellationToken ct = default)
    {
        int open = await _db.DeliveryMissions.CountAsync(m => m.ClientId == clientId &&
            (m.Status == DeliveryStatus.Requested || m.Status == DeliveryStatus.Scheduled), ct);
        if (open >= 3) throw new InvalidOperationException("Vous avez déjà 3 demandes en cours : attendez qu'elles soient traitées.");
        DeliveryMission mission = await BuildAsync(request.Kind, clientId, request.OrderId, request.Address, request.Landmark,
            request.ContactPhone, request.ScheduledDate, request.Slot, request.ZoneId, request.Notes, DeliverySource.Web, ct);
        mission.Status = DeliveryStatus.Requested;
        _db.DeliveryMissions.Add(mission);
        await _db.SaveChangesAsync(ct);
        Client client = await _db.Clients.AsNoTracking().FirstAsync(c => c.Id == clientId, ct);
        await _notifications.NotifyAsync(
            mission.Kind == DeliveryKind.Collection ? "Nouvelle demande de collecte" : "Nouvelle demande de livraison",
            $"{client.FullName} — {mission.ScheduledDate:dd/MM} {mission.Slot.Label()}",
            NotificationKind.Info, null, ct);
        return await GetAsync(mission.Id, ct);
    }

    public async Task<IReadOnlyList<DeliveryMissionDto>> ListForClientAsync(int clientId, CancellationToken ct = default) =>
        await ToDtosAsync(await _db.DeliveryMissions.AsNoTracking()
            .Where(m => m.ClientId == clientId)
            .OrderByDescending(m => m.ScheduledDate).ThenByDescending(m => m.Id)
            .Take(30)
            .ToListAsync(ct), ct);

    public async Task<DeliveryMissionDto> CancelByClientAsync(int clientId, int id, CancellationToken ct = default)
    {
        DeliveryMission mission = await FindAsync(id, ct);
        if (mission.ClientId != clientId) throw new KeyNotFoundException("Demande introuvable.");
        if (mission.Status is not (DeliveryStatus.Requested or DeliveryStatus.Scheduled))
            throw new InvalidOperationException("Cette demande ne peut plus être annulée : contactez le pressing.");
        mission.Status = DeliveryStatus.Cancelled;
        mission.FailureReason = "Annulée par le client";
        mission.UpdatedAt = DateTime.Now;
        await _db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<DeliveryMissionDto> UpdateAsync(int id, UpdateDeliveryRequest request, CurrentUser user, CancellationToken ct = default)
    {
        DeliveryMission mission = await FindAsync(id, ct);
        if (mission.Status is DeliveryStatus.Done or DeliveryStatus.Cancelled)
            throw new InvalidOperationException("Cette mission est clôturée.");
        bool moved = mission.ScheduledDate != request.ScheduledDate.Date || mission.Slot != request.Slot;
        if (moved) await RequireSlotAsync(request.ScheduledDate.Date, request.Slot, mission.Id, ct);
        InputLimits.RequireAmountInRange(request.Fee, "Les frais");
        mission.ScheduledDate = request.ScheduledDate.Date;
        mission.Slot = request.Slot;
        mission.ZoneId = request.ZoneId is int zoneId ? (await ActiveZoneAsync(zoneId, ct)).Id : null;
        mission.CourierId = request.CourierId is int courierId ? (await ActiveCourierAsync(courierId, ct)).Id : null;
        mission.Fee = request.Fee;
        mission.Address = Required(request.Address, 300, "L'adresse");
        mission.Landmark = Optional(request.Landmark, 200, "Le point de repère");
        mission.ContactPhone = Required(request.ContactPhone, 30, "Le téléphone de contact");
        mission.Notes = Optional(request.Notes, 500, "La note");
        mission.Sequence = Math.Clamp(request.Sequence, 0, 999);
        if (mission.Status is DeliveryStatus.Requested or DeliveryStatus.Failed) mission.Status = DeliveryStatus.Scheduled;
        mission.UpdatedAt = DateTime.Now;
        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync(user, "update", nameof(DeliveryMission), mission.Id.ToString(), Describe(mission), ct: ct);
        return await GetAsync(id, ct);
    }

    public async Task<DeliveryMissionDto> StartAsync(int id, CurrentUser user, CancellationToken ct = default)
    {
        DeliveryMission mission = await FindAsync(id, ct);
        if (mission.Status != DeliveryStatus.Scheduled) throw new InvalidOperationException("Seule une mission planifiée peut partir en tournée.");
        if (mission.CourierId is null) throw new InvalidOperationException("Attribuez d'abord un livreur à cette mission.");
        mission.Status = DeliveryStatus.OnTheWay;
        mission.UpdatedAt = DateTime.Now;
        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync(user, "start", nameof(DeliveryMission), mission.Id.ToString(), Describe(mission), ct: ct);
        return await GetAsync(id, ct);
    }

    /// <summary>
    /// Clôture avec preuve de remise. Livraison : les articles prêts de la commande sont retirés et la somme
    /// encaissée par le livreur est enregistrée (mêmes règles qu'au comptoir, solde compris).
    /// </summary>
    public async Task<DeliveryMissionDto> CompleteAsync(int id, CompleteDeliveryRequest request, CurrentUser user, CancellationToken ct = default)
    {
        DeliveryMission mission = await FindAsync(id, ct);
        if (mission.Status is not (DeliveryStatus.Scheduled or DeliveryStatus.OnTheWay))
            throw new InvalidOperationException("Seule une mission planifiée ou en route peut être terminée.");
        string recipient = Required(request.Recipient, 120, "Le nom de la personne qui a reçu");
        InputLimits.RequireAmountInRange(request.CollectedAmount, "La somme encaissée");

        if (mission.Kind == DeliveryKind.Delivery && mission.OrderId is int orderId)
        {
            OrderDto order = await _orders.GetAsync(orderId, ct) ?? throw new KeyNotFoundException("Commande introuvable.");
            List<PickupItemRequest> items = order.Items
                .Where(i => i.Status == ItemStatus.Ready && i.RemainingQuantity > 0)
                .Select(i => new PickupItemRequest(i.Id, i.RemainingQuantity))
                .ToList();
            if (items.Count == 0) throw new InvalidOperationException($"Aucun article prêt à livrer sur {order.TicketNumber}.");
            await _orders.PickupAsync(orderId, new PickupRequest(items, request.CollectedAmount, request.Method, null,
                $"Livraison n° {mission.Id} — remis à {recipient}"), user, ct);
        }
        else if (request.CollectedAmount > 0)
        {
            throw new InvalidOperationException("Une collecte n'encaisse rien : l'acompte se saisit au dépôt.");
        }

        mission.Status = DeliveryStatus.Done;
        mission.ProofRecipient = recipient;
        mission.ProofNote = Optional(request.Note, 300, "La note de remise");
        mission.CollectedAmount = request.CollectedAmount;
        mission.CompletedAt = DateTime.Now;
        mission.UpdatedAt = DateTime.Now;
        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync(user, "complete", nameof(DeliveryMission), mission.Id.ToString(),
            $"{Describe(mission)} · remis à {recipient}" + (request.CollectedAmount > 0 ? $" · encaissé {request.CollectedAmount:N0}" : string.Empty), ct: ct);
        return await GetAsync(id, ct);
    }

    public async Task<DeliveryMissionDto> FailAsync(int id, string reason, CurrentUser user, CancellationToken ct = default)
    {
        DeliveryMission mission = await FindAsync(id, ct);
        if (mission.Status is not (DeliveryStatus.Scheduled or DeliveryStatus.OnTheWay))
            throw new InvalidOperationException("Seule une mission planifiée ou en route peut échouer.");
        mission.Status = DeliveryStatus.Failed;
        mission.FailureReason = Required(reason, 300, "Le motif de l'échec");
        mission.UpdatedAt = DateTime.Now;
        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync(user, "fail", nameof(DeliveryMission), mission.Id.ToString(), $"{Describe(mission)} · échec : {mission.FailureReason}", ct: ct);
        return await GetAsync(id, ct);
    }

    public async Task<DeliveryMissionDto> CancelAsync(int id, string reason, CurrentUser user, CancellationToken ct = default)
    {
        DeliveryMission mission = await FindAsync(id, ct);
        if (mission.Status is DeliveryStatus.Done or DeliveryStatus.Cancelled) throw new InvalidOperationException("Cette mission est déjà clôturée.");
        mission.Status = DeliveryStatus.Cancelled;
        mission.FailureReason = Required(reason, 300, "Le motif de l'annulation");
        mission.UpdatedAt = DateTime.Now;
        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync(user, "cancel", nameof(DeliveryMission), mission.Id.ToString(), $"{Describe(mission)} · annulée : {mission.FailureReason}", ct: ct);
        return await GetAsync(id, ct);
    }

    /// <summary>Feuille de tournée d'un jour (un livreur ou tous) : ordre de passage, adresses, sommes à encaisser, signatures.</summary>
    public async Task<(byte[] Bytes, string FileName)> GetRunSheetAsync(DateTime date, int? courierId, CancellationToken ct = default)
    {
        IReadOnlyList<DeliveryMissionDto> missions = (await ListAsync(date, date, null, courierId, null, ct))
            .Where(m => m.Status is DeliveryStatus.Scheduled or DeliveryStatus.OnTheWay or DeliveryStatus.Requested)
            .ToList();
        ShopInfo shop = await _settings.GetShopInfoAsync(ct);
        string suffix = courierId is null ? "tous" : missions.FirstOrDefault()?.CourierName ?? $"livreur-{courierId}";
        return (DeliveryRunSheetPdf.Generate(date.Date, missions, shop), $"tournee-{date:yyyyMMdd}-{suffix}.pdf");
    }

    // ------------------------------------------------------------------ interne

    private async Task<DeliveryMission> BuildAsync(DeliveryKind kind, int clientId, int? orderId, string address, string? landmark,
        string? contactPhone, DateTime date, DeliverySlot slot, int? zoneId, string? notes, DeliverySource source, CancellationToken ct)
    {
        if (!Enum.IsDefined(kind) || !Enum.IsDefined(slot)) throw new ArgumentException("Type de mission ou créneau inconnu.");
        Client client = await _db.Clients.AsNoTracking().FirstOrDefaultAsync(c => c.Id == clientId, ct)
            ?? throw new KeyNotFoundException("Client introuvable.");
        if (!client.IsActive) throw new InvalidOperationException("Ce client est désactivé.");

        if (kind == DeliveryKind.Delivery)
        {
            if (orderId is null) throw new ArgumentException("Choisissez la commande à livrer.");
            Order order = await _db.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == orderId.Value, ct)
                ?? throw new KeyNotFoundException("Commande introuvable.");
            if (order.ClientId != clientId) throw new InvalidOperationException("Cette commande n'appartient pas à ce client.");
            if (order.Status is OrderStatus.Cancelled or OrderStatus.Completed)
                throw new InvalidOperationException($"La commande {order.TicketNumber} est déjà retirée ou annulée.");
            if (await _db.DeliveryMissions.AnyAsync(m => m.OrderId == order.Id && m.Kind == DeliveryKind.Delivery &&
                    (m.Status == DeliveryStatus.Requested || m.Status == DeliveryStatus.Scheduled || m.Status == DeliveryStatus.OnTheWay), ct))
                throw new InvalidOperationException($"Une livraison est déjà prévue pour {order.TicketNumber}.");
        }
        else if (orderId is not null)
        {
            throw new ArgumentException("Une collecte ne se rattache pas à une commande existante.");
        }

        DateTime day = date.Date;
        int bookingDays = await _settings.GetIntAsync(SettingsKeys.DeliveryBookingDays, 30, ct);
        if (day < DateTime.Today) throw new ArgumentException("La date ne peut pas être dans le passé.");
        if (day > DateTime.Today.AddDays(Math.Max(1, bookingDays)))
            throw new ArgumentException($"Les créneaux se réservent au plus {bookingDays} jours à l'avance.");
        if (day == DateTime.Today && SlotEnded(slot)) throw new ArgumentException("Ce créneau est déjà passé aujourd'hui.");
        await RequireSlotAsync(day, slot, null, ct);

        DeliveryZone? zone = zoneId is int z ? await ActiveZoneAsync(z, ct) : null;
        return new DeliveryMission
        {
            Kind = kind,
            Source = source,
            ClientId = client.Id,
            OrderId = orderId,
            ZoneId = zone?.Id,
            Address = Required(address, 300, "L'adresse"),
            Landmark = Optional(landmark, 200, "Le point de repère"),
            ContactPhone = Optional(contactPhone, 30, "Le téléphone de contact") ?? client.Phone,
            ScheduledDate = day,
            Slot = slot,
            Fee = zone?.Fee ?? 0,
            Notes = Optional(notes, 500, "La note"),
            CreatedAt = DateTime.Now,
            UpdatedAt = DateTime.Now
        };
    }

    private async Task RequireSlotAsync(DateTime day, DeliverySlot slot, int? exceptId, CancellationToken ct)
    {
        int capacity = await _settings.GetIntAsync(SettingsKeys.DeliverySlotCapacity, 10, ct);
        if (capacity <= 0) return;
        int booked = await _db.DeliveryMissions.CountAsync(m => m.ScheduledDate == day && m.Slot == slot &&
            Booked.Contains(m.Status) && m.Id != (exceptId ?? 0), ct);
        if (booked >= capacity)
            throw new InvalidOperationException($"Le créneau du {day:dd/MM/yyyy} ({slot.Label()}) est complet : choisissez-en un autre.");
    }

    /// <summary>Un créneau du jour est passé une fois son heure de fin atteinte.</summary>
    private static bool SlotEnded(DeliverySlot slot) => DateTime.Now.Hour >= slot switch
    {
        DeliverySlot.Morning => 12,
        DeliverySlot.Afternoon => 16,
        _ => 20
    };

    private async Task<DeliveryZone> ActiveZoneAsync(int id, CancellationToken ct)
    {
        DeliveryZone zone = await _db.DeliveryZones.AsNoTracking().FirstOrDefaultAsync(z => z.Id == id, ct)
            ?? throw new KeyNotFoundException("Zone introuvable.");
        if (!zone.IsActive) throw new InvalidOperationException($"La zone « {zone.Name} » n'est plus desservie.");
        return zone;
    }

    private async Task<Courier> ActiveCourierAsync(int id, CancellationToken ct)
    {
        Courier courier = await _db.Couriers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct)
            ?? throw new KeyNotFoundException("Livreur introuvable.");
        if (!courier.IsActive) throw new InvalidOperationException($"Le livreur « {courier.Name} » est désactivé.");
        return courier;
    }

    private async Task<DeliveryMission> FindAsync(int id, CancellationToken ct, bool track = true)
    {
        IQueryable<DeliveryMission> query = track ? _db.DeliveryMissions : _db.DeliveryMissions.AsNoTracking();
        return await query.FirstOrDefaultAsync(m => m.Id == id, ct) ?? throw new KeyNotFoundException("Mission introuvable.");
    }

    private static string Required(string? value, int max, string label) =>
        Optional(value, max, label) ?? throw new ArgumentException($"{label} est obligatoire.");

    private static string? Optional(string? value, int max, string label)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        string v = value.Trim();
        if (v.Length > max) throw new ArgumentException($"{label} ne peut pas dépasser {max} caractères.");
        return v;
    }

    private static string Describe(DeliveryMission m) =>
        $"{m.Kind.Label()} n° {m.Id} · {m.ScheduledDate:dd/MM/yyyy} {m.Slot.Label()} · {m.Status.Label()}";

    private async Task<List<DeliveryMissionDto>> ToDtosAsync(List<DeliveryMission> missions, CancellationToken ct)
    {
        int[] clientIds = missions.Select(m => m.ClientId).Distinct().ToArray();
        int[] orderIds = missions.Where(m => m.OrderId != null).Select(m => m.OrderId!.Value).Distinct().ToArray();
        int[] zoneIds = missions.Where(m => m.ZoneId != null).Select(m => m.ZoneId!.Value).Distinct().ToArray();
        int[] courierIds = missions.Where(m => m.CourierId != null).Select(m => m.CourierId!.Value).Distinct().ToArray();
        var clients = (await _db.Clients.AsNoTracking().Where(c => clientIds.Contains(c.Id))
            .Select(c => new { c.Id, c.FirstName, c.LastName, c.Phone }).ToListAsync(ct)).ToDictionary(c => c.Id);
        var orders = (await _db.Orders.AsNoTracking().Where(o => orderIds.Contains(o.Id))
            .Select(o => new { o.Id, o.TicketNumber, o.Total, o.PaidAmount, o.Status }).ToListAsync(ct)).ToDictionary(o => o.Id);
        Dictionary<int, string> zones = await _db.DeliveryZones.AsNoTracking().Where(z => zoneIds.Contains(z.Id)).ToDictionaryAsync(z => z.Id, z => z.Name, ct);
        Dictionary<int, string> couriers = await _db.Couriers.AsNoTracking().Where(c => courierIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, ct);

        return missions.Select(m =>
        {
            var client = clients.GetValueOrDefault(m.ClientId);
            var order = m.OrderId is int oid ? orders.GetValueOrDefault(oid) : null;
            decimal toCollect = order is null || order.Status == OrderStatus.Cancelled ? 0 : Math.Max(0, order.Total - order.PaidAmount);
            return new DeliveryMissionDto(
                m.Id, m.Kind, m.Kind.Label(), m.Status, m.Status.Label(), m.Source, m.ClientId,
                client is null ? "—" : $"{client.FirstName} {client.LastName}".Trim(), client?.Phone ?? string.Empty,
                m.OrderId, order?.TicketNumber, m.ZoneId, m.ZoneId is int z ? zones.GetValueOrDefault(z) : null,
                m.CourierId, m.CourierId is int c ? couriers.GetValueOrDefault(c) : null, m.Address, m.Landmark, m.ContactPhone,
                m.ScheduledDate, m.Slot, m.Slot.Label(), m.Sequence, m.Fee, m.Status == DeliveryStatus.Done ? 0 : toCollect,
                m.Notes, m.ProofRecipient, m.ProofNote, m.CollectedAmount, m.FailureReason, m.CompletedAt, m.CreatedAt);
        }).ToList();
    }

    private static DeliveryZoneDto ToDto(DeliveryZone z) => new(z.Id, z.Name, z.Fee, z.SortOrder, z.IsActive);
}
