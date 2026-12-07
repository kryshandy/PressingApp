using Microsoft.EntityFrameworkCore;
using Pressing.Core.Data;
using Pressing.Core.Dtos;
using Pressing.Core.Entities;
using Pressing.Core.Security;

namespace Pressing.Core.Services;

/// <summary>
/// Prépayé : porte-monnaie du client (recharges, bonus, paiements, remboursements, retraits) et forfaits
/// d'articles (« 10 chemises »), consommés automatiquement au dépôt. L'argent reçu ou rendu (recharge, vente
/// ou remboursement de forfait, retrait) entre dans la clôture de caisse du jour selon son mode de paiement ;
/// un paiement de commande par le porte-monnaie n'est pas de l'argent reçu ce jour-là.
/// </summary>
public sealed class PrepaidService
{
    public const int MaxPackageQuantity = 500;
    public const int MaxValidityDays = 730;

    private readonly PressingDbContext _db;
    private readonly AuditService _audit;

    public PrepaidService(PressingDbContext db, AuditService audit)
    {
        _db = db;
        _audit = audit;
    }

    // ------------------------------------------------------------------ porte-monnaie

    public async Task<WalletDto> GetWalletAsync(int clientId, CancellationToken ct = default)
    {
        Client client = await _db.Clients.AsNoTracking().FirstOrDefaultAsync(c => c.Id == clientId, ct)
            ?? throw new KeyNotFoundException("Client introuvable.");
        List<WalletTransaction> transactions = await _db.WalletTransactions.AsNoTracking()
            .Where(t => t.ClientId == clientId)
            .OrderByDescending(t => t.CreatedAt).ThenByDescending(t => t.Id)
            .Take(100)
            .ToListAsync(ct);
        List<ClientPackage> packages = await _db.ClientPackages.AsNoTracking()
            .Where(p => p.ClientId == clientId)
            .OrderByDescending(p => p.PurchasedAt)
            .Take(50)
            .ToListAsync(ct);
        Dictionary<int, string> categories = await CategoryNamesAsync(packages.Select(p => p.CategoryId), ct);
        return new WalletDto(client.Id, client.FullName, client.WalletBalance,
            transactions.Select(ToDto).ToList(),
            packages.Select(p => ToDto(p, categories)).ToList());
    }

    public async Task<WalletDto> TopUpAsync(int clientId, WalletTopUpRequest request, CurrentUser user, CancellationToken ct = default)
    {
        InputLimits.RequirePositiveAmount(request.Amount, "Le montant de la recharge");
        RequireRealMoney(request.Method, "Une recharge");
        if (request.Bonus < 0 || request.Bonus > request.Amount)
        {
            throw new ArgumentException("Le bonus doit être compris entre 0 et le montant rechargé.");
        }

        if (request.Bonus > 0 && !IsManager(user))
        {
            throw new InvalidOperationException("Seul un manager ou un administrateur peut offrir un bonus de recharge.");
        }

        Client client = await ActiveClientAsync(clientId, ct);
        string? reference = Clean(request.Reference, 120);
        Add(client, WalletTransactionType.TopUp, request.Amount, request.Method, null, reference, null, user);
        if (request.Bonus > 0)
        {
            Add(client, WalletTransactionType.Bonus, request.Bonus, PaymentMethod.Wallet, null, reference, "Bonus de recharge", user);
        }

        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync(user, "wallet-topup", nameof(Client), client.Id.ToString(),
            $"Recharge porte-monnaie {client.FullName} : {request.Amount:N0} ({request.Method.Label()})" +
            (request.Bonus > 0 ? $" + bonus {request.Bonus:N0}" : string.Empty), ct: ct);
        return await GetWalletAsync(clientId, ct);
    }

