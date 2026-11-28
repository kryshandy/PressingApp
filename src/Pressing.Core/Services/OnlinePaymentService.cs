using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Pressing.Core.Data;
using Pressing.Core.Dtos;
using Pressing.Core.Entities;
using Pressing.Core.Options;
using Pressing.Core.Payments;
using Pressing.Core.Security;

namespace Pressing.Core.Services;

/// <summary>Information de statut venant du webhook ou de la relecture « GET /status ».</summary>
public sealed record OnlinePaymentUpdate(
    string Status,
    decimal? Amount,
    string? Method,
    string? FailureReason,
    DateTime? PaidAt,
    string Source);

public static class OnlinePaymentLabels
{
    public static string Label(this OnlinePaymentStatus status) => status switch
    {
        OnlinePaymentStatus.Pending => "En attente",
        OnlinePaymentStatus.Processing => "En cours",
        OnlinePaymentStatus.Completed => "Payé",
        OnlinePaymentStatus.Failed => "Échec",
        OnlinePaymentStatus.Cancelled => "Annulé",
        OnlinePaymentStatus.Refunded => "Remboursé",
        OnlinePaymentStatus.AmountMismatch => "Montant insuffisant",
        _ => status.ToString()
    };

    public static string MethodLabel(string? method) => method?.ToLowerInvariant() switch
    {
        "orange_money" => "Orange Money",
        "mtn_momo" => "MTN MoMo",
        "stripe" => "Carte (Stripe)",
        "paypal" => "PayPal",
        "saspay" => "SasPay",
        null or "" => "",
        var other => other
    };
}

/// <summary>
/// Paiement du solde d'une commande en ligne. Le <see cref="Payment"/> n'est créé qu'une seule fois, à la confirmation,
/// quelle qu'en soit la source (webhook, page de retour, tâche de fond, Desktop) : verrou de processus, statut relu
/// sous verrou, lien unique OnlinePayment → Payment.
/// </summary>
public class OnlinePaymentService
{
    internal static readonly string[] AllowedMethods = ["orange_money", "mtn_momo", "stripe", "paypal"];

    private static readonly SemaphoreSlim ConfirmLock = new(1, 1);
    private static readonly TimeSpan ReuseWindow = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan MinCheckInterval = TimeSpan.FromSeconds(2);

    private readonly PressingDbContext _db;
    private readonly PaymentService _payments;
    private readonly NotificationService _notifications;
    private readonly AuditService _audit;
    private readonly IReadOnlyList<IPaymentGateway> _gateways;
    private readonly OnlinePaymentOptions _options;
    private readonly ILogger<OnlinePaymentService> _logger;

    public OnlinePaymentService(
        PressingDbContext db,
        PaymentService payments,
        NotificationService notifications,
        AuditService audit,
        IEnumerable<IPaymentGateway> gateways,
        OnlinePaymentOptions options,
        ILogger<OnlinePaymentService> logger)
    {
        _db = db;
        _payments = payments;
        _notifications = notifications;
        _audit = audit;
        _gateways = gateways.ToList();
        _options = options;
        _logger = logger;
    }

    /// <param name="forStaff">Le personnel reçoit aussi l'adresse du lien SasPay fixe (QR du comptoir).</param>
    public OnlinePaymentConfigDto GetConfig(bool forStaff = false) => new(
        _options.IsEnabled,
        _options.ActiveProviders.FirstOrDefault() ?? _options.Provider.ToLowerInvariant(),
        _options.ActiveProviders
            .Select(p => new PaymentProviderDto(p, ProviderChoiceLabel(p), PaymentProviders.Description(p),
                PaymentProviders.RequiresManualConfirmation(p)))
            .ToList(),
        _options.SimulationEnabled && (_options.Provider == PaymentProviders.Simulated || _options.SimulateMissing),
        forStaff && _options.IsProviderActive(PaymentProviders.SasPayLink) && _options.SasPay.HasPaymentLink ? _options.SasPay.PaymentLinkUrl : null);

