namespace Pressing.Core.Options;

/// <summary>Configuration du paiement en ligne (variables PAYMENT_PROVIDER et CAMERPAY_* du fichier .env).</summary>
public sealed class OnlinePaymentOptions
{
    /// <summary>Fournisseur par défaut (le premier de <see cref="Providers"/>) : simulated | camerpay | saspay | saspay-link.</summary>
    public string Provider
    {
        get => Providers.Count > 0 ? Providers[0] : PaymentProviders.Simulated;
        set => Providers = [value.Trim().ToLowerInvariant()];
    }

    /// <summary>
    /// Fournisseurs demandés (PAYMENT_PROVIDERS, ou PAYMENT_PROVIDER seul pour la compatibilité) :
    /// camerpay, saspay, saspay-link, simulated.
    /// </summary>
    public IReadOnlyList<string> Providers { get; set; } = [PaymentProviders.Simulated];

    /// <summary>Réglages SasPay (SASPAY_*).</summary>
    public SasPayOptions SasPay { get; set; } = new();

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

    /// <summary>CamerPay est demandé (même sans jeton : il n'est alors pas actif).</summary>
    public bool IsCamerPay => Providers.Contains(PaymentProviders.CamerPay);

    /// <summary>
    /// Mode « fournisseurs simulés » : la liste contient « simulated » ET d'autres fournisseurs, et la simulation est
    /// autorisée. Tous les fournisseurs listés sont alors remplacés par la passerelle simulée, même si des identifiants
    /// existent : aucun appel réseau réel (démonstration, E2E, autotest).
    /// </summary>
    public bool SimulateMissing => SimulationEnabled && Providers.Count > 1 && Providers.Contains(PaymentProviders.Simulated);

    /// <summary>Fournisseur relié à ses identifiants (vrai appel réseau, ou lien fixe).</summary>
    public bool HasRealCredentials(string provider) => provider switch
    {
        PaymentProviders.CamerPay => !string.IsNullOrWhiteSpace(ApiToken),
        PaymentProviders.SasPay => SasPay.HasKey,
        PaymentProviders.SasPayLink => SasPay.HasPaymentLink,
        _ => false
    };

    /// <summary>Fournisseurs proposés au client, dans l'ordre de la liste.</summary>
    public IReadOnlyList<string> ActiveProviders
    {
        get
        {
            var active = new List<string>();
            foreach (string p in Providers)
            {
                if (p == PaymentProviders.Simulated)
                {
                    if (SimulationEnabled && Providers.Count == 1) active.Add(p);
                }
                else if (PaymentProviders.IsKnown(p) && (SimulateMissing || HasRealCredentials(p)))
                {
                    active.Add(p);
                }
            }

            return active;
        }
    }

    public bool IsProviderActive(string? provider) =>
        !string.IsNullOrWhiteSpace(provider) && ActiveProviders.Contains(provider.Trim().ToLowerInvariant());

    /// <summary>Vrai si le client peut payer en ligne : au moins un fournisseur actif.</summary>
    public bool IsEnabled => ActiveProviders.Count > 0;

    /// <summary>Adresse publique du webhook SasPay, à déclarer dans le tableau de bord SasPay.</summary>
    public string SasPayWebhookUrl =>
        $"{(string.IsNullOrWhiteSpace(SasPay.PublicWebhookUrl) ? WebhookBaseUrl : SasPay.PublicWebhookUrl).TrimEnd('/')}/api/public/payments/saspay/webhook";

    public string ReturnUrl(int onlinePaymentId) => $"{WebUrl.TrimEnd('/')}/compte/paiements/{onlinePaymentId}/retour";

    public string CallbackUrl => Hosting.WebhookRoutes.Combine(WebhookBaseUrl, Hosting.WebhookRoutes.CamerPay);
}
