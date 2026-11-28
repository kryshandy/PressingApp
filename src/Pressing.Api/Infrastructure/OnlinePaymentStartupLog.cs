using Pressing.Core.Options;

namespace Pressing.Api.Infrastructure;

/// <summary>Journalise au démarrage les fournisseurs de paiement actifs et l'environnement SasPay (jamais la clé).</summary>
public sealed class OnlinePaymentStartupLog : IHostedService
{
    private readonly OnlinePaymentOptions _options;
    private readonly ILogger<OnlinePaymentStartupLog> _logger;

    public OnlinePaymentStartupLog(OnlinePaymentOptions options, ILogger<OnlinePaymentStartupLog> logger)
    {
        _options = options;
        _logger = logger;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("Paiement en ligne : fournisseurs actifs « {Providers} ».",
            _options.ActiveProviders.Count == 0 ? "aucun" : string.Join(", ", _options.ActiveProviders));

        if (_options.Providers.Any(p => p is PaymentProviders.SasPay or PaymentProviders.SasPayLink))
        {
            _logger.LogInformation("SasPay : environnement {Environment}.", _options.SasPay.EnvironmentLabel);
            if (_options.SasPay.IsProduction)
                _logger.LogWarning("SasPay : PRODUCTION, les paiements sont réels (adresse de l'API : {Url}).", _options.SasPay.BaseUrl);
            if (_options.ActiveProviders.Contains(PaymentProviders.SasPay))
            {
                _logger.LogInformation("SasPay : adresse du webhook à déclarer dans le tableau de bord : {Url}", _options.SasPayWebhookUrl);
                if (string.IsNullOrWhiteSpace(_options.SasPay.WebhookSecret))
                    _logger.LogWarning("SasPay : SASPAY_WEBHOOK_SECRET est vide, le webhook sera refusé (503) ; la relecture du statut reste active.");
            }
        }

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
