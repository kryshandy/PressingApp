using Pressing.Core.Services;

namespace Pressing.Api.Infrastructure;

/// <summary>
/// Rapport de fin de journée : vérifie toutes les 10 minutes s'il est l'heure de l'envoyer (une fois par jour, si activé
/// dans les Paramètres). Une erreur est journalisée sans arrêter le serveur.
/// </summary>
public sealed class DailyReportBackgroundService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<DailyReportBackgroundService> _logger;

    public DailyReportBackgroundService(IServiceScopeFactory scopeFactory, ILogger<DailyReportBackgroundService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var reports = scope.ServiceProvider.GetRequiredService<DailyReportService>();
                if (await reports.SendIfDueAsync(stoppingToken))
                    _logger.LogInformation("Rapport de fin de journée mis en file d'envoi.");
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erreur pendant l'envoi du rapport de fin de journée.");
            }

            try
            {
                await Task.Delay(TimeSpan.FromMinutes(10), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }
}
