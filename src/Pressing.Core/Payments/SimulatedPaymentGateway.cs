using System.Collections.Concurrent;
using Pressing.Core.Options;

namespace Pressing.Core.Payments;

/// <summary>
/// Passerelle de démonstration, de test et de CI : aucun appel réseau. Sans consigne, la transaction est « completed »
/// dès la première relecture ; <see cref="Force"/> impose un autre résultat (tests). Inutilisable si
/// <see cref="OnlinePaymentOptions.SimulationEnabled"/> est faux.
/// </summary>
public sealed class SimulatedPaymentGateway : IPaymentGateway
{
    private readonly OnlinePaymentOptions _options;
    private readonly ConcurrentDictionary<string, Tx> _transactions = new();

    private readonly string _provider;

    /// <param name="provider">Nom du fournisseur imité (simulated, ou camerpay/saspay en mode « fournisseurs simulés »).</param>
    public SimulatedPaymentGateway(OnlinePaymentOptions options, string provider = PaymentProviders.Simulated)
    {
        _options = options;
        _provider = provider;
    }

    private sealed record Tx(decimal Amount, string Status, string? Method, string? Reason, decimal? PaidAmount);

    public string Provider => _provider;

    /// <summary>Statut imposé à la prochaine relecture de la transaction (pending, failed, completed…).</summary>
    public void Force(string transactionUuid, string status, string? reason = null, decimal? paidAmount = null)
    {
        if (_transactions.TryGetValue(transactionUuid, out Tx? tx))
        {
            _transactions[transactionUuid] = tx with { Status = status, Reason = reason, PaidAmount = paidAmount };
        }
    }

    /// <summary>Statut des nouvelles transactions (défaut : completed).</summary>
    public string DefaultStatus { get; set; } = "completed";

    public Task<GatewayInitiateResult> InitiateAsync(GatewayInitiateRequest request, CancellationToken ct = default)
    {
        if (!_options.SimulationEnabled)
        {
            return Task.FromResult(GatewayInitiateResult.Fail(
                "Le paiement en ligne n'est pas configuré sur ce serveur."));
        }

        string uuid = Guid.NewGuid().ToString();
        _transactions[uuid] = new Tx(request.Amount, DefaultStatus, request.Method, null, null);
        // Pas de page de paiement : on renvoie directement vers la page de retour du site.
        return Task.FromResult(new GatewayInitiateResult(true, uuid, "pending", request.ReturnUrl, null));
    }

    public Task<GatewayStatusResult> GetStatusAsync(string transactionUuid, CancellationToken ct = default)
    {
        if (!_transactions.TryGetValue(transactionUuid, out Tx? tx))
        {
            return Task.FromResult(new GatewayStatusResult(true, false, "pending", null, null, null, null, null));
        }

        bool completed = tx.Status == "completed";
        return Task.FromResult(new GatewayStatusResult(
            true, true, tx.Status, tx.PaidAmount ?? tx.Amount, tx.Method ?? "simulated",
            completed ? DateTime.Now : null, tx.Reason, null));
    }
}
