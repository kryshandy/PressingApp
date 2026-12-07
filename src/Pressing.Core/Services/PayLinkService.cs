using Microsoft.EntityFrameworkCore;
using Pressing.Core.Data;
using Pressing.Core.Dtos;
using Pressing.Core.Entities;
using Pressing.Core.Options;
using Pressing.Core.Security;

namespace Pressing.Core.Services;

/// <summary>Construit l'adresse stable « /payer/{jeton} » du QR « Scannez pour payer le solde » (reçu PDF, site, Desktop).</summary>
public class PayLinkBuilder
{
    private readonly TokenService _tokens;
    private readonly OnlinePaymentOptions _options;

    public PayLinkBuilder(TokenService tokens, OnlinePaymentOptions options)
    {
        _tokens = tokens;
        _options = options;
    }

    /// <summary>Adresse du site pour payer le solde ; <c>null</c> si rien à payer, commande annulée ou paiement en ligne inactif.</summary>
    public string? BuildUrl(Order order)
    {
        if (!_options.IsEnabled || order.Status == OrderStatus.Cancelled) return null;
        if (order.Total - order.PaidAmount <= 0.005m) return null;
        return $"{_options.WebUrl.TrimEnd('/')}/payer/{_tokens.CreatePayToken(order.Id, order.ClientId)}";
    }
}

/// <summary>
/// Paiement du solde par jeton « pay » (QR du reçu ou du site) : le jeton désigne une commande ; il ne sert qu'à lire le
/// solde et à démarrer/suivre un paiement de cette commande. Toute autre commande, ou un autre type de jeton, est refusé.
/// </summary>
public class PayLinkService
{
    private const string InvalidLink = "Ce lien de paiement est invalide ou a expiré. Demandez un nouveau reçu au pressing.";

    private readonly PressingDbContext _db;
    private readonly TokenService _tokens;
    private readonly OnlinePaymentService _payments;
    private readonly OnlinePaymentOptions _options;
    private readonly SettingsService _settings;

    public PayLinkService(PressingDbContext db, TokenService tokens, OnlinePaymentService payments,
        OnlinePaymentOptions options, SettingsService settings)
    {
        _db = db;
        _tokens = tokens;
        _payments = payments;
        _options = options;
        _settings = settings;
    }

    private async Task<Order> FindOrderAsync(string? token, CancellationToken ct)
    {
        (int OrderId, int ClientId)? ids = _tokens.ReadPayToken(token);
        if (ids is null) throw new InvalidOperationException(InvalidLink);
        Order? order = await _db.Orders.AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == ids.Value.OrderId && o.ClientId == ids.Value.ClientId, ct);
        return order ?? throw new InvalidOperationException(InvalidLink);
    }

    public async Task<PayLinkInfoDto> GetInfoAsync(string? token, CancellationToken ct = default)
    {
        Order order = await FindOrderAsync(token, ct);
        decimal balance = Math.Max(0, order.Total - order.PaidAmount);
        string currency = (await _settings.GetShopInfoAsync(ct)).Currency;
        string? message = null;
        if (order.Status == OrderStatus.Cancelled) message = "Cette commande est annulée : elle ne peut pas être payée.";
        else if (balance <= 0.005m) message = "Cette commande est déjà soldée. Merci !";
        else if (!_options.IsEnabled) message = "Le paiement en ligne n'est pas disponible pour le moment.";
        bool can = message is null;
        return new PayLinkInfoDto(order.TicketNumber, balance, currency, can, message, can ? _payments.GetConfig().Providers ?? [] : [], _payments.GetConfig().Simulated);
    }

    public async Task<(StartOnlinePaymentResponse Started, string Token)> StartAsync(
        string? token, string? provider, CancellationToken ct = default)
    {
        Order order = await FindOrderAsync(token, ct);
        StartOnlinePaymentResponse started = await _payments.StartAsync(order.ClientId, order.Id,
            new StartOnlinePaymentRequest(Provider: provider), ct,
            actor: new CurrentUser { ClientId = order.ClientId, Name = "Lien de paiement (QR)", Role = "Client" },
            returnUrlFor: id => $"{_options.WebUrl.TrimEnd('/')}/payer/retour/{id}?t={Uri.EscapeDataString(token!)}");
        return (started, token!);
    }

    public async Task<PayLinkPaymentDto?> GetPaymentAsync(string? token, int paymentId, CancellationToken ct = default)
    {
        Order order = await FindOrderAsync(token, ct);
        OnlinePayment? op = await _db.OnlinePayments.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == paymentId && p.OrderId == order.Id, ct);
        if (op is null) return null;

        OnlinePaymentDto? dto = await _payments.GetForClientAsync(order.ClientId, paymentId, refresh: true, ct);
        return dto is null
            ? null
            : new PayLinkPaymentDto(dto.Id, dto.TicketNumber, dto.Amount, dto.Status, dto.StatusLabel, dto.IsFinal,
                dto.Provider, dto.ProviderLabel, dto.NeedsManualConfirmation, dto.FailureReason,
                _payments.GetConfig().Simulated);
    }
}
