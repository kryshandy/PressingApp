using Microsoft.EntityFrameworkCore;
using Pressing.Core.Data;
using Pressing.Core.Dtos;
using Pressing.Core.Entities;
using Pressing.Core.Options;
using Pressing.Core.Reports;
using Pressing.Core.Security;

namespace Pressing.Core.Services;

/// <summary>
/// Comptes entreprises : fiche du compte, rattachement des clients, encours et plafond, facture groupée
/// des dépôts sur compte d'une période, encaissement réparti sur les commandes, annulation et PDF.
/// Les encaissements passent par <see cref="PaymentService"/> : caisse, rapports et clôtures restent justes.
/// </summary>
public sealed class CorporateAccountService
{
    public const decimal MaxDiscountPercent = 50m;
    public const int MaxPaymentTermsDays = 120;

    private readonly PressingDbContext _db;
    private readonly PaymentService _payments;
    private readonly SettingsService _settings;
    private readonly AuditService _audit;

    public CorporateAccountService(PressingDbContext db, PaymentService payments, SettingsService settings, AuditService audit)
    {
        _db = db;
        _payments = payments;
        _settings = settings;
        _audit = audit;
    }

    // ------------------------------------------------------------------ comptes

    public async Task<IReadOnlyList<CorporateAccountDto>> ListAsync(bool includeInactive = false, CancellationToken ct = default)
    {
        IQueryable<CorporateAccount> query = _db.CorporateAccounts.AsNoTracking();
        if (!includeInactive) query = query.Where(a => a.IsActive);
        List<CorporateAccount> accounts = await query.OrderBy(a => a.Name).ToListAsync(ct);
        Dictionary<int, Stats> stats = await StatsAsync(accounts.Select(a => a.Id).ToArray(), ct);
        return accounts.Select(a => ToDto(a, stats.GetValueOrDefault(a.Id) ?? Stats.Empty)).ToList();
    }

    public async Task<CorporateAccountDto> GetAsync(int id, CancellationToken ct = default)
    {
        CorporateAccount account = await FindAsync(id, ct, track: false);
        Dictionary<int, Stats> stats = await StatsAsync([id], ct);
        return ToDto(account, stats.GetValueOrDefault(id) ?? Stats.Empty);
    }

    public async Task<CorporateAccountDto> CreateAsync(SaveCorporateAccountRequest request, CurrentUser user, CancellationToken ct = default)
    {
        var account = new CorporateAccount { CreatedAt = DateTime.Now };
        await ApplyAsync(account, request, ct);
        _db.CorporateAccounts.Add(account);
        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync(user, "create", nameof(CorporateAccount), account.Id.ToString(),
            $"Compte entreprise « {account.Name} » (remise {account.DiscountPercent:0.##} %, {account.PaymentTermsDays} j)", ct: ct);
        return await GetAsync(account.Id, ct);
    }

    public async Task<CorporateAccountDto> UpdateAsync(int id, SaveCorporateAccountRequest request, CurrentUser user, CancellationToken ct = default)
    {
        CorporateAccount account = await FindAsync(id, ct);
        await ApplyAsync(account, request, ct);
        account.UpdatedAt = DateTime.Now;
        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync(user, "update", nameof(CorporateAccount), account.Id.ToString(),
            $"Compte entreprise « {account.Name} »{(account.IsActive ? string.Empty : " (suspendu)")}", ct: ct);
        return await GetAsync(id, ct);
    }

