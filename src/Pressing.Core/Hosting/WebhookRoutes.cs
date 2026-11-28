namespace Pressing.Core.Hosting;

/// <summary>Chemins des webhooks de paiement exposés par l'API ; l'adresse complète = adresse publique + chemin.</summary>
public static class WebhookRoutes
{
    public const string CamerPay = "/api/public/payments/camerpay/webhook";

    /// <summary>Route SasPay (ajoutée par le chantier SasPay) : seule l'adresse à déclarer est calculée ici.</summary>
    public const string SasPay = "/api/public/payments/saspay/webhook";

    public static string Combine(string baseUrl, string route) => baseUrl.TrimEnd('/') + route;
}
