using Pressing.Core.Services;

namespace Pressing.Api.Infrastructure;

/// <summary>
/// Relit toutes les 2 minutes le statut des paiements en ligne en attente (moins de 24 h) : indispensable en local,
/// où le webhook de l'agrégateur ne peut pas joindre l'API.
/// </summary>
public sealed class OnlinePaymentReconcileService : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(2);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<OnlinePaymentReconcileService> _logger;

    public OnlinePaymentReconcileService(IServiceScopeFactory scopeFactory, ILogger<OnlinePaymentReconcileService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(20), stoppingToken);
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using IServiceScope scope = _scopeFactory.CreateScope();
                    var service = scope.ServiceProvider.GetRequiredService<OnlinePaymentService>();
                    int changed = await service.ReconcilePendingAsync(stoppingToken);
                    if (changed > 0) _logger.LogInformation("{Count} paiement(s) en ligne mis à jour.", changed);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Erreur pendant la réconciliation des paiements en ligne.");
                }

                await Task.Delay(Interval, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }
}