    /// <summary>Rattache (ou détache, si <c>null</c>) un client à un compte entreprise.</summary>
    public async Task<ClientDto> SetClientAccountAsync(int clientId, int? accountId, CurrentUser user, CancellationToken ct = default)
    {
        Client client = await _db.Clients.FirstOrDefaultAsync(c => c.Id == clientId, ct)
            ?? throw new KeyNotFoundException("Client introuvable.");
        string detail;
        if (accountId is int id)
        {
            CorporateAccount account = await FindAsync(id, ct, track: false);
            if (!account.IsActive)
            {
                throw new InvalidOperationException($"Le compte « {account.Name} » est suspendu : réactivez-le avant d'y rattacher un client.");
            }

            detail = $"{client.FullName} rattaché au compte « {account.Name} »";
        }
        else
        {
            detail = $"{client.FullName} détaché de son compte entreprise";
        }

        client.CorporateAccountId = accountId;
        client.UpdatedAt = DateTime.Now;
        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync(user, "corporate-link", nameof(Client), client.Id.ToString(), detail, ct: ct);
        return client.ToDto();
    }

    /// <summary>Encours d'un compte : soldes des dépôts sur compte non annulés.</summary>
    public static async Task<decimal> OutstandingAsync(PressingDbContext db, int accountId, CancellationToken ct)
    {
        var rows = await db.Orders.AsNoTracking()
            .Where(o => o.CorporateAccountId == accountId && o.Status != OrderStatus.Cancelled)
            .Select(o => new { o.Total, o.PaidAmount })
            .ToListAsync(ct);
        return rows.Sum(o => Math.Max(0, o.Total - o.PaidAmount));
    }

    // ------------------------------------------------------------------ relevé et factures

    public async Task<CorporateStatementDto> GetStatementAsync(int accountId, CancellationToken ct = default)
    {
        CorporateAccountDto account = await GetAsync(accountId, ct);
        List<CorporateInvoice> invoices = await _db.CorporateInvoices.AsNoTracking()
            .Where(i => i.CorporateAccountId == accountId)
            .OrderByDescending(i => i.IssuedAt)
            .Take(60)
            .ToListAsync(ct);
        int[] invoiceIds = invoices.Select(i => i.Id).ToArray();
        List<Order> invoiced = await OrdersQuery()
            .Where(o => o.CorporateInvoiceId != null && invoiceIds.Contains(o.CorporateInvoiceId.Value))
            .ToListAsync(ct);
        List<Order> unbilled = await OrdersQuery()
            .Where(o => o.CorporateAccountId == accountId && o.CorporateInvoiceId == null && o.Status != OrderStatus.Cancelled)
            .OrderBy(o => o.CreatedAt)
            .ToListAsync(ct);
        List<CorporateClientDto> clients = (await _db.Clients.AsNoTracking()
                .Where(c => c.CorporateAccountId == accountId)
                .OrderBy(c => c.LastName).ThenBy(c => c.FirstName)
                .Select(c => new { c.Id, c.FirstName, c.LastName, c.Phone })
                .ToListAsync(ct))
            .Select(c => new CorporateClientDto(c.Id, $"{c.FirstName} {c.LastName}".Trim(), c.Phone))
            .ToList();

        return new CorporateStatementDto(
            account,
            invoices.Select(i => ToDto(i, account.Name, invoiced.Where(o => o.CorporateInvoiceId == i.Id))).ToList(),
            unbilled.Where(o => o.Balance > 0.005m).Select(ToLine).ToList(),
            clients);
    }

    public async Task<CorporateInvoiceDto> GetInvoiceAsync(int invoiceId, CancellationToken ct = default)
    {
        CorporateInvoice invoice = await FindInvoiceAsync(invoiceId, ct, track: false);
        CorporateAccount account = await FindAsync(invoice.CorporateAccountId, ct, track: false);
        List<Order> orders = await OrdersQuery().Where(o => o.CorporateInvoiceId == invoiceId).ToListAsync(ct);
        return ToDto(invoice, account.Name, orders);
    }

