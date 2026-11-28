using Pressing.Core.Options;
using Pressing.Core.Payments;
using Pressing.Core.Services;

namespace Pressing.Api.Infrastructure;

public static class OnlinePaymentServiceCollectionExtensions
{
    /// <summary>
    /// Paiement en ligne : options (PAYMENT_PROVIDER, CAMERPAY_*, ONLINE_PAYMENT_RECONCILE_ENABLED), passerelle
    /// (CamerPay ou simulée), service métier et, sauf interrupteur, la tâche de réconciliation toutes les 2 minutes.
    /// </summary>
    public static IServiceCollection AddOnlinePayments(this IServiceCollection services, IWebHostEnvironment environment)
    {
        var options = new OnlinePaymentOptions
        {
            Provider = EnvOr("PAYMENT_PROVIDER", "simulated").ToLowerInvariant(),
            BaseUrl = EnvOr("CAMERPAY_BASE_URL", "https://camerpay.biz/api"),
            ApiToken = EnvOr("CAMERPAY_API_TOKEN", string.Empty),
            WebhookSecret = EnvOr("CAMERPAY_WEBHOOK_SECRET", string.Empty),
            Currency = EnvOr("CAMERPAY_CURRENCY", "XAF"),
            InvoicePrefix = EnvOr("CAMERPAY_INVOICE_PREFIX", string.Empty),
            ReconcileEnabled = !string.Equals(Environment.GetEnvironmentVariable("ONLINE_PAYMENT_RECONCILE_ENABLED"), "false", StringComparison.OrdinalIgnoreCase),
            // Simulation : développement, ou autorisation explicite (tests, démonstration). Jamais par défaut en production.
            SimulationEnabled = environment.IsDevelopment() ||
                string.Equals(Environment.GetEnvironmentVariable("PAYMENT_SIMULATION_ENABLED"), "true", StringComparison.OrdinalIgnoreCase),
            WebUrl = EnvOr("PRESSING_WEB_URL", "http://localhost:5181"),
            PublicApiUrl = EnvOr("PRESSING_PUBLIC_API_URL", "http://localhost:5180"),
            PublicWebhookUrl = EnvOr("PRESSING_PUBLIC_WEBHOOK_URL", string.Empty)
        };

        services.AddSingleton(options);
        services.AddSingleton<SimulatedPaymentGateway>();
        if (options.IsCamerPay)
        {
            services.AddHttpClient<CamerPayGateway>(c => c.Timeout = TimeSpan.FromSeconds(25));
            services.AddTransient<IPaymentGateway>(sp => sp.GetRequiredService<CamerPayGateway>());
        }
        else
        {
            services.AddSingleton<IPaymentGateway>(sp => sp.GetRequiredService<SimulatedPaymentGateway>());
        }

        services.AddScoped<OnlinePaymentService>();
        if (options.ReconcileEnabled)
        {
            services.AddHostedService<OnlinePaymentReconcileService>();
        }

        return services;
    }

    private static string EnvOr(string name, string fallback)
    {
        string? value = Environment.GetEnvironmentVariable(name);
        return string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
    }
}