    /// <summary>Libellé de choix : « CamerPay — Orange Money / MTN », « SasPay — Mobile Money / carte », « Lien SasPay ».</summary>
    public static string ProviderChoiceLabel(string provider) => provider switch
    {
        PaymentProviders.CamerPay => "CamerPay — Orange Money / MTN",
        PaymentProviders.SasPay => "SasPay — Mobile Money / carte",
        PaymentProviders.SasPayLink => "Lien SasPay",
        _ => PaymentProviders.Label(provider)
    };

    private IPaymentGateway? GatewayFor(string provider) =>
        _gateways.FirstOrDefault(g => string.Equals(g.Provider, provider, StringComparison.OrdinalIgnoreCase));

    // ------------------------------------------------------------------ Démarrage

    public async Task<StartOnlinePaymentResponse> StartAsync(
        int clientId,
        int orderId,
        StartOnlinePaymentRequest? request,
        CancellationToken ct = default,
        CurrentUser? actor = null,
        Func<int, string>? returnUrlFor = null)
    {
        if (!_options.IsEnabled)
            throw new InvalidOperationException("Le paiement en ligne n'est pas disponible pour le moment.");

        string provider = string.IsNullOrWhiteSpace(request?.Provider)
            ? _options.ActiveProviders[0]
            : request!.Provider.Trim().ToLowerInvariant();
        if (!_options.IsProviderActive(provider))
            throw new ArgumentException("Ce mode de paiement en ligne n'est pas disponible.");

        Order order = await _db.Orders.Include(o => o.Client)
            .FirstOrDefaultAsync(o => o.Id == orderId && o.ClientId == clientId, ct)
            ?? throw new KeyNotFoundException("Commande introuvable.");

        if (order.Status == OrderStatus.Cancelled)
            throw new InvalidOperationException("Cette commande est annulée : elle ne peut pas être payée.");

        decimal balance = order.Total - order.PaidAmount;
        if (balance <= 0.005m)
            throw new InvalidOperationException("Cette commande est déjà soldée.");

        string? method = string.IsNullOrWhiteSpace(request?.Method) ? null : request!.Method.Trim().ToLowerInvariant();
        if (method is not null && !AllowedMethods.Contains(method))
            throw new ArgumentException("Mode de paiement inconnu (orange_money, mtn_momo, stripe ou paypal).");

        // Un paiement récent encore en attente pour le même montant est réutilisé : pas de doublon à chaque clic.
        DateTime since = DateTime.Now - ReuseWindow;
        OnlinePayment? existing = (await _db.OnlinePayments
                .Where(p => p.OrderId == orderId && p.ClientId == clientId && p.PayUrl != null &&
                            (p.Status == OnlinePaymentStatus.Pending || p.Status == OnlinePaymentStatus.Processing) &&
                            p.CreatedAt > since)
                .OrderByDescending(p => p.CreatedAt)
                .ToListAsync(ct))
            .FirstOrDefault(p => Math.Abs(p.Amount - balance) < 0.005m && p.Method == method && p.Provider == provider);
        if (existing is not null)
            return new StartOnlinePaymentResponse(existing.Id, existing.PayUrl!, existing.Status);

        int sequence = await _db.OnlinePayments.CountAsync(p => p.OrderId == orderId, ct) + 1;
        string invoice;
        do
        {
            invoice = Truncate($"{_options.InvoicePrefix}{order.TicketNumber}", 90) + $"-P{sequence++:00}";
        }
        while (await _db.OnlinePayments.AnyAsync(p => p.InvoiceId == invoice, ct));

        var payment = new OnlinePayment
        {
            OrderId = order.Id,
            ClientId = clientId,
            Amount = balance,
            InvoiceId = invoice,
            Method = method,
            Provider = provider,
            Status = OnlinePaymentStatus.Pending
        };
        _db.OnlinePayments.Add(payment);
        await _db.SaveChangesAsync(ct);

        CurrentUser who = actor ?? new CurrentUser { ClientId = clientId, Name = order.Client.FullName, Role = "Client" };

        if (PaymentProviders.RequiresManualConfirmation(provider))
        {
            // Lien SasPay fixe : aucune notification vers l'application, le personnel confirmera le paiement reçu.
            if (!_options.SasPay.HasPaymentLink)
            {
                payment.Status = OnlinePaymentStatus.Failed;
                payment.FailureReason = "Le lien de paiement SasPay n'est pas configuré.";
                await _db.SaveChangesAsync(ct);
                throw new InvalidOperationException(payment.FailureReason);
            }

            payment.PayUrl = _options.SasPay.PaymentLinkUrl;
            payment.Status = OnlinePaymentStatus.Pending;
            payment.UpdatedAt = DateTime.Now;
            await _db.SaveChangesAsync(ct);
            await _audit.LogAsync(who, "online-payment-start", nameof(OnlinePayment), payment.Id.ToString(),
                $"Paiement par lien SasPay de {balance:N0} démarré pour {order.TicketNumber} ({invoice}), à confirmer par le personnel", ct: ct);
            return new StartOnlinePaymentResponse(payment.Id, payment.PayUrl, payment.Status);
        }

        IPaymentGateway gateway = GatewayFor(provider)
            ?? throw new InvalidOperationException("Le paiement en ligne n'est pas disponible pour le moment.");
        GatewayInitiateResult result = await gateway.InitiateAsync(new GatewayInitiateRequest(
            balance,
            _options.Currency,
            invoice,
            method,
            FormatPhone(request?.PayerPhone) ?? FormatPhone(order.Client.WhatsApp) ?? FormatPhone(order.Client.Phone),
            string.IsNullOrWhiteSpace(order.Client.Email) ? null : order.Client.Email,
            order.Client.FullName,
            _options.CallbackUrl,
            returnUrlFor?.Invoke(payment.Id) ?? _options.ReturnUrl(payment.Id)), ct);

        payment.UpdatedAt = DateTime.Now;
        if (!result.Ok)
        {
            payment.Status = OnlinePaymentStatus.Failed;
            payment.FailureReason = Truncate(result.Error ?? "Le service de paiement est indisponible.", 500);
            await _db.SaveChangesAsync(ct);
            throw new InvalidOperationException(payment.FailureReason);
        }

        payment.TransactionUuid = result.TransactionUuid;
        payment.PayUrl = result.PayUrl;
        payment.Status = result.Status == "processing" ? OnlinePaymentStatus.Processing : OnlinePaymentStatus.Pending;
        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync(
            who,
            "online-payment-start", nameof(OnlinePayment), payment.Id.ToString(),
            $"Paiement en ligne de {balance:N0} démarré pour {order.TicketNumber} ({invoice})", ct: ct);

        return new StartOnlinePaymentResponse(payment.Id, payment.PayUrl!, payment.Status);
    }