    public async Task<WalletDto> WithdrawAsync(int clientId, WalletWithdrawRequest request, CurrentUser user, CancellationToken ct = default)
    {
        InputLimits.RequirePositiveAmount(request.Amount, "Le montant rendu");
        RequireRealMoney(request.Method, "Un retrait");
        Client client = await _db.Clients.FirstOrDefaultAsync(c => c.Id == clientId, ct)
            ?? throw new KeyNotFoundException("Client introuvable.");
        if (request.Amount > client.WalletBalance + 0.005m)
        {
            throw new InvalidOperationException($"Le porte-monnaie ne contient que {client.WalletBalance:N0}.");
        }

        Add(client, WalletTransactionType.Withdrawal, -request.Amount, request.Method, null, null, Clean(request.Note, 300), user);
        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync(user, "wallet-withdraw", nameof(Client), client.Id.ToString(),
            $"Porte-monnaie {client.FullName} : {request.Amount:N0} rendu ({request.Method.Label()})", ct: ct);
        return await GetWalletAsync(clientId, ct);
    }

    public async Task<WalletDto> AdjustAsync(int clientId, WalletAdjustRequest request, CurrentUser user, CancellationToken ct = default)
    {
        if (request.Amount == 0) throw new ArgumentException("Le montant de l'ajustement ne peut pas être nul.");
        InputLimits.RequireAmountInRange(Math.Abs(request.Amount), "Le montant de l'ajustement");
        string note = Clean(request.Note, 300) ?? throw new ArgumentException("Le motif de l'ajustement est obligatoire.");
        Client client = await _db.Clients.FirstOrDefaultAsync(c => c.Id == clientId, ct)
            ?? throw new KeyNotFoundException("Client introuvable.");
        if (client.WalletBalance + request.Amount < -0.005m)
        {
            throw new InvalidOperationException("L'ajustement rendrait le solde du porte-monnaie négatif.");
        }

        Add(client, WalletTransactionType.Adjustment, request.Amount, PaymentMethod.Wallet, null, null, note, user);
        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync(user, "wallet-adjust", nameof(Client), client.Id.ToString(),
            $"Ajustement porte-monnaie {client.FullName} : {request.Amount:+#,0;-#,0} · {note}", ct: ct);
        return await GetWalletAsync(clientId, ct);
    }

    /// <summary>Débit du porte-monnaie pour un paiement de commande (appelé par <see cref="PaymentService"/>).</summary>
    public static void DebitForOrder(PressingDbContext db, Client client, decimal amount, Order order, CurrentUser user)
    {
        if (amount > client.WalletBalance + 0.005m)
        {
            throw new InvalidOperationException(
                $"Solde du porte-monnaie insuffisant : {client.WalletBalance:N0} disponible(s) pour {amount:N0} à payer.");
        }

        AddTo(db, client, WalletTransactionType.Payment, -amount, PaymentMethod.Wallet, order.Id, order.TicketNumber, null, user);
    }

    /// <summary>Remboursement d'un paiement de commande fait par le porte-monnaie : le solde est recrédité.</summary>
    public static void CreditForRefund(PressingDbContext db, Client client, decimal amount, Order order, CurrentUser user) =>
        AddTo(db, client, WalletTransactionType.Refund, amount, PaymentMethod.Wallet, order.Id, order.TicketNumber, null, user);

    // ------------------------------------------------------------------ forfaits : catalogue

    public async Task<IReadOnlyList<PrepaidPackageDto>> ListPackagesAsync(bool includeInactive = false, CancellationToken ct = default)
    {
        IQueryable<PrepaidPackage> query = _db.PrepaidPackages.AsNoTracking();
        if (!includeInactive) query = query.Where(p => p.IsActive);
        List<PrepaidPackage> packages = await query.OrderBy(p => p.Name).ToListAsync(ct);
        int[] categoryIds = packages.Select(p => p.CategoryId).Distinct().ToArray();
        List<Category> categories = await _db.Categories.AsNoTracking().Include(c => c.Prices)
            .Where(c => categoryIds.Contains(c.Id)).ToListAsync(ct);
        return packages.Select(p => ToDto(p, categories.FirstOrDefault(c => c.Id == p.CategoryId))).ToList();
    }