    /// <summary>
    /// Facture groupée : tous les dépôts sur compte de la période, non annulés, non encore facturés et non soldés.
    /// Numérotation continue par année (FAC-2026-0001) ; échéance = émission + délai du compte.
    /// </summary>
    public async Task<CorporateInvoiceDto> CreateInvoiceAsync(int accountId, CreateCorporateInvoiceRequest request, CurrentUser user, CancellationToken ct = default)
    {
        if (!user.StaffId.HasValue) throw new InvalidOperationException("Seul le personnel peut émettre une facture.");
        DateTime start = request.PeriodStart.Date, end = request.PeriodEnd.Date;
        if (end < start) throw new ArgumentException("La fin de période précède son début.");
        if (end > DateTime.Today) throw new ArgumentException("La période ne peut pas se terminer dans le futur.");
        if ((end - start).TotalDays > 400) throw new ArgumentException("La période ne peut pas dépasser 400 jours.");
        string? notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim();
        if (notes is { Length: > 500 }) throw new ArgumentException("La note ne peut pas dépasser 500 caractères.");

        CorporateAccount account = await FindAsync(accountId, ct, track: false);
        DateTime endExclusive = end.AddDays(1);
        List<Order> orders = (await _db.Orders
                .Where(o => o.CorporateAccountId == accountId && o.CorporateInvoiceId == null &&
                            o.Status != OrderStatus.Cancelled && o.CreatedAt >= start && o.CreatedAt < endExclusive)
                .OrderBy(o => o.CreatedAt)
                .ToListAsync(ct))
            .Where(o => o.Balance > 0.005m)
            .ToList();
        if (orders.Count == 0)
        {
            throw new InvalidOperationException(
                $"Aucun dépôt sur compte à facturer pour « {account.Name} » du {start:dd/MM/yyyy} au {end:dd/MM/yyyy}.");
        }

        await using var transaction = await _db.Database.BeginTransactionAsync(ct);
        DateTime now = DateTime.Now;
        var invoice = new CorporateInvoice
        {
            Number = await NextNumberAsync(now.Year, ct),
            CorporateAccountId = accountId,
            PeriodStart = start,
            PeriodEnd = end,
            IssuedAt = now,
            DueDate = now.Date.AddDays(account.PaymentTermsDays),
            Total = orders.Sum(o => o.Balance),
            Status = CorporateInvoiceStatus.Issued,
            Notes = notes,
            CreatedByStaffId = user.StaffId,
            CreatedByName = string.IsNullOrWhiteSpace(user.Name) ? "Inconnu" : user.Name
        };
        _db.CorporateInvoices.Add(invoice);
        await _db.SaveChangesAsync(ct);
        foreach (Order order in orders)
        {
            order.CorporateInvoiceId = invoice.Id;
            order.UpdatedAt = now;
        }

        await _db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        await _audit.LogAsync(user, "create", nameof(CorporateInvoice), invoice.Id.ToString(),
            $"Facture {invoice.Number} · {account.Name} · {orders.Count} dépôt(s) · {invoice.Total:N0}", ct: ct);
        return await GetInvoiceAsync(invoice.Id, ct);
    }