    /// <summary>Paiement du solde démarré par le personnel (QR code au comptoir) pour le client de la commande.</summary>
    public async Task<StartOnlinePaymentResponse> StartForStaffAsync(
        int orderId, StartOnlinePaymentRequest? request, CurrentUser staff, CancellationToken ct = default)
    {
        int clientId = await _db.Orders.Where(o => o.Id == orderId).Select(o => (int?)o.ClientId).FirstOrDefaultAsync(ct)
            ?? throw new KeyNotFoundException("Commande introuvable.");
        return await StartAsync(clientId, orderId, request, ct, staff);
    }

    // ------------------------------------------------------------------ Confirmation

    /// <summary>
    /// Applique un statut reçu (webhook ou relecture). Idempotent : un paiement déjà encaissé n'est jamais encaissé
    /// deux fois, et un « failed » suivi d'un « completed » (reprise) est encaissé une seule fois.
    /// </summary>
    public async Task<OnlinePayment> ConfirmAsync(int onlinePaymentId, OnlinePaymentUpdate update, CancellationToken ct = default)
    {
        await ConfirmLock.WaitAsync(ct);
        try
        {
            OnlinePayment op = await _db.OnlinePayments.FirstOrDefaultAsync(p => p.Id == onlinePaymentId, ct)
                ?? throw new KeyNotFoundException("Paiement en ligne introuvable.");
            await _db.Entry(op).ReloadAsync(ct);
            await ApplyAsync(op, update, ct);
            return op;
        }
        finally
        {
            ConfirmLock.Release();
        }
    }