    public async Task<PrepaidPackageDto> SavePackageAsync(int? id, SavePrepaidPackageRequest request, CurrentUser user, CancellationToken ct = default)
    {
        string name = (request.Name ?? string.Empty).Trim();
        if (name.Length is 0 or > 120) throw new ArgumentException("Le nom du forfait est obligatoire (120 caractères au plus).");
        if (request.Quantity < 1 || request.Quantity > MaxPackageQuantity)
            throw new ArgumentException($"Le forfait doit comprendre entre 1 et {MaxPackageQuantity} articles.");
        InputLimits.RequirePositiveAmount(request.Price, "Le prix du forfait");
        if (request.ValidityDays < 1 || request.ValidityDays > MaxValidityDays)
            throw new ArgumentException($"La validité doit être comprise entre 1 et {MaxValidityDays} jours.");
        Category category = await _db.Categories.Include(c => c.Prices).FirstOrDefaultAsync(c => c.Id == request.CategoryId, ct)
            ?? throw new KeyNotFoundException("Catégorie introuvable.");
        if (category.PricingUnit == PricingUnit.Kilogram)
            throw new InvalidOperationException("Un forfait compte des articles : il ne s'applique pas à une catégorie facturée au kilo.");
        if (!category.Prices.Any(p => p.ServiceType == request.ServiceType && p.IsActive))
            throw new InvalidOperationException($"Aucun tarif actif pour {category.Name} ({request.ServiceType.Label()}).");

        PrepaidPackage package;
        if (id is int existingId)
        {
            package = await _db.PrepaidPackages.FirstOrDefaultAsync(p => p.Id == existingId, ct)
                ?? throw new KeyNotFoundException("Forfait introuvable.");
        }
        else
        {
            package = new PrepaidPackage { CreatedAt = DateTime.Now };
            _db.PrepaidPackages.Add(package);
        }

        package.Name = name;
        package.CategoryId = category.Id;
        package.ServiceType = request.ServiceType;
        package.Quantity = request.Quantity;
        package.Price = request.Price;
        package.ValidityDays = request.ValidityDays;
        package.IsActive = request.IsActive;
        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync(user, id is null ? "create" : "update", nameof(PrepaidPackage), package.Id.ToString(),
            $"Forfait « {package.Name} » : {package.Quantity} × {category.Name} ({package.ServiceType.Label()}) pour {package.Price:N0}", ct: ct);
        return ToDto(package, category);
    }

    // ------------------------------------------------------------------ forfaits : vente et annulation

    public async Task<WalletDto> SellPackageAsync(int clientId, SellPackageRequest request, CurrentUser user, CancellationToken ct = default)
    {
        RequireRealMoney(request.Method, "Un forfait");
        Client client = await ActiveClientAsync(clientId, ct);
        PrepaidPackage package = await _db.PrepaidPackages.AsNoTracking().FirstOrDefaultAsync(p => p.Id == request.PrepaidPackageId, ct)
            ?? throw new KeyNotFoundException("Forfait introuvable.");
        if (!package.IsActive) throw new InvalidOperationException("Ce forfait n'est plus proposé à la vente.");

        DateTime now = DateTime.Now;
        var sold = new ClientPackage
        {
            ClientId = client.Id,
            PrepaidPackageId = package.Id,
            Name = package.Name,
            CategoryId = package.CategoryId,
            ServiceType = package.ServiceType,
            TotalQuantity = package.Quantity,
            RemainingQuantity = package.Quantity,
            PricePaid = package.Price,
            Method = request.Method,
            Reference = Clean(request.Reference, 120),
            PurchasedAt = now,
            ExpiresAt = now.Date.AddDays(package.ValidityDays),
            StaffUserId = user.StaffId
        };
        _db.ClientPackages.Add(sold);
        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync(user, "package-sale", nameof(ClientPackage), sold.Id.ToString(),
            $"Forfait « {sold.Name} » vendu à {client.FullName} : {sold.PricePaid:N0} ({sold.Method.Label()})", ct: ct);
        return await GetWalletAsync(clientId, ct);
    }

