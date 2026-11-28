namespace Pressing.Core.Options;

/// <summary>Identifiants des fournisseurs de paiement en ligne.</summary>
public static class PaymentProviders
{
    public const string Simulated = "simulated";
    public const string CamerPay = "camerpay";
    public const string SasPay = "saspay";
    public const string SasPayLink = "saspay-link";

    public static bool IsKnown(string provider) => provider is Simulated or CamerPay or SasPay or SasPayLink;

    /// <summary>Libellé court (liste de choix, carte Desktop).</summary>
    public static string Label(string? provider) => provider?.ToLowerInvariant() switch
    {
        CamerPay => "CamerPay",
        SasPay => "SasPay",
        SasPayLink => "Lien SasPay",
        Simulated => "Simulation",
        null or "" => "",
        var other => other
    };

    /// <summary>Description affichée sous le choix du fournisseur.</summary>
    public static string Description(string provider) => provider switch
    {
        CamerPay => "Orange Money ou MTN MoMo",
        SasPay => "Mobile Money ou carte bancaire",
        SasPayLink => "Lien de paiement SasPay : vous saisissez vous-même le montant",
        _ => "Paiement de démonstration"
    };

    /// <summary>Le fournisseur ne prévient pas l'application : le personnel confirme le paiement reçu.</summary>
    public static bool RequiresManualConfirmation(string? provider) => provider == SasPayLink;
}

/// <summary>Réglages SasPay (SASPAY_*). L'URL de base est déduite de l'environnement, jamais du préfixe de la clé.</summary>
public sealed class SasPayOptions
{
    public const string SandboxBaseUrl = "https://sandbox-api.saspay.me/api/v1";
    public const string ProductionBaseUrl = "https://api.saspay.me/api/v1";

    /// <summary>sandbox (défaut) | production.</summary>
    public string Environment { get; set; } = "sandbox";

    public string ApiKey { get; set; } = string.Empty;

    public string WebhookSecret { get; set; } = string.Empty;

    /// <summary>Code ISO du pays présélectionné sur la page de paiement (CM).</summary>
    public string Country { get; set; } = "CM";

    public string Currency { get; set; } = "XAF";

    /// <summary>Lien de paiement fixe (https://link.saspay.me/xxxx), sans notification vers l'application.</summary>
    public string PaymentLinkUrl { get; set; } = string.Empty;

    /// <summary>Adresse e-mail de repli : SasPay exige un e-mail client, que certains clients du comptoir n'ont pas.</summary>
    public string FallbackEmail { get; set; } = string.Empty;

    /// <summary>Adresse publique du webhook (PRESSING_PUBLIC_WEBHOOK_URL, ex. adresse ngrok), sinon PRESSING_PUBLIC_API_URL.</summary>
    public string PublicWebhookUrl { get; set; } = string.Empty;

    public bool IsProduction => Environment.Equals("production", StringComparison.OrdinalIgnoreCase);

    public bool HasKey => !string.IsNullOrWhiteSpace(ApiKey);

    public bool HasPaymentLink => Uri.TryCreate(PaymentLinkUrl, UriKind.Absolute, out Uri? u) && u.Scheme == Uri.UriSchemeHttps;

    /// <summary>Déduite de SASPAY_ENVIRONMENT uniquement : sandbox-api.saspay.me ou api.saspay.me.</summary>
    public string BaseUrl => IsProduction ? ProductionBaseUrl : SandboxBaseUrl;

    /// <summary>Garde-fou : en production, une clé « sk_test_ » est refusée (le démarrage échoue).</summary>
    public void Validate()
    {
        if (!Environment.Equals("sandbox", StringComparison.OrdinalIgnoreCase) && !IsProduction)
            throw new InvalidOperationException("SASPAY_ENVIRONMENT doit valoir « sandbox » ou « production ».");

        if (IsProduction && ApiKey.TrimStart().StartsWith("sk_test_", StringComparison.Ordinal))
            throw new InvalidOperationException(
                "SasPay : l'environnement est « production » mais la clé SASPAY_API_KEY est une clé de test (sk_test_). Démarrage refusé.");
    }

    public string EnvironmentLabel => IsProduction ? "PRODUCTION" : "sandbox";
}
