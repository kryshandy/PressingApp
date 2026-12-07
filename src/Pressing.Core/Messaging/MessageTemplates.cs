using System.Text.RegularExpressions;

namespace Pressing.Core.Messaging;

/// <summary>
/// Messages de rappel personnalisables (e-mail et WhatsApp) : un objet et un texte par type de rappel, avec des
/// variables entre accolades ({prenom}, {ticket}…). Stockés dans les paramètres (« Messages.&lt;type&gt;.Subject/Body »),
/// modifiables par l'administrateur ; les valeurs par défaut sont les textes d'origine.
/// </summary>
public static partial class MessageTemplates
{
    public const int MaxSubjectLength = 150;
    public const int MaxBodyLength = 1000;

    /// <summary>Un type de rappel et ses textes d'origine.</summary>
    public sealed record Definition(string Type, string Label, string When, string DefaultSubject, string DefaultBody);

    /// <summary>Variables disponibles dans tous les messages, avec leur signification.</summary>
    public static readonly IReadOnlyDictionary<string, string> Placeholders = new Dictionary<string, string>
    {
        ["prenom"] = "Prénom du client",
        ["nom"] = "Nom du client",
        ["ticket"] = "Numéro de ticket",
        ["solde"] = "Solde restant (ex. 3 500 FCFA)",
        ["total"] = "Montant total de la commande",
        ["jours"] = "Jours d'attente depuis que la commande est prête",
        ["echeance"] = "Date d'échéance (jj/mm/aaaa)",
        ["boutique"] = "Nom du pressing",
        ["telephone"] = "Téléphone du pressing",
        ["horaires"] = "Horaires d'ouverture"
    };

    public static readonly IReadOnlyList<Definition> All =
    [
        new("ready", "Commande prête (WhatsApp)", "Dès que la commande est prête, pour les clients qui préfèrent WhatsApp",
            "Votre commande est prête",
            "Bonjour {prenom}, votre commande {ticket} est prête. Vous pouvez venir la récupérer."),
        new("uncollected-j3", "Non récupérée depuis 3 jours", "3 jours après « prête »",
            "Rappel : commande non récupérée",
            "Bonjour {prenom}, votre commande {ticket} attend toujours d'être récupérée depuis 3 jours."),
        new("uncollected-j7", "Non récupérée depuis 7 jours", "7 jours après « prête »",
            "Rappel : commande en attente",
            "Bonjour {prenom}, votre commande {ticket} est toujours en attente de retrait depuis 7 jours."),
        new("uncollected-j14", "Dernier rappel (14 jours)", "14 jours après « prête »",
            "Dernier rappel de retrait",
            "Bonjour {prenom}, votre commande {ticket} est en attente de retrait depuis 14 jours. Merci de nous contacter."),
        new("unpaid-balance", "Solde à régler", "Commande prête avec un solde restant",
            "Rappel de solde impayé",
            "Bonjour {prenom}, le solde restant de votre commande {ticket} est de {solde}."),
        new("due-tomorrow", "Échéance demain", "La veille de la date prévue",
            "Rappel : échéance de votre commande",
            "Bonjour {prenom}, votre commande {ticket} a une échéance prévue demain.")
    ];

    public static string SubjectKey(string type) => $"Messages.{type}.Subject";

    public static string BodyKey(string type) => $"Messages.{type}.Body";

    public static Definition? Find(string type) => All.FirstOrDefault(d => d.Type == type);

    /// <summary>Paramètres par défaut (ajoutés à <see cref="SettingsKeys.Defaults"/>).</summary>
    public static IEnumerable<KeyValuePair<string, string>> DefaultSettings() =>
        All.SelectMany(d => new[]
        {
            KeyValuePair.Create(SubjectKey(d.Type), d.DefaultSubject),
            KeyValuePair.Create(BodyKey(d.Type), d.DefaultBody)
        });

    /// <summary>Remplace les variables connues ; une variable inconnue reste telle quelle (visible, donc corrigeable).</summary>
    public static string Render(string template, IReadOnlyDictionary<string, string> values) =>
        PlaceholderRegex().Replace(template ?? string.Empty, m =>
            values.TryGetValue(m.Groups[1].Value.ToLowerInvariant(), out string? v) ? v : m.Value);

    /// <summary>Message d'erreur lisible si la valeur ne convient pas, sinon null.</summary>
    public static string? Validate(string key, string value)
    {
        bool subject = key.EndsWith(".Subject", StringComparison.Ordinal);
        string what = subject ? "L'objet du message" : "Le texte du message";
        if (string.IsNullOrWhiteSpace(value)) return $"{what} ne peut pas être vide (« Rétablir » remet le texte d'origine).";
        int max = subject ? MaxSubjectLength : MaxBodyLength;
        if (value.Length > max) return $"{what} dépasse {max} caractères.";
        if (subject && value.Contains('\n')) return "L'objet du message doit tenir sur une ligne.";

        string[] unknown = PlaceholderRegex().Matches(value).Select(m => m.Groups[1].Value.ToLowerInvariant())
            .Where(p => !Placeholders.ContainsKey(p)).Distinct().ToArray();
        if (unknown.Length > 0)
            return $"Variable inconnue : {string.Join(", ", unknown.Select(u => "{" + u + "}"))}. " +
                   $"Variables possibles : {string.Join(", ", Placeholders.Keys.Select(k => "{" + k + "}"))}.";
        if (value.Count(c => c == '{') != value.Count(c => c == '}'))
            return "Accolade non fermée : écrivez les variables sous la forme {prenom}.";
        return null;
    }

    public static bool IsTemplateKey(string key) =>
        key.StartsWith("Messages.", StringComparison.Ordinal) &&
        (key.EndsWith(".Subject", StringComparison.Ordinal) || key.EndsWith(".Body", StringComparison.Ordinal));

    /// <summary>Valeurs d'exemple pour l'aperçu dans les paramètres.</summary>
    public static IReadOnlyDictionary<string, string> SampleValues(string shopName, string shopPhone, string hours) =>
        new Dictionary<string, string>
        {
            ["prenom"] = "Awa",
            ["nom"] = "Kamga",
            ["ticket"] = "PE-2612-0042",
            ["solde"] = "3 500 FCFA",
            ["total"] = "8 500 FCFA",
            ["jours"] = "7",
            ["echeance"] = DateTime.Today.AddDays(1).ToString("dd/MM/yyyy"),
            ["boutique"] = shopName,
            ["telephone"] = shopPhone,
            ["horaires"] = hours
        };

    [GeneratedRegex(@"\{([A-Za-zÀ-ÿ_]+)\}")]
    private static partial Regex PlaceholderRegex();
}