    public async Task<WalletDto> CancelPackageAsync(int clientPackageId, CancelClientPackageRequest request, CurrentUser user, CancellationToken ct = default)
    {
        ClientPackage package = await _db.ClientPackages.FirstOrDefaultAsync(p => p.Id == clientPackageId, ct)
            ?? throw new KeyNotFoundException("Forfait introuvable.");
        if (package.CancelledAt is not null) throw new InvalidOperationException("Ce forfait est déjà annulé.");
        InputLimits.RequireAmountInRange(request.RefundAmount, "Le remboursement");
        decimal maxRefund = MaxRefund(package);
        if (request.RefundAmount > maxRefund + 0.005m)
        {
            throw new InvalidOperationException(
                $"Le remboursement ne peut pas dépasser la part non consommée du forfait ({maxRefund:N0}).");
        }

        Client client = await _db.Clients.FirstAsync(c => c.Id == package.ClientId, ct);
        DateTime now = DateTime.Now;
        package.CancelledAt = now;
        package.RefundAmount = request.RefundAmount;
        package.RefundMethod = request.RefundAmount > 0 ? request.Method : null;
        if (request.RefundAmount > 0 && request.Method == PaymentMethod.Wallet)
        {
            Add(client, WalletTransactionType.Refund, request.RefundAmount, PaymentMethod.Wallet, null, null,
                $"Remboursement du forfait « {package.Name} »", user);
        }

        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync(user, "package-cancel", nameof(ClientPackage), package.Id.ToString(),
            $"Forfait « {package.Name} » de {client.FullName} annulé ({package.RemainingQuantity}/{package.TotalQuantity} restants), " +
            $"remboursé {request.RefundAmount:N0}{(request.RefundAmount > 0 ? $" ({request.Method.Label()})" : string.Empty)}" +
            (string.IsNullOrWhiteSpace(request.Note) ? string.Empty : $" · {request.Note.Trim()}"), ct: ct);
        return await GetWalletAsync(package.ClientId, ct);
    }

    /// <summary>Part non consommée du prix payé : prix × restants ÷ total, arrondie à l'unité.</summary>
    public static decimal MaxRefund(ClientPackage package) =>
        package.TotalQuantity <= 0 ? 0
            : Math.Round(package.PricePaid * package.RemainingQuantity / package.TotalQuantity, 0, MidpointRounding.AwayFromZero);

    // ------------------------------------------------------------------ forfaits : consommation au dépôt

    /// <summary>Ligne d'un dépôt candidate à la couverture par un forfait.</summary>
    public sealed record LineToCover(int CategoryId, ServiceType ServiceType, int Quantity, decimal UnitPrice);

    public sealed record Allocation(int ClientPackageId, string Name, int Quantity, decimal Value);

    /// <summary>
    /// Couvre les lignes à la pièce par les forfaits actifs du client (ceux qui expirent le plus tôt d'abord).
    /// Le supplément express reste dû : seul le prix de base des articles couverts est déduit.
    /// </summary>
    public static async Task<List<Allocation>> AllocateAsync(PressingDbContext db, int clientId, IReadOnlyList<LineToCover> lines, CancellationToken ct)
    {
        DateTime today = DateTime.Today;
        List<ClientPackage> packages = await db.ClientPackages.AsNoTracking()
            .Where(p => p.ClientId == clientId && p.CancelledAt == null && p.RemainingQuantity > 0 && p.ExpiresAt >= today)
            .OrderBy(p => p.ExpiresAt).ThenBy(p => p.Id)
            .ToListAsync(ct);
        var remaining = packages.ToDictionary(p => p.Id, p => p.RemainingQuantity);
        var result = new Dictionary<int, (string Name, int Quantity, decimal Value)>();
        foreach (LineToCover line in lines)
        {
            int toCover = line.Quantity;
            foreach (ClientPackage package in packages.Where(p => p.CategoryId == line.CategoryId && p.ServiceType == line.ServiceType))
            {
                if (toCover == 0) break;
                int take = Math.Min(toCover, remaining[package.Id]);
                if (take == 0) continue;
                remaining[package.Id] -= take;
                toCover -= take;
                (string Name, int Quantity, decimal Value) current = result.GetValueOrDefault(package.Id, (package.Name, 0, 0m));
                result[package.Id] = (package.Name, current.Quantity + take, current.Value + take * line.UnitPrice);
            }
        }

        return result.Select(r => new Allocation(r.Key, r.Value.Name, r.Value.Quantity, r.Value.Value)).ToList();
    }

