namespace Pressing.Core.Configuration;

/// <summary>Un réglage d'intégration modifiable depuis l'application (stocké dans le .env du serveur).</summary>
/// <param name="Key">Nom de la variable (.env).</param>
/// <param name="Group">Paiements, E-mails, WhatsApp, SMS ou Serveur.</param>
/// <param name="Label">Libellé affiché.</param>
/// <param name="Help">Aide affichée sous le champ.</param>
/// <param name="Secret">Jamais renvoyé par l'API : seul « renseigné / vide » est visible.</param>
/// <param name="Options">Valeurs permises (liste fermée) ; vide = texte libre.</param>
/// <param name="Multiple">Plusieurs valeurs de <paramref name="Options"/> séparées par des virgules.</param>
public sealed record IntegrationSetting(
    string Key, string Group, string Label, string Help, bool Secret = false,
    IReadOnlyList<string>? Options = null, bool Multiple = false);

/// <summary>
/// Réglages d'intégration (agrégateurs de paiement, e-mails, WhatsApp) qu'un administrateur peut modifier depuis le
/// Desktop sans ouvrir le .env. Liste fermée : aucune autre variable ne peut être écrite par l'API.
/// </summary>
public static class IntegrationCatalog
{
    public const string Payments = "Paiements";
    public const string Emails = "E-mails";
    public const string WhatsApp = "WhatsApp";
    public const string Sms = "SMS";
    public const string Server = "Serveur";

    public static readonly IReadOnlyList<IntegrationSetting> All =
    [
        new("PAYMENT_PROVIDERS", Payments, "Moyens de paiement en ligne",
            "Un ou plusieurs, dans l'ordre de préférence. simulated = démonstration (aucun argent réel).",
            Options: ["camerpay", "saspay", "saspay-link", "simulated"], Multiple: true),
        new("CAMERPAY_API_TOKEN", Payments, "CamerPay : jeton d'API", "Tableau de bord CamerPay → Clés d'API.", Secret: true),
        new("CAMERPAY_WEBHOOK_SECRET", Payments, "CamerPay : secret du webhook", "Sert à vérifier que les notifications viennent de CamerPay.", Secret: true),
        new("CAMERPAY_BASE_URL", Payments, "CamerPay : adresse de l'API", "https://camerpay.biz/api par défaut."),
        new("SASPAY_ENVIRONMENT", Payments, "SasPay : environnement", "sandbox pour les essais, production pour les vrais paiements.",
            Options: ["sandbox", "production"]),
        new("SASPAY_API_KEY", Payments, "SasPay : clé d'API", "Tableau de bord SasPay → Développeurs.", Secret: true),
        new("SASPAY_WEBHOOK_SECRET", Payments, "SasPay : secret du webhook", "Signature X-Webhook-Signature des notifications.", Secret: true),
        new("SASPAY_PAYMENT_LINK_URL", Payments, "SasPay : lien de paiement fixe", "Ex. https://link.saspay.me/… (moyen « saspay-link »)."),
        new("PRESSING_PUBLIC_API_URL", Payments, "Adresse publique de l'API",
            "Adresse https joignable depuis Internet, pour les webhooks (sinon : tunnel ngrok du mode serveur)."),

        new("EMAIL_PROVIDER", Emails, "Envoi des e-mails", "smtp = votre messagerie (mot de passe d'application) ; simulated = aucun envoi.",
            Options: ["smtp", "simulated", "resend", "auto"]),
        new("SMTP_HOST", Emails, "Serveur SMTP", "Ex. smtp.gmail.com, smtp.office365.com."),
        new("SMTP_PORT", Emails, "Port SMTP", "587 (STARTTLS) ou 465 (SSL)."),
        new("SMTP_USE_SSL", Emails, "Chiffrement", "true recommandé.", Options: ["true", "false"]),
        new("SMTP_USER", Emails, "Adresse d'envoi (identifiant SMTP)", "L'adresse e-mail du pressing."),
        new("SMTP_APP_PASSWORD", Emails, "Mot de passe d'application", "Mot de passe d'application de la messagerie (pas le mot de passe habituel).", Secret: true),
        new("EMAIL_REPLY_TO", Emails, "Adresse de réponse", "Facultatif : où arrivent les réponses des clients."),
        new("REMINDERS_ENABLED", Emails, "Rappels automatiques", "true = rappels e-mail et WhatsApp actifs.", Options: ["true", "false"]),

        new("WHATSAPP_PROVIDER", WhatsApp, "Envoi WhatsApp",
            "greenapi = compte WhatsApp relié par QR code ; meta = API officielle ; simulated = aucun envoi.",
            Options: ["simulated", "greenapi", "meta"]),
        new("WHATSAPP_DEFAULT_COUNTRY_CODE", WhatsApp, "Indicatif par défaut", "Ajouté aux numéros saisis sans indicatif (237 pour le Cameroun)."),
        new("GREENAPI_API_URL", WhatsApp, "GREEN-API : apiUrl", "Ex. https://7107.api.greenapi.com (page de l'instance)."),
        new("GREENAPI_ID_INSTANCE", WhatsApp, "GREEN-API : idInstance", "Numéro de l'instance."),
        new("GREENAPI_API_TOKEN", WhatsApp, "GREEN-API : apiTokenInstance", "Jeton de l'instance.", Secret: true),
        new("WHATSAPP_ACCESS_TOKEN", WhatsApp, "Meta : jeton d'accès", "Meta for Developers → WhatsApp → Configuration de l'API.", Secret: true),
        new("WHATSAPP_PHONE_NUMBER_ID", WhatsApp, "Meta : identifiant du numéro", "Phone number ID du numéro dédié."),
        new("WHATSAPP_APP_SECRET", WhatsApp, "Meta : secret de l'application", "Vérifie la signature du webhook.", Secret: true),
        new("WHATSAPP_WEBHOOK_VERIFY_TOKEN", WhatsApp, "Meta : jeton de vérification du webhook", "Valeur libre, recopiée chez Meta.", Secret: true),

        new("SMS_PROVIDER", Sms, "SMS de secours",
            "Envoyé quand WhatsApp échoue ou que le client n'a pas de numéro WhatsApp. none = aucun SMS ; http = passerelle d'un agrégateur.",
            Options: ["none", "simulated", "http"]),
        new("SMS_API_URL", Sms, "Passerelle SMS : adresse", "Adresse qui reçoit un POST JSON { to, from, text }."),
        new("SMS_API_KEY", Sms, "Passerelle SMS : clé d'API", "Envoyée en « Authorization: Bearer ».", Secret: true),
        new("SMS_SENDER", Sms, "Nom d'expéditeur", "11 caractères au plus (lettres et chiffres), selon l'opérateur."),

        new("NGROK_ENABLED", Server, "Tunnel ngrok (mode serveur)", "true = adresse https publique automatique pour les webhooks.", Options: ["true", "false"]),
        new("NGROK_AUTHTOKEN", Server, "ngrok : jeton", "dashboard.ngrok.com → Your Authtoken.", Secret: true)
    ];

