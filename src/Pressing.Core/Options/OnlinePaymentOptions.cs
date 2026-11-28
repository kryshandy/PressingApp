namespace Pressing.Core.Options;

/// <summary>Configuration du paiement en ligne (variables PAYMENT_PROVIDER et CAMERPAY_* du fichier .env).</summary>
public sealed class OnlinePaymentOptions
{
    /// <summary>simulated (défaut) | camerpay.</summary>
    public string Provider { get; set; } = "simulated";

    public string BaseUrl { get; set; } = "https://camerpay.biz/api";

    /// <summary>Adresse de l'API, avec « /api » même si CAMERPAY_BASE_URL ne donne que l'hôte (https://camerpay.biz).</summary>
    public string ApiBaseUrl
    {
        get
        {
            string url = BaseUrl.Trim().TrimEnd('/');
            return url.EndsWith("/api", StringComparison.OrdinalIgnoreCase) ? url : url + "/api";
        }
    }

    public string ApiToken { get; set; } = string.Empty;

    public string WebhookSecret { get; set; } = string.Empty;

    public string Currency { get; set; } = "XAF";

    /// <summary>
    /// Préfixe facultatif des identifiants de facture (CAMERPAY_INVOICE_PREFIX). CamerPay rejoue la transaction existante
    /// pour un même identifiant : à utiliser quand plusieurs installations ou bases jetables partagent un compte marchand.
    /// </summary>
    public string InvoicePrefix { get; set; } = string.Empty;

    public bool ReconcileEnabled { get; set; } = true;

    /// <summary>Autorise la passerelle simulée (développement, tests, démonstration) : jamais en production par défaut.</summary>
    public bool SimulationEnabled { get; set; }

    /// <summary>Adresse publique du site (adresse de retour envoyée à l'agrégateur).</summary>
    public string WebUrl { get; set; } = "http://localhost:5181";

    /// <summary>Adresse publique de l'API (adresse du webhook envoyée à l'agrégateur).</summary>
    public string PublicApiUrl { get; set; } = "http://localhost:5180";

    /// <summary>
    /// Adresse publique de secours des webhooks (PRESSING_PUBLIC_WEBHOOK_URL), par exemple l'adresse https d'un tunnel ngrok
    /// démarrée par le Desktop. Si elle est renseignée, elle remplace <see cref="PublicApiUrl"/> pour toute URL de webhook.
    /// </summary>
    public string PublicWebhookUrl { get; set; } = string.Empty;

    /// <summary>Base des adresses de webhook : PRESSING_PUBLIC_WEBHOOK_URL si définie, sinon PRESSING_PUBLIC_API_URL.</summary>
    public string WebhookBaseUrl => string.IsNullOrWhiteSpace(PublicWebhookUrl) ? PublicApiUrl : PublicWebhookUrl;

    public bool IsCamerPay => Provider.Equals("camerpay", StringComparison.OrdinalIgnoreCase);

    /// <summary>Vrai si le client peut payer en ligne : CamerPay avec jeton, ou simulation explicitement autorisée.</summary>
    public bool IsEnabled => IsCamerPay ? !string.IsNullOrWhiteSpace(ApiToken) : SimulationEnabled;

    public string ReturnUrl(int onlinePaymentId) => $"{WebUrl.TrimEnd('/')}/compte/paiements/{onlinePaymentId}/retour";

    public string CallbackUrl => Hosting.WebhookRoutes.Combine(WebhookBaseUrl, Hosting.WebhookRoutes.CamerPay);
}
