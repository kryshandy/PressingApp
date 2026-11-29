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
            Providers = ParseProviders(),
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
            SasPay = new SasPayOptions
            {
                Environment = EnvOr("SASPAY_ENVIRONMENT", "sandbox").ToLowerInvariant(),
                ApiKey = EnvOr("SASPAY_API_KEY", string.Empty),
                WebhookSecret = EnvOr("SASPAY_WEBHOOK_SECRET", string.Empty),
                Country = EnvOr("SASPAY_COUNTRY", "CM").ToUpperInvariant(),
                Currency = EnvOr("SASPAY_CURRENCY", "XAF").ToUpperInvariant(),
                PaymentLinkUrl = EnvOr("SASPAY_PAYMENT_LINK_URL", string.Empty),
                FallbackEmail = EnvOr("SASPAY_FALLBACK_EMAIL", string.Empty),
                PublicWebhookUrl = EnvOr("PRESSING_PUBLIC_WEBHOOK_URL", string.Empty)
            },
            PublicWebhookUrl = EnvOr("PRESSING_PUBLIC_WEBHOOK_URL", string.Empty)
        };

        // Garde-fou : clé de test refusée en production (le serveur ne démarre pas), environnement inconnu refusé.
        if (options.Providers.Any(p => p is PaymentProviders.SasPay or PaymentProviders.SasPayLink)) options.SasPay.Validate();

        services.AddSingleton(options);
        services.AddSingleton<SimulatedPaymentGateway>();
        services.AddHostedService<OnlinePaymentStartupLog>();

        // Une passerelle par fournisseur actif ; en mode « fournisseurs simulés », la simulation remplace tous les fournisseurs.
        foreach (string provider in options.ActiveProviders)
        {
            bool real = !options.SimulateMissing && options.HasRealCredentials(provider);
            switch (provider)
            {
                case PaymentProviders.CamerPay when real:
                    services.AddHttpClient<CamerPayGateway>(c => c.Timeout = TimeSpan.FromSeconds(25));
                    services.AddTransient<IPaymentGateway>(sp => sp.GetRequiredService<CamerPayGateway>());
                    break;
                case PaymentProviders.SasPay when real:
                    services.AddHttpClient<SasPayGateway>(c => c.Timeout = TimeSpan.FromSeconds(25));
                    services.AddTransient<IPaymentGateway>(sp => sp.GetRequiredService<SasPayGateway>());
                    break;
                case PaymentProviders.SasPayLink when real:
                    break; // pas de passerelle : confirmation manuelle par le personnel
                case PaymentProviders.Simulated:
                    services.AddSingleton<IPaymentGateway>(sp => sp.GetRequiredService<SimulatedPaymentGateway>());
                    break;
                default:
                    string name = provider;
                    services.AddSingleton<IPaymentGateway>(sp =>
                        new SimulatedPaymentGateway(sp.GetRequiredService<OnlinePaymentOptions>(), name));
                    break;
            }
        }

        services.AddScoped<OnlinePaymentService>();
        services.AddSingleton<PayLinkBuilder>();
        services.AddScoped<PayLinkService>();
        if (options.ReconcileEnabled)
        {
            services.AddHostedService<OnlinePaymentReconcileService>();
        }

        return services;
    }

    /// <summary>PAYMENT_PROVIDERS (liste séparée par des virgules) ; à défaut, PAYMENT_PROVIDER seul (comportement historique).</summary>
    private static IReadOnlyList<string> ParseProviders()
    {
        string raw = EnvOr("PAYMENT_PROVIDERS", EnvOr("PAYMENT_PROVIDER", "simulated"));
        List<string> list = raw.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(p => p.ToLowerInvariant())
            .Where(PaymentProviders.IsKnown)
            .Distinct()
            .ToList();
        return list.Count == 0 ? [PaymentProviders.Simulated] : list;
    }

    private static string EnvOr(string name, string fallback)
    {
        string? value = Environment.GetEnvironmentVariable(name);
        return string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
    }
}