    private async Task ApplyAsync(OnlinePayment op, OnlinePaymentUpdate update, CancellationToken ct)
    {
        string status = update.Status.Trim().ToLowerInvariant();
        op.LastCheckedAt = DateTime.Now;
        if (!string.IsNullOrWhiteSpace(update.Method)) op.Method = Truncate(update.Method, 40);

        bool alreadyCashed = op.PaymentId.HasValue || op.Status == OnlinePaymentStatus.Completed;
        if (alreadyCashed)
        {
            if (status == "refunded" && op.Status != OnlinePaymentStatus.Refunded)
            {
                op.Status = OnlinePaymentStatus.Refunded;
                op.UpdatedAt = DateTime.Now;
                await _db.SaveChangesAsync(ct);
                await NotifyOrderAsync(op, "Paiement en ligne remboursé",
                    $"{op.InvoiceId} a été remboursé chez l'agrégateur : vérifiez la commande et la caisse.",
                    NotificationKind.Warning, ct);
            }
            else
            {
                await _db.SaveChangesAsync(ct);
            }

            return;
        }

        switch (status)
        {
            case "completed":
                await CompleteAsync(op, update, ct);
                break;

            case "failed" or "cancelled" or "canceled" or "expired":
                op.Status = status == "failed" ? OnlinePaymentStatus.Failed : OnlinePaymentStatus.Cancelled;
                op.FailureReason = Truncate(string.IsNullOrWhiteSpace(update.FailureReason)
                    ? (op.Status == OnlinePaymentStatus.Failed ? "Le paiement a échoué." : "Le paiement a été annulé.")
                    : update.FailureReason!, 500);
                op.UpdatedAt = DateTime.Now;
                await _db.SaveChangesAsync(ct);
                break;

            case "processing":
                op.Status = OnlinePaymentStatus.Processing;
                op.UpdatedAt = DateTime.Now;
                await _db.SaveChangesAsync(ct);
                break;

            default:
                await _db.SaveChangesAsync(ct);
                break;
        }
    }

    private async Task CompleteAsync(OnlinePayment op, OnlinePaymentUpdate update, CancellationToken ct)
    {
        decimal received = update.Amount ?? op.Amount;
        if (received + 0.005m < op.Amount)
        {
            op.Status = OnlinePaymentStatus.AmountMismatch;
            op.FailureReason = Truncate(
                $"Montant reçu ({received:N0}) inférieur au montant demandé ({op.Amount:N0}) : aucun encaissement.", 500);
            op.UpdatedAt = DateTime.Now;
            await _db.SaveChangesAsync(ct);
            _logger.LogWarning("Paiement en ligne {Invoice} : montant reçu insuffisant, aucun encaissement.", op.InvoiceId);
            await NotifyOrderAsync(op, "Paiement en ligne : montant insuffisant",
                $"{op.InvoiceId} : reçu {received:N0} pour {op.Amount:N0} demandés. Rien n'a été encaissé, vérifiez avec l'agrégateur.",
                NotificationKind.Danger, ct);
            return;
        }

        Order order = await _db.Orders.Include(o => o.Client).FirstAsync(o => o.Id == op.OrderId, ct);
        decimal balance = order.Total - order.PaidAmount;
        var system = new CurrentUser { Name = "Paiement en ligne", Role = "System" };

        op.Status = OnlinePaymentStatus.Completed;
        op.FailureReason = null;
        op.CompletedAt = DateTime.Now;
        op.UpdatedAt = DateTime.Now;

        if (order.Status == OrderStatus.Cancelled || balance <= 0.005m)
        {
            // Le solde a été réglé autrement entre-temps (ou la commande annulée) : on ne crée pas de paiement.
            op.FailureReason = "Reçu alors que la commande n'avait plus de solde : remboursement à effectuer.";
            await _db.SaveChangesAsync(ct);
            await NotifyOrderAsync(op, "Paiement en ligne à rembourser",
                $"{op.InvoiceId} : {received:N0} reçus pour une commande sans solde. Aucun encaissement enregistré.",
                NotificationKind.Danger, ct);
            return;
        }

        decimal amount = Math.Min(op.Amount, balance);
        DateTime? paidAt = update.PaidAt is { } d && d <= DateTime.Now ? d : null;
        Payment payment = await _payments.AddPaymentCoreAsync(
            order, amount, PaymentMethod.MobileMoney, op.TransactionUuid ?? op.InvoiceId,
            $"Paiement en ligne {ViaLabel(op)} ({op.InvoiceId})",
            paidAt, system, ct);
        op.Payment = payment;
        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync(system, "online-payment", nameof(Order), order.Id.ToString(),
            $"{amount:N0} encaissés en ligne sur {order.TicketNumber} ({op.InvoiceId}, source : {update.Source})", ct: ct);
        await _notifications.NotifyAsync("Paiement en ligne reçu",
            $"{order.TicketNumber} : {amount:N0} encaissés en ligne.",
            NotificationKind.Success, $"/orders/{order.Id}", ct);
    }