    /// <summary>Enregistre la consommation des forfaits par une commande (contrôle des restants au moment de l'écriture).</summary>
    public static async Task ConsumeAsync(PressingDbContext db, Order order, IReadOnlyList<Allocation> allocations, CancellationToken ct)
    {
        foreach (Allocation allocation in allocations)
        {
            ClientPackage package = await db.ClientPackages.FirstAsync(p => p.Id == allocation.ClientPackageId, ct);
            if (package.RemainingQuantity < allocation.Quantity || package.CancelledAt is not null)
            {
                throw new InvalidOperationException($"Le forfait « {package.Name} » vient d'être modifié : relancez le dépôt.");
            }

            package.RemainingQuantity -= allocation.Quantity;
            db.PackageUsages.Add(new PackageUsage
            {
                ClientPackageId = package.Id,
                OrderId = order.Id,
                Quantity = allocation.Quantity,
                Value = allocation.Value,
                CreatedAt = DateTime.Now
            });
        }
    }

    /// <summary>Annulation d'une commande : les articles consommés retournent dans leurs forfaits.</summary>
    public static async Task RestoreAsync(PressingDbContext db, int orderId, CancellationToken ct)
    {
        List<PackageUsage> usages = await db.PackageUsages.Where(u => u.OrderId == orderId && u.ReversedAt == null).ToListAsync(ct);
        foreach (PackageUsage usage in usages)
        {
            ClientPackage package = await db.ClientPackages.FirstAsync(p => p.Id == usage.ClientPackageId, ct);
            package.RemainingQuantity = Math.Min(package.TotalQuantity, package.RemainingQuantity + usage.Quantity);
            usage.ReversedAt = DateTime.Now;
        }
    }

    // ------------------------------------------------------------------ caisse

    /// <summary>
    /// Argent du prépayé reçu (+) ou rendu (−) ce jour-là, par mode de paiement : recharges, retraits, ventes et
    /// remboursements de forfaits. Les mouvements « porte-monnaie » (bonus, paiements, ajustements) n'en font pas partie.
    /// </summary>
    public static async Task<Dictionary<PaymentMethod, decimal>> CashMovementsAsync(PressingDbContext db, DateTime day, CancellationToken ct)
    {
        DateTime start = day.Date, end = start.AddDays(1);
        var wallet = await db.WalletTransactions.AsNoTracking()
            .Where(t => t.CreatedAt >= start && t.CreatedAt < end &&
                        (t.Type == WalletTransactionType.TopUp || t.Type == WalletTransactionType.Withdrawal))
            .Select(t => new { t.Method, t.Amount })
            .ToListAsync(ct);
        var sales = await db.ClientPackages.AsNoTracking()
            .Where(p => p.PurchasedAt >= start && p.PurchasedAt < end)
            .Select(p => new { p.Method, p.PricePaid })
            .ToListAsync(ct);
        var refunds = await db.ClientPackages.AsNoTracking()
            .Where(p => p.CancelledAt >= start && p.CancelledAt < end && p.RefundAmount > 0)
            .Select(p => new { p.RefundMethod, p.RefundAmount })
            .ToListAsync(ct);

        var totals = new Dictionary<PaymentMethod, decimal>();
        void Add(PaymentMethod method, decimal amount)
        {
            if (method == PaymentMethod.Wallet) return;
            totals[method] = totals.GetValueOrDefault(method) + amount;
        }

        foreach (var t in wallet) Add(t.Method, t.Amount);
        foreach (var s in sales) Add(s.Method, s.PricePaid);
        foreach (var r in refunds) Add(r.RefundMethod ?? PaymentMethod.Cash, -r.RefundAmount);
        return totals;
    }