    public static IntegrationSetting? Find(string key) => All.FirstOrDefault(s => s.Key == key);

    /// <summary>Message d'erreur si la valeur ne convient pas au réglage, sinon null.</summary>
    public static string? Validate(IntegrationSetting setting, string value)
    {
        if (value.Length > 2000) return $"{setting.Label} : valeur trop longue.";
        if (value.Any(c => c is '\r' or '\n' || char.IsControl(c))) return $"{setting.Label} : la valeur doit tenir sur une ligne.";
        if (value.Length == 0 || setting.Options is null) return ValidateFormat(setting, value);

        string[] parts = setting.Multiple
            ? value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            : [value];
        string[] unknown = parts.Where(p => !setting.Options.Contains(p, StringComparer.OrdinalIgnoreCase)).ToArray();
        return unknown.Length == 0 ? null : $"{setting.Label} : valeur inconnue « {string.Join(", ", unknown)} » (permis : {string.Join(", ", setting.Options)}).";
    }

    private static string? ValidateFormat(IntegrationSetting setting, string value)
    {
        if (value.Length == 0) return null;
        if (setting.Key == "SMTP_PORT" && (!int.TryParse(value, out int port) || port is < 1 or > 65535))
            return "Port SMTP : nombre entre 1 et 65535.";
        if (setting.Key is "PRESSING_PUBLIC_API_URL" or "CAMERPAY_BASE_URL" or "SASPAY_PAYMENT_LINK_URL" or "GREENAPI_API_URL" or "SMS_API_URL"
            && !(Uri.TryCreate(value, UriKind.Absolute, out Uri? uri) && uri.Scheme is "https" or "http"))
            return $"{setting.Label} : adresse http(s) complète attendue.";
        if (setting.Key == "WHATSAPP_DEFAULT_COUNTRY_CODE" && (value.Length > 4 || !value.All(char.IsDigit)))
            return "Indicatif : 1 à 4 chiffres, sans « + ».";
        if (setting.Key == "SMS_SENDER" && (value.Length > 11 || !value.All(char.IsLetterOrDigit)))
            return "Nom d'expéditeur SMS : 11 lettres ou chiffres au plus, sans espace.";
        return null;
    }
}

/// <summary>
/// Lecture et mise à jour du fichier .env : les lignes existantes (commentaires, autres variables) sont conservées,
/// la valeur d'une clé est remplacée sur place ou ajoutée à la fin ; écriture atomique.
/// </summary>
public static class EnvFileWriter
{
    public static Dictionary<string, string> Read(string path)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!File.Exists(path)) return values;
        foreach (string raw in File.ReadAllLines(path))
        {
            (string? key, string? value) = Parse(raw);
            if (key is not null) values[key] = value!;
        }

        return values;
    }

    public static void Update(string path, IReadOnlyDictionary<string, string> changes)
    {
        List<string> lines = File.Exists(path) ? File.ReadAllLines(path).ToList() : [];
        var pending = new Dictionary<string, string>(changes, StringComparer.Ordinal);
        for (int i = 0; i < lines.Count; i++)
        {
            (string? key, _) = Parse(lines[i]);
            if (key is not null && pending.Remove(key, out string? value)) lines[i] = $"{key}={Quote(value)}";
        }

        if (pending.Count > 0)
        {
            if (lines.Count > 0 && lines[^1].Length > 0) lines.Add(string.Empty);
            lines.Add("# ---------- Réglages modifiés depuis l'application ----------");
            lines.AddRange(pending.Select(p => $"{p.Key}={Quote(p.Value)}"));
        }

        string directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(directory);
        string temp = path + ".tmp";
        File.WriteAllLines(temp, lines, new System.Text.UTF8Encoding(false));
        File.Move(temp, path, overwrite: true);
    }

    private static (string? Key, string? Value) Parse(string raw)
    {
        string line = raw.Trim();
        if (line.Length == 0 || line.StartsWith('#')) return (null, null);
        int separator = line.IndexOf('=');
        if (separator <= 0) return (null, null);
        string value = line[(separator + 1)..].Trim();
        if (value.Length >= 2 && ((value[0] == '"' && value[^1] == '"') || (value[0] == '\'' && value[^1] == '\''))) value = value[1..^1];
        return (line[..separator].Trim(), value);
    }

    private static string Quote(string value) =>
        value.Any(c => c is ' ' or '#' or '"' or '\'') ? "\"" + value.Replace("\"", string.Empty) + "\"" : value;
}