    private static string ViaLabel(OnlinePayment op)
    {
        string method = OnlinePaymentLabels.MethodLabel(op.Method);
        return string.IsNullOrEmpty(method) ? PaymentProviders.Label(op.Provider) : method;
    }

    // ------------------------------------------------------------------ Confirmation manuelle (lien SasPay)

    /// <summary>
    /// Le personnel confirme avoir reçu le paiement d'un lien SasPay fixe (qui ne notifie pas l'application) :
    /// saisie de la référence SasPay, encaissement unique, audit.
    /// </summary>
    public async Task<OnlinePayment> ConfirmManualAsync(
        int onlinePaymentId, string reference, CurrentUser staff, CancellationToken ct = default)
    {
        string clean = (reference ?? string.Empty).Trim();
        if (clean.Length < 3 || clean.Length > 100 || clean.Any(char.IsControl))
            throw new ArgumentException("Saisissez la référence SasPay du paiement (3 à 100 caractères).");

        await ConfirmLock.WaitAsync(ct);
        try
        {
            OnlinePayment op = await _db.OnlinePayments.FirstOrDefaultAsync(p => p.Id == onlinePaymentId, ct)
                ?? throw new KeyNotFoundException("Paiement en ligne introuvable.");
            await _db.Entry(op).ReloadAsync(ct);

            if (!PaymentProviders.RequiresManualConfirmation(op.Provider))
                throw new InvalidOperationException("Ce paiement se confirme automatiquement : aucune confirmation manuelle n'est possible.");
            if (op.PaymentId.HasValue || op.Status == OnlinePaymentStatus.Completed)
                throw new InvalidOperationException("Ce paiement a déjà été confirmé et encaissé.");
            if (op.Status is OnlinePaymentStatus.Refunded or OnlinePaymentStatus.AmountMismatch)
                throw new InvalidOperationException("Ce paiement ne peut plus être confirmé.");
            if (await _db.OnlinePayments.AnyAsync(p => p.Id != op.Id && p.TransactionUuid == clean, ct))
                throw new InvalidOperationException("Cette référence SasPay a déjà servi à confirmer un autre paiement.");

            op.TransactionUuid = clean;
            op.Method = "saspay";
            await _db.SaveChangesAsync(ct);
            await ApplyAsync(op, new OnlinePaymentUpdate("completed", op.Amount, "saspay", null, null, "confirmation manuelle"), ct);
            await _audit.LogAsync(staff, "online-payment-manual-confirm", nameof(OnlinePayment), op.Id.ToString(),
                $"Paiement par lien SasPay confirmé par le personnel ({op.InvoiceId}, référence {clean})", ct: ct);
            return op;
        }
        finally
        {
            ConfirmLock.Release();
        }
    }

    /// <summary>
    /// Webhook SasPay valide (signature vérifiée par l'appelant) : le contenu n'est jamais cru sur parole, on relit le
    /// statut de chaque paiement SasPay en attente chez SasPay (GET statut + vérification). Retourne le nombre de changements.
    /// </summary>
    public Task<int> HandleSasPayWebhookAsync(CancellationToken ct = default) =>
        ReconcilePendingAsync(PaymentProviders.SasPay, ct);

