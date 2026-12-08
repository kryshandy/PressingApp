using System.Globalization;
using System.Net;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Pressing.Core.Data;
using Pressing.Core.Dtos;
using Pressing.Core.Email;
using Pressing.Core.Entities;

namespace Pressing.Core.Services;

/// <summary>
/// Rapport de fin de journée pour le gérant absent du comptoir : calcul des chiffres du jour, mise en forme e-mail
/// (lisible sur téléphone) et envoi, automatique une fois par jour à l'heure choisie ou immédiat à la demande.
/// </summary>
public sealed class DailyReportService
{
    /// <summary>Date du dernier envoi automatique (clé interne, hors écran Paramètres).</summary>
    public const string LastSentKey = "DailyReport.LastSent";

    private static readonly CultureInfo French = CultureInfo.GetCultureInfo("fr-FR");

    private readonly PressingDbContext _db;
    private readonly SettingsService _settings;
    private readonly EmailService _email;
    private readonly StockService _stock;
    private readonly TimeProvider _time;

    public DailyReportService(PressingDbContext db, SettingsService settings, EmailService email, StockService stock, TimeProvider? time = null)
    {
        _db = db;
        _settings = settings;
        _email = email;
        _stock = stock;
        _time = time ?? TimeProvider.System;
    }

    public async Task<DailyReportDto> BuildAsync(DateTime? date = null, CancellationToken ct = default)
    {
        DateTime day = (date ?? _time.GetLocalNow().DateTime).Date;
        DateTime next = day.AddDays(1);

        var payments = await _db.Payments.AsNoTracking()
            .Where(p => p.PaidAt >= day && p.PaidAt < next)
            .Select(p => new { p.Amount, p.Type, p.Method })
            .ToListAsync(ct);
        decimal refunds = payments.Where(p => p.Type == PaymentType.Refund).Sum(p => p.Amount);
        List<DailyMethodDto> byMethod = payments
            .GroupBy(p => p.Method)
            .Select(g => new DailyMethodDto(g.Key.Label(), g.Sum(p => p.Type == PaymentType.Refund ? -p.Amount : p.Amount)))
            .Where(m => m.Amount != 0)
            .OrderByDescending(m => m.Amount)
            .ToList();

        var orders = await _db.Orders.AsNoTracking()
            .Where(o => o.CreatedAt >= day && o.CreatedAt < next && o.Status != OrderStatus.Cancelled)
            .Select(o => new { o.Total, Items = o.Items.Sum(i => i.Quantity) })
            .ToListAsync(ct);

        var open = await _db.Orders.AsNoTracking()
            .Where(o => o.Status != OrderStatus.Cancelled && o.Status != OrderStatus.Completed)
            .Select(o => new { o.Status, o.DueDate })
            .ToListAsync(ct);
        var balances = await _db.Orders.AsNoTracking()
            .Where(o => o.Status != OrderStatus.Cancelled)
            .Select(o => new { o.Total, o.PaidAmount })
            .ToListAsync(ct);
        decimal outstanding = balances.Sum(o => Math.Max(0, o.Total - o.PaidAmount));

        decimal expenses = (await _db.Expenses.AsNoTracking()
            .Where(e => e.Date >= day && e.Date < next)
            .Select(e => e.Amount)
            .ToListAsync(ct)).Sum();

        IReadOnlyList<StockItemDto> stock = await _stock.ListAsync(false, ct);
        var deliveries = await _db.DeliveryMissions.AsNoTracking()
            .Where(m => m.ScheduledDate >= day && m.ScheduledDate < next)
            .Select(m => m.Status)
            .ToListAsync(ct);

        return new DailyReportDto(
            day,
            await _settings.GetAsync(SettingsKeys.ShopName, "Pressing", ct),
            payments.Sum(p => p.Type == PaymentType.Refund ? -p.Amount : p.Amount),
            refunds,
            byMethod,
            orders.Count,
            orders.Sum(o => o.Items),
            orders.Sum(o => o.Total),
            await _db.Pickups.CountAsync(p => p.PickedUpAt >= day && p.PickedUpAt < next, ct),
            open.Count(o => o.Status is OrderStatus.Ready or OrderStatus.PartiallyPickedUp),
            open.Count(o => o.DueDate.Date < day),
            outstanding,
            expenses,
            stock.Where(s => s.IsLow).Select(s => $"{s.Name} ({s.Quantity.ToString("0.##", French)} {s.Unit})").ToList(),
            await _db.Complaints.CountAsync(c => c.CreatedAt >= day && c.CreatedAt < next, ct),
            deliveries.Count(s => s == DeliveryStatus.Done),
            deliveries.Count(s => s == DeliveryStatus.Failed));
    }

    /// <summary>Destinataires des paramètres (adresses valides uniquement).</summary>
    public async Task<IReadOnlyList<string>> RecipientsAsync(CancellationToken ct = default) =>
        (await _settings.GetAsync(SettingsKeys.DailyReportRecipients, string.Empty, ct))
        .Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Where(e => System.Net.Mail.MailAddress.TryCreate(e, out _))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .Take(5)
        .ToList();

    /// <summary>Met le rapport en file d'envoi pour chaque destinataire.</summary>
    public async Task<SendDailyReportResponse> SendAsync(DateTime? date, string? to, CancellationToken ct = default)
    {
        IReadOnlyList<string> recipients;
        if (!string.IsNullOrWhiteSpace(to))
        {
            if (!System.Net.Mail.MailAddress.TryCreate(to.Trim(), out _)) throw new ArgumentException("Adresse e-mail du destinataire invalide.");
            recipients = [to.Trim()];
        }
        else
        {
            recipients = await RecipientsAsync(ct);
        }

        if (recipients.Count == 0)
            throw new InvalidOperationException("Aucun destinataire : renseignez les adresses du rapport du soir dans les Paramètres.");

        DailyReportDto report = await BuildAsync(date, ct);
        string subject = $"{report.ShopName} · bilan du {report.Date.ToString("dddd d MMMM", French)} : {Money(report.NetRevenue)}";
        string html = RenderHtml(report);
        foreach (string recipient in recipients)
            await _email.QueueRawAsync(recipient, null, subject, html, RenderText(report), ct: ct, template: "daily-report");
        return new SendDailyReportResponse(report.Date, recipients);
    }

    /// <summary>
    /// Envoi automatique : une seule fois par jour, à partir de l'heure choisie, si le rapport est activé et qu'il y a
    /// des destinataires. Renvoie vrai si le rapport vient d'être mis en file d'envoi.
    /// </summary>
    public async Task<bool> SendIfDueAsync(CancellationToken ct = default)
    {
        if (!await _settings.GetBoolAsync(SettingsKeys.DailyReportEnabled, false, ct)) return false;
        DateTime now = _time.GetLocalNow().DateTime;
        if (now.Hour < await _settings.GetIntAsync(SettingsKeys.DailyReportHour, 20, ct)) return false;
        string today = now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        AppSetting? last = await _db.AppSettings.FirstOrDefaultAsync(s => s.Key == LastSentKey, ct);
        if (last?.Value == today) return false;
        if ((await RecipientsAsync(ct)).Count == 0) return false;

        await SendAsync(now.Date, null, ct);
        if (last is null) _db.AppSettings.Add(new AppSetting { Key = LastSentKey, Value = today, UpdatedAt = now });
        else
        {
            last.Value = today;
            last.UpdatedAt = now;
        }

        await _db.SaveChangesAsync(ct);
        return true;
    }

    private static string Money(decimal value) => value.ToString("N0", French) + " FCFA";

    public static string RenderText(DailyReportDto r)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"{r.ShopName} : bilan du {r.Date.ToString("dddd d MMMM yyyy", French)}");
        sb.AppendLine($"Recette nette : {Money(r.NetRevenue)}");
        foreach (DailyMethodDto m in r.ByMethod) sb.AppendLine($"  {m.Method} : {Money(m.Amount)}");
        sb.AppendLine($"Dépôts : {r.Orders} ({r.Items} articles, {Money(r.Sales)})");
        sb.AppendLine($"Retraits : {r.Pickups} · prêtes à retirer : {r.ReadyWaiting} · en retard : {r.OverdueOrders}");
        sb.AppendLine($"Impayés : {Money(r.Outstanding)} · dépenses du jour : {Money(r.Expenses)}");
        if (r.LowStock.Count > 0) sb.AppendLine("Stock à racheter : " + string.Join(", ", r.LowStock));
        if (r.NewComplaints > 0) sb.AppendLine($"Nouvelles réclamations : {r.NewComplaints}");
        if (r.DeliveriesDone + r.DeliveriesFailed > 0) sb.AppendLine($"Livraisons : {r.DeliveriesDone} faites, {r.DeliveriesFailed} échouées");
        return sb.ToString();
    }

    public static string RenderHtml(DailyReportDto r)
    {
        static string E(string s) => WebUtility.HtmlEncode(s);
        string Row(string label, string value, bool alert = false) =>
            $"<tr><td style='padding:6px 0;color:#475569'>{E(label)}</td><td style='padding:6px 0;text-align:right;font-weight:600;{(alert ? "color:#b91c1c" : string.Empty)}'>{E(value)}</td></tr>";

        var sb = new StringBuilder();
        sb.Append("<div style='font-family:Segoe UI,Arial,sans-serif;max-width:520px;margin:auto;color:#0f172a'>");
        sb.Append($"<h2 style='margin:0 0 4px'>{E(r.ShopName)}</h2>");
        sb.Append($"<p style='margin:0 0 16px;color:#64748b'>Bilan du {E(r.Date.ToString("dddd d MMMM yyyy", French))}</p>");
        sb.Append($"<p style='font-size:28px;font-weight:700;margin:0'>{E(Money(r.NetRevenue))}</p>");
        sb.Append("<p style='margin:0 0 16px;color:#64748b'>recette nette encaissée</p>");
        sb.Append("<table style='width:100%;border-collapse:collapse'>");
        foreach (DailyMethodDto m in r.ByMethod) sb.Append(Row(m.Method, Money(m.Amount)));
        if (r.Refunds > 0) sb.Append(Row("Remboursements", Money(-r.Refunds)));
        sb.Append(Row("Dépôts du jour", $"{r.Orders} ({r.Items} articles)"));
        sb.Append(Row("Montant des dépôts", Money(r.Sales)));
        sb.Append(Row("Retraits", r.Pickups.ToString(French)));
        sb.Append(Row("Commandes prêtes à retirer", r.ReadyWaiting.ToString(French)));
        sb.Append(Row("Commandes en retard", r.OverdueOrders.ToString(French), r.OverdueOrders > 0));
        sb.Append(Row("Impayés (total)", Money(r.Outstanding), r.Outstanding > 0));
        sb.Append(Row("Dépenses du jour", Money(r.Expenses)));
        if (r.NewComplaints > 0) sb.Append(Row("Nouvelles réclamations", r.NewComplaints.ToString(French), true));
        if (r.DeliveriesDone + r.DeliveriesFailed > 0)
            sb.Append(Row("Livraisons faites / échouées", $"{r.DeliveriesDone} / {r.DeliveriesFailed}", r.DeliveriesFailed > 0));
        sb.Append("</table>");
        if (r.LowStock.Count > 0)
            sb.Append($"<p style='margin-top:16px;color:#b45309'><b>Stock à racheter :</b> {E(string.Join(", ", r.LowStock))}</p>");
        sb.Append("<p style='margin-top:24px;font-size:12px;color:#94a3b8'>Rapport automatique · réglages dans Paramètres → Commandes.</p></div>");
        return sb.ToString();
    }
}
