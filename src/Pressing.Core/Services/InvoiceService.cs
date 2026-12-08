using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Pressing.Core.Data;
using Pressing.Core.Entities;
using Pressing.Core.Security;

namespace Pressing.Core.Services;

/// <summary>Identité fiscale du pressing et règles de facturation (paramètres « Facturation »).</summary>
public sealed record LegalIdentity(decimal VatRate, string TaxId, string TradeRegister, string Prefix, string Mentions)
{
    public bool SubjectToVat => VatRate > 0;
}

/// <summary>Ventilation hors taxes / TVA d'un montant TTC (les tarifs du pressing sont affichés TTC).</summary>
public readonly record struct VatBreakdown(decimal Ttc, decimal Ht, decimal Vat, decimal Rate)
{
    /// <summary>HT arrondi au franc ; la TVA est la différence, pour que HT + TVA = TTC exactement.</summary>
    public static VatBreakdown FromTtc(decimal ttc, decimal rate)
    {
        if (rate <= 0) return new VatBreakdown(ttc, ttc, 0, 0);
        decimal ht = Math.Round(ttc / (1 + rate / 100m), 0, MidpointRounding.AwayFromZero);
        return new VatBreakdown(ttc, ht, ttc - ht, rate);
    }
}

/// <summary>
/// Factures normalisées des commandes : numérotation continue par année (préfixe-AAAA-NNNNNN, sans trou ni
/// réutilisation), attribuée à la première émission puis figée ; TVA et mentions légales tirées des paramètres.
/// </summary>
public sealed class InvoiceService
{
    private readonly PressingDbContext _db;
    private readonly SettingsService _settings;
    private readonly AuditService _audit;
    private readonly TimeProvider _time;

    public InvoiceService(PressingDbContext db, SettingsService settings, AuditService audit, TimeProvider? time = null)
    {
        _db = db;
        _settings = settings;
        _audit = audit;
        _time = time ?? TimeProvider.System;
    }

    public async Task<LegalIdentity> GetLegalIdentityAsync(CancellationToken ct = default)
    {
        string rate = await _settings.GetAsync(SettingsKeys.InvoiceVatRate, "0", ct);
        decimal vat = decimal.TryParse(rate.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal r) ? r : 0;
        return new LegalIdentity(
            vat,
            await _settings.GetAsync(SettingsKeys.InvoiceTaxId, string.Empty, ct),
            await _settings.GetAsync(SettingsKeys.InvoiceTradeRegister, string.Empty, ct),
            await _settings.GetAsync(SettingsKeys.InvoicePrefix, "F", ct),
            await _settings.GetAsync(SettingsKeys.InvoiceLegalMentions, string.Empty, ct));
    }

    /// <summary>
    /// Attribue le numéro de facture de la commande s'il n'en a pas encore (une commande annulée n'est jamais facturée).
    /// Le rang suit le plus grand numéro déjà émis pour ce préfixe et cette année.
    /// </summary>
    public async Task<string> EnsureNumberAsync(int orderId, CurrentUser user, CancellationToken ct = default)
    {
        Order order = await _db.Orders.FirstOrDefaultAsync(o => o.Id == orderId, ct)
            ?? throw new KeyNotFoundException("Commande introuvable.");
        if (order.InvoiceNumber is not null) return order.InvoiceNumber;
        if (order.Status == OrderStatus.Cancelled)
            throw new InvalidOperationException("Une commande annulée ne peut pas être facturée.");

        LegalIdentity legal = await GetLegalIdentityAsync(ct);
        DateTime now = _time.GetLocalNow().DateTime;
        string stem = $"{legal.Prefix}-{now:yyyy}-";

        await using var transaction = await _db.Database.BeginTransactionAsync(ct);
        List<string> issued = await _db.Orders.AsNoTracking()
            .Where(o => o.InvoiceNumber != null && o.InvoiceNumber.StartsWith(stem))
            .Select(o => o.InvoiceNumber!)
            .ToListAsync(ct);
        int next = issued.Select(n => int.TryParse(n[stem.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out int v) ? v : 0)
            .DefaultIfEmpty(0).Max() + 1;

        order.InvoiceNumber = stem + next.ToString("000000", CultureInfo.InvariantCulture);
        order.InvoicedAt = now;
        await _db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        await _audit.LogAsync(user, "invoice-issue", nameof(Order), order.Id.ToString(),
            $"Facture {order.InvoiceNumber} émise pour la commande {order.TicketNumber}", ct: ct);
        return order.InvoiceNumber;
    }

    /// <summary>Compte entreprise de la commande (destinataire de la facture), s'il y en a un.</summary>
    public Task<CorporateAccount?> AccountOfAsync(Order order, CancellationToken ct = default) =>
        order.CorporateAccountId is int id
            ? _db.CorporateAccounts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id, ct)
            : Task.FromResult<CorporateAccount?>(null);
}