    private async Task NotifyOrderAsync(OnlinePayment op, string title, string message, NotificationKind kind, CancellationToken ct) =>
        await _notifications.NotifyAsync(title, message, kind, $"/orders/{op.OrderId}", ct);

    /// <summary>Webhook signé déjà vérifié par l'appelant. Retourne faux si la facture est inconnue.</summary>
    public async Task<bool> HandleWebhookAsync(
        string uuid, string invoiceId, string status, string amountText, string? failureReason, CancellationToken ct = default)
    {
        OnlinePayment? op = await _db.OnlinePayments.AsNoTracking().FirstOrDefaultAsync(p => p.InvoiceId == invoiceId, ct);
        if (op is null) return false;

        if (!string.IsNullOrEmpty(op.TransactionUuid) &&
            !string.Equals(op.TransactionUuid, uuid, StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogWarning("Webhook de paiement : identifiant de transaction différent pour {Invoice}, ignoré.", invoiceId);
            return false;
        }

        if (string.IsNullOrEmpty(op.TransactionUuid))
        {
            OnlinePayment tracked = await _db.OnlinePayments.FirstAsync(p => p.Id == op.Id, ct);
            tracked.TransactionUuid = uuid;
            await _db.SaveChangesAsync(ct);
        }

        decimal? amount = CamerPayGateway.ParseAmount(amountText);
        await ConfirmAsync(op.Id, new OnlinePaymentUpdate(status, amount, null, failureReason, null, "webhook"), ct);
        return true;
    }

    // ------------------------------------------------------------------ Relecture et réconciliation

    /// <summary>Relit le statut chez l'agrégateur (si le paiement n'est pas définitif) et applique le résultat.</summary>
    public async Task<OnlinePayment> CheckAsync(int onlinePaymentId, CancellationToken ct = default)
    {
        OnlinePayment op = await _db.OnlinePayments.FirstOrDefaultAsync(p => p.Id == onlinePaymentId, ct)
            ?? throw new KeyNotFoundException("Paiement en ligne introuvable.");

        if (op.Status is OnlinePaymentStatus.Completed or OnlinePaymentStatus.Refunded or OnlinePaymentStatus.AmountMismatch ||
            string.IsNullOrEmpty(op.TransactionUuid))
        {
            return op;
        }

        IPaymentGateway? gateway = GatewayFor(op.Provider);
        if (gateway is null)
        {
            op.LastCheckedAt = DateTime.Now;
            await _db.SaveChangesAsync(ct);
            return op;
        }

        GatewayStatusResult result = await gateway.GetStatusAsync(op.TransactionUuid, ct);
        if (!result.Reachable || !result.Found)
        {
            op.LastCheckedAt = DateTime.Now;
            await _db.SaveChangesAsync(ct);
            return op;
        }

        return await ConfirmAsync(op.Id,
            new OnlinePaymentUpdate(result.Status, result.Amount, result.Method, result.FailureReason, result.PaidAt, "relecture"), ct);
    }

    /// <summary>Relit les paiements en attente de moins de 24 h (et les échecs récents, qui peuvent être repris).</summary>
    public async Task<int> ReconcilePendingAsync(CancellationToken ct = default) => await ReconcilePendingAsync(null, ct);

    public async Task<int> ReconcilePendingAsync(string? provider, CancellationToken ct = default)
    {
        DateTime day = DateTime.Now.AddHours(-24);
        DateTime recentFailure = DateTime.Now.AddHours(-2);
        List<int> ids = await _db.OnlinePayments.AsNoTracking()
            .Where(p => p.TransactionUuid != null && p.CreatedAt > day && (provider == null || p.Provider == provider) &&
                        (p.Status == OnlinePaymentStatus.Pending || p.Status == OnlinePaymentStatus.Processing ||
                         (p.Status == OnlinePaymentStatus.Failed && p.UpdatedAt > recentFailure)))
            .Select(p => p.Id)
            .ToListAsync(ct);

        int changed = 0;
        foreach (int id in ids)
        {
            OnlinePaymentStatus before = await _db.OnlinePayments.AsNoTracking().Where(p => p.Id == id).Select(p => p.Status).FirstAsync(ct);
            OnlinePayment op = await CheckAsync(id, ct);
            if (op.Status != before) changed++;
        }

        return changed;
    }

    // ------------------------------------------------------------------ Lecture

    public async Task<OnlinePaymentDto?> GetForClientAsync(int clientId, int id, bool refresh, CancellationToken ct = default)
    {
        OnlinePayment? op = await _db.OnlinePayments.FirstOrDefaultAsync(p => p.Id == id && p.ClientId == clientId, ct);
        if (op is null) return null;

        bool due = op.LastCheckedAt is null || DateTime.Now - op.LastCheckedAt > MinCheckInterval;
        if (refresh && due && op.Status is OnlinePaymentStatus.Pending or OnlinePaymentStatus.Processing)
        {
            await CheckAsync(id, ct);
        }

        return await GetDtoAsync(id, ct);
    }

    public async Task<OnlinePaymentDto?> GetDtoAsync(int id, CancellationToken ct = default)
    {
        OnlinePayment? op = await Query().FirstOrDefaultAsync(p => p.Id == id, ct);
        return op is null ? null : ToDto(op);
    }

    public async Task<IReadOnlyList<OnlinePaymentDto>> GetForOrderAsync(int orderId, CancellationToken ct = default) =>
        (await Query().Where(p => p.OrderId == orderId).OrderByDescending(p => p.CreatedAt).ToListAsync(ct))
            .Select(ToDto).ToList();

    public async Task<PagedResult<OnlinePaymentDto>> GetAsync(
        OnlinePaymentStatus? status, int page = 1, int pageSize = 50, CancellationToken ct = default)
    {
        IQueryable<OnlinePayment> query = Query();
        if (status.HasValue) query = query.Where(p => p.Status == status.Value);

        int total = await query.CountAsync(ct);
        List<OnlinePayment> items = await query
            .OrderByDescending(p => p.CreatedAt)
            .Skip((Math.Max(1, page) - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);
        return new PagedResult<OnlinePaymentDto>(items.Select(ToDto).ToList(), total, page, pageSize);
    }

    private IQueryable<OnlinePayment> Query() => _db.OnlinePayments.AsNoTracking()
        .Include(p => p.Order)
        .Include(p => p.Client);

    private static OnlinePaymentDto ToDto(OnlinePayment p) => new(
        p.Id, p.OrderId, p.Order?.TicketNumber ?? string.Empty, p.ClientId, p.Client?.FullName ?? string.Empty,
        p.Amount, p.InvoiceId, p.TransactionUuid, p.Status, p.Status.Label(), p.PayUrl, p.Method, p.FailureReason,
        p.PaymentId, p.CreatedAt, p.UpdatedAt, p.CompletedAt,
        p.Status is not (OnlinePaymentStatus.Pending or OnlinePaymentStatus.Processing),
        p.Provider, PaymentProviders.Label(p.Provider),
        PaymentProviders.RequiresManualConfirmation(p.Provider) &&
        p.Status is OnlinePaymentStatus.Pending or OnlinePaymentStatus.Processing);

    // ------------------------------------------------------------------ Utilitaires

    /// <summary>« 690000001 », « +237 690 00 00 01 » → « +237 6XX XX XX XX » ; <c>null</c> si ce n'est pas un numéro camerounais.</summary>
    public static string? FormatPhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone)) return null;
        string digits = new(phone.Where(char.IsDigit).ToArray());
        if (digits.StartsWith("00237", StringComparison.Ordinal)) digits = digits[2..];
        if (digits.StartsWith("237", StringComparison.Ordinal) && digits.Length == 12) digits = digits[3..];
        if (digits.Length != 9 || digits[0] != '6') return null;
        return string.Create(CultureInfo.InvariantCulture,
            $"+237 {digits[0]}{digits[1]}{digits[2]} {digits[3]}{digits[4]} {digits[5]}{digits[6]} {digits[7]}{digits[8]}");
    }

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];
}