    /// <summary>
    /// Règlement (total ou partiel) d'une facture : le montant est réparti sur les commandes, de la plus ancienne
    /// à la plus récente, sous forme d'encaissements ordinaires (visibles en caisse et dans la clôture du jour).
    /// </summary>
    public async Task<CorporateInvoiceDto> PayInvoiceAsync(int invoiceId, PayCorporateInvoiceRequest request, CurrentUser user, CancellationToken ct = default)
    {
        InputLimits.RequirePositiveAmount(request.Amount, "Le montant du règlement");
        if (request.Method == PaymentMethod.Wallet)
        {
            throw new InvalidOperationException("Une facture d'entreprise ne se règle pas avec le porte-monnaie d'un client.");
        }

        CorporateInvoice invoice = await FindInvoiceAsync(invoiceId, ct);
        if (invoice.Status == CorporateInvoiceStatus.Cancelled) throw new InvalidOperationException("Cette facture est annulée.");

        List<Order> orders = await _db.Orders.Include(o => o.Client)
            .Where(o => o.CorporateInvoiceId == invoiceId && o.Status != OrderStatus.Cancelled)
            .OrderBy(o => o.CreatedAt)
            .ToListAsync(ct);
        decimal balance = orders.Sum(o => Math.Max(0, o.Balance));
        if (balance <= 0.005m) throw new InvalidOperationException("Cette facture est déjà entièrement réglée.");
        if (request.Amount > balance + 0.005m)
        {
            throw new InvalidOperationException($"Le montant dépasse le reste à payer de la facture ({balance:N0}).");
        }

        await using var transaction = await _db.Database.BeginTransactionAsync(ct);
        decimal remaining = request.Amount;
        DateTime now = DateTime.Now;
        string reference = string.IsNullOrWhiteSpace(request.Reference) ? invoice.Number : request.Reference.Trim();
        foreach (Order order in orders)
        {
            if (remaining <= 0.005m) break;
            decimal part = Math.Min(remaining, Math.Max(0, order.Balance));
            if (part <= 0.005m) continue;
            await _payments.AddPaymentCoreAsync(order, part, request.Method, reference, $"Règlement facture {invoice.Number}", now, user, ct);
            remaining -= part;
        }

        invoice.PaidAmount += request.Amount;
        if (orders.Sum(o => Math.Max(0, o.Balance)) <= 0.005m)
        {
            invoice.Status = CorporateInvoiceStatus.Paid;
            invoice.PaidAt = now;
        }

        await _db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        await _audit.LogAsync(user, "payment", nameof(CorporateInvoice), invoice.Id.ToString(),
            $"Règlement facture {invoice.Number} : {request.Amount:N0} ({request.Method.Label()})", ct: ct);
        return await GetInvoiceAsync(invoiceId, ct);
    }

    /// <summary>Annule une facture sans règlement : ses dépôts redeviennent « à facturer ».</summary>
    public async Task<CorporateInvoiceDto> CancelInvoiceAsync(int invoiceId, CurrentUser user, CancellationToken ct = default)
    {
        CorporateInvoice invoice = await FindInvoiceAsync(invoiceId, ct);
        if (invoice.Status == CorporateInvoiceStatus.Cancelled) throw new InvalidOperationException("Cette facture est déjà annulée.");
        if (invoice.PaidAmount > 0)
        {
            throw new InvalidOperationException("Cette facture a déjà reçu un règlement : elle ne peut plus être annulée.");
        }

        List<Order> orders = await _db.Orders.Where(o => o.CorporateInvoiceId == invoiceId).ToListAsync(ct);
        foreach (Order order in orders)
        {
            order.CorporateInvoiceId = null;
            order.UpdatedAt = DateTime.Now;
        }

        invoice.Status = CorporateInvoiceStatus.Cancelled;
        invoice.CancelledAt = DateTime.Now;
        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync(user, "cancel", nameof(CorporateInvoice), invoice.Id.ToString(),
            $"Facture {invoice.Number} annulée ({orders.Count} dépôt(s) libéré(s))", ct: ct);
        return await GetInvoiceAsync(invoiceId, ct);
    }

    public async Task<(byte[] Bytes, string FileName)> GetInvoicePdfAsync(int invoiceId, CancellationToken ct = default)
    {
        CorporateInvoice invoice = await FindInvoiceAsync(invoiceId, ct, track: false);
        CorporateAccount account = await FindAsync(invoice.CorporateAccountId, ct, track: false);
        List<Order> orders = await OrdersQuery()
            .Include(o => o.Items).ThenInclude(i => i.Category)
            .Where(o => o.CorporateInvoiceId == invoiceId)
            .OrderBy(o => o.CreatedAt)
            .ToListAsync(ct);
        ShopInfo shop = await _settings.GetShopInfoAsync(ct);
        return (CorporateInvoicePdf.Generate(invoice, account, orders, shop), $"facture-{invoice.Number}.pdf");
    }

    // ------------------------------------------------------------------ interne

    private IQueryable<Order> OrdersQuery() => _db.Orders.AsNoTracking().Include(o => o.Client).Include(o => o.Items);