    // ------------------------------------------------------------------ interne

    private void Add(Client client, WalletTransactionType type, decimal amount, PaymentMethod method, int? orderId,
        string? reference, string? note, CurrentUser user) =>
        AddTo(_db, client, type, amount, method, orderId, reference, note, user);

    private static void AddTo(PressingDbContext db, Client client, WalletTransactionType type, decimal amount, PaymentMethod method,
        int? orderId, string? reference, string? note, CurrentUser user)
    {
        client.WalletBalance = Math.Max(0, client.WalletBalance + amount);
        client.UpdatedAt = DateTime.Now;
        db.WalletTransactions.Add(new WalletTransaction
        {
            ClientId = client.Id,
            Type = type,
            Amount = amount,
            BalanceAfter = client.WalletBalance,
            Method = method,
            OrderId = orderId,
            Reference = reference,
            Note = note,
            StaffUserId = user.StaffId,
            StaffName = string.IsNullOrWhiteSpace(user.Name) ? null : user.Name,
            CreatedAt = DateTime.Now
        });
    }

    private async Task<Client> ActiveClientAsync(int clientId, CancellationToken ct)
    {
        Client client = await _db.Clients.FirstOrDefaultAsync(c => c.Id == clientId, ct)
            ?? throw new KeyNotFoundException("Client introuvable.");
        if (!client.IsActive) throw new InvalidOperationException("Ce client est désactivé.");
        return client;
    }

    private static void RequireRealMoney(PaymentMethod method, string what)
    {
        if (!Enum.IsDefined(method)) throw new ArgumentException("Mode de paiement inconnu.");
        if (method == PaymentMethod.Wallet)
            throw new InvalidOperationException($"{what} se règle en espèces, Mobile Money, carte ou virement, pas avec le porte-monnaie.");
    }

    private static bool IsManager(CurrentUser user) =>
        user.Role == nameof(UserRole.Manager) || user.Role == nameof(UserRole.Admin);

    private static string? Clean(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        string v = value.Trim();
        return v.Length > max ? v[..max] : v;
    }

    private async Task<Dictionary<int, string>> CategoryNamesAsync(IEnumerable<int> ids, CancellationToken ct)
    {
        int[] set = ids.Distinct().ToArray();
        return await _db.Categories.AsNoTracking().Where(c => set.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, ct);
    }

    private static WalletTransactionDto ToDto(WalletTransaction t) => new(
        t.Id, t.Type, t.Type.Label(), t.Amount, t.BalanceAfter, t.Method, t.Method.Label(), t.OrderId, t.Reference, t.Note,
        t.StaffName, t.CreatedAt);

    private static ClientPackageDto ToDto(ClientPackage p, IReadOnlyDictionary<int, string> categories)
    {
        bool expired = p.ExpiresAt.Date < DateTime.Today;
        bool active = p.CancelledAt is null && !expired && p.RemainingQuantity > 0;
        string status = p.CancelledAt is not null ? "Annulé"
            : p.RemainingQuantity == 0 ? "Épuisé"
            : expired ? "Expiré"
            : "Actif";
        return new ClientPackageDto(p.Id, p.Name, p.CategoryId, categories.GetValueOrDefault(p.CategoryId, "—"), p.ServiceType,
            p.ServiceType.Label(), p.TotalQuantity, p.RemainingQuantity, p.PricePaid, p.PurchasedAt, p.ExpiresAt, active, status,
            p.CancelledAt, p.RefundAmount);
    }

    private static PrepaidPackageDto ToDto(PrepaidPackage p, Category? category)
    {
        decimal unit = category?.Prices.FirstOrDefault(x => x.ServiceType == p.ServiceType && x.IsActive)?.Price ?? 0;
        return new PrepaidPackageDto(p.Id, p.Name, p.CategoryId, category?.Name ?? "—", p.ServiceType, p.ServiceType.Label(),
            p.Quantity, p.Price, p.ValidityDays, p.IsActive, unit * p.Quantity);
    }
}