    private async Task<CorporateAccount> FindAsync(int id, CancellationToken ct, bool track = true)
    {
        IQueryable<CorporateAccount> query = track ? _db.CorporateAccounts : _db.CorporateAccounts.AsNoTracking();
        return await query.FirstOrDefaultAsync(a => a.Id == id, ct)
               ?? throw new KeyNotFoundException("Compte entreprise introuvable.");
    }

    private async Task<CorporateInvoice> FindInvoiceAsync(int id, CancellationToken ct, bool track = true)
    {
        IQueryable<CorporateInvoice> query = track ? _db.CorporateInvoices : _db.CorporateInvoices.AsNoTracking();
        return await query.FirstOrDefaultAsync(i => i.Id == id, ct)
               ?? throw new KeyNotFoundException("Facture introuvable.");
    }

    private async Task<string> NextNumberAsync(int year, CancellationToken ct)
    {
        string prefix = $"FAC-{year}-";
        List<string> numbers = await _db.CorporateInvoices.AsNoTracking()
            .Where(i => i.Number.StartsWith(prefix))
            .Select(i => i.Number)
            .ToListAsync(ct);
        int last = numbers.Select(n => int.TryParse(n[prefix.Length..], out int v) ? v : 0).DefaultIfEmpty(0).Max();
        return $"{prefix}{last + 1:0000}";
    }

    private async Task ApplyAsync(CorporateAccount account, SaveCorporateAccountRequest request, CancellationToken ct)
    {
        string name = (request.Name ?? string.Empty).Trim();
        if (name.Length is 0 or > 120) throw new ArgumentException("Le nom du compte est obligatoire (120 caractères au plus).");
        if (await _db.CorporateAccounts.AnyAsync(a => a.Id != account.Id && a.Name.ToLower() == name.ToLower(), ct))
        {
            throw new InvalidOperationException("Un compte entreprise porte déjà ce nom.");
        }

        if (request.DiscountPercent < 0 || request.DiscountPercent > MaxDiscountPercent)
        {
            throw new ArgumentException($"La remise négociée doit être comprise entre 0 et {MaxDiscountPercent:0} %.");
        }

        if (request.PaymentTermsDays < 0 || request.PaymentTermsDays > MaxPaymentTermsDays)
        {
            throw new ArgumentException($"Le délai de paiement doit être compris entre 0 et {MaxPaymentTermsDays} jours.");
        }

        InputLimits.RequireAmountInRange(request.CreditLimit, "Le plafond d'encours");
        string? email = Clean(request.Email, 160, "L'e-mail");
        if (email is not null && !email.Contains('@')) throw new ArgumentException("L'adresse e-mail n'est pas valide.");

        account.Name = name;
        account.ContactName = Clean(request.ContactName, 120, "Le contact");
        account.Phone = Clean(request.Phone, 30, "Le téléphone");
        account.Email = email;
        account.BillingAddress = Clean(request.BillingAddress, 300, "L'adresse de facturation");
        account.TaxId = Clean(request.TaxId, 60, "L'identifiant fiscal");
        account.Notes = Clean(request.Notes, 1000, "La note");
        account.DiscountPercent = Math.Round(request.DiscountPercent, 2, MidpointRounding.AwayFromZero);
        account.PaymentTermsDays = request.PaymentTermsDays;
        account.CreditLimit = request.CreditLimit;
        account.IsActive = request.IsActive;
    }

    private static string? Clean(string? value, int max, string label)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        string v = value.Trim();
        if (v.Length > max) throw new ArgumentException($"{label} ne peut pas dépasser {max} caractères.");
        return v;
    }

    private sealed record Stats(int Clients, decimal Outstanding, decimal Unbilled, decimal Overdue, int OpenInvoices)
    {
        public static readonly Stats Empty = new(0, 0, 0, 0, 0);
    }

    private async Task<Dictionary<int, Stats>> StatsAsync(int[] ids, CancellationToken ct)
    {
        if (ids.Length == 0) return new Dictionary<int, Stats>();
        var orders = await _db.Orders.AsNoTracking()
            .Where(o => o.CorporateAccountId != null && ids.Contains(o.CorporateAccountId.Value) && o.Status != OrderStatus.Cancelled)
            .Select(o => new { AccountId = o.CorporateAccountId!.Value, o.Total, o.PaidAmount, o.CorporateInvoiceId })
            .ToListAsync(ct);
        var invoices = await _db.CorporateInvoices.AsNoTracking()
            .Where(i => ids.Contains(i.CorporateAccountId) && i.Status == CorporateInvoiceStatus.Issued)
            .Select(i => new { i.Id, i.CorporateAccountId, i.DueDate })
            .ToListAsync(ct);
        var clients = await _db.Clients.AsNoTracking()
            .Where(c => c.CorporateAccountId != null && ids.Contains(c.CorporateAccountId.Value))
            .GroupBy(c => c.CorporateAccountId!.Value)
            .Select(g => new { Id = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Id, g => g.Count, ct);
        HashSet<int> overdueInvoices = invoices.Where(i => i.DueDate.Date < DateTime.Today).Select(i => i.Id).ToHashSet();

        return ids.ToDictionary(id => id, id =>
        {
            var own = orders.Where(o => o.AccountId == id).ToList();
            decimal Balance(decimal total, decimal paid) => Math.Max(0, total - paid);
            var openInvoiceIds = own.Where(o => o.CorporateInvoiceId != null && Balance(o.Total, o.PaidAmount) > 0.005m)
                .Select(o => o.CorporateInvoiceId!.Value).ToHashSet();
            return new Stats(
                clients.GetValueOrDefault(id),
                own.Sum(o => Balance(o.Total, o.PaidAmount)),
                own.Where(o => o.CorporateInvoiceId == null).Sum(o => Balance(o.Total, o.PaidAmount)),
                own.Where(o => o.CorporateInvoiceId is int inv && overdueInvoices.Contains(inv)).Sum(o => Balance(o.Total, o.PaidAmount)),
                invoices.Count(i => i.CorporateAccountId == id && openInvoiceIds.Contains(i.Id)));
        });
    }

    private static CorporateAccountDto ToDto(CorporateAccount a, Stats s) => new(
        a.Id, a.Name, a.ContactName, a.Phone, a.Email, a.BillingAddress, a.TaxId, a.DiscountPercent, a.PaymentTermsDays,
        a.CreditLimit, a.IsActive, a.Notes, a.CreatedAt, s.Clients, s.Outstanding, s.Unbilled, s.Overdue, s.OpenInvoices);

    private static CorporateOrderLineDto ToLine(Order o) => new(
        o.Id, o.TicketNumber, o.CreatedAt, o.Client?.FullName ?? string.Empty, o.Items.Sum(i => i.Quantity),
        o.Total, Math.Max(0, o.Balance), o.Status, o.Status.Label());

    private static CorporateInvoiceDto ToDto(CorporateInvoice i, string accountName, IEnumerable<Order> orders)
    {
        List<CorporateOrderLineDto> lines = orders.Where(o => o.Status != OrderStatus.Cancelled).OrderBy(o => o.CreatedAt).Select(ToLine).ToList();
        decimal balance = i.Status == CorporateInvoiceStatus.Cancelled ? 0 : lines.Sum(l => l.Balance);
        // Une facture soldée au comptoir (commande par commande) est affichée « Payée » même sans règlement global.
        CorporateInvoiceStatus status = i.Status == CorporateInvoiceStatus.Issued && balance <= 0.005m ? CorporateInvoiceStatus.Paid : i.Status;
        bool overdue = status == CorporateInvoiceStatus.Issued && i.DueDate.Date < DateTime.Today;
        return new CorporateInvoiceDto(
            i.Id, i.Number, i.CorporateAccountId, accountName, i.PeriodStart, i.PeriodEnd, i.IssuedAt, i.DueDate, i.Total,
            balance, status, status.Label(), overdue, i.Notes, i.CreatedByName, i.PaidAt, lines);
    }
}
