using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Pressing.Core.Assistant;

/// <summary>Action reconnue dans une phrase dictée.</summary>
public enum VoiceAction
{
    /// <summary>Phrase non reconnue comme commande : transmise à l'assistant de dépôt (brouillon de commande).</summary>
    OrderDraft,
    Navigate,
    Search,
    OpenTicket,
    NewExpense,
    NewClient,
    Refresh,
    Logout,
    Help
}

/// <param name="Action">Action à exécuter.</param>
/// <param name="Target">Écran (clé de navigation du Desktop) pour <see cref="VoiceAction.Navigate"/>.</param>
/// <param name="Argument">Texte recherché, numéro de ticket ou phrase pour l'assistant de dépôt.</param>
/// <param name="Spoken">Libellé de confirmation (« Ouverture : Commandes »).</param>
public sealed record VoiceCommand(VoiceAction Action, string? Target, string? Argument, string Spoken);

/// <summary>
/// Commandes vocales du Desktop : « ouvre les commandes », « nouveau dépôt », « cherche Kamga », « ouvre le ticket 42 »,
/// « nouvelle dépense », « actualise »… Reconnaissance par règles (rapide, hors ligne, prévisible) sur le texte transcrit
/// par Whisper ; toute autre phrase est un dépôt dicté, transmis à l'assistant (« deux chemises pour Awa demain »).
/// </summary>
public static partial class VoiceCommands
{
    /// <summary>Écrans et leurs mots-clés (sans accents, minuscules). Ordre = priorité.</summary>
    private static readonly (string Key, string Label, string[] Words)[] Screens =
    [
        ("new-order", "Nouveau dépôt", ["nouveau depot", "nouvelle commande", "nouveau ticket", "faire un depot", "enregistrer un depot"]),
        ("dashboard", "Tableau de bord", ["tableau de bord", "accueil", "dashboard"]),
        ("orders", "Commandes", ["commandes", "liste des commandes"]),
        ("clients", "Clients", ["clients", "fichier client", "liste des clients"]),
        ("pickups", "Retraits", ["retraits", "retrait"]),
        ("cash", "Caisse", ["caisse", "cloture", "encaissements"]),
        ("unpaid", "Impayés", ["impayes", "impaye", "soldes"]),
        ("expenses", "Dépenses", ["depenses", "charges"]),
        ("tariffs", "Tarifs", ["tarifs", "prix", "grille tarifaire"]),
        ("workshop", "Atelier", ["atelier", "scanner", "scan"]),
        ("reminders", "Rappels", ["rappels", "relances", "avis clients"]),
        ("reports", "Rapports", ["rapports", "statistiques", "chiffre d affaires"]),
        ("promotions", "Promotions", ["promotions", "codes promo", "promo"]),
        ("staff", "Personnel", ["personnel", "employes", "equipe"]),
        ("settings", "Paramètres", ["parametres", "reglages", "configuration"]),
        ("account", "Mon compte", ["mon compte", "mon profil"])
    ];

    private static readonly string[] OpenVerbs = ["ouvre", "ouvrir", "affiche", "afficher", "montre", "montrer", "va sur", "aller sur", "va dans", "aller dans", "va a", "aller a", "passe sur", "voir"];

    /// <summary>Phrases d'aide (affichées dans le Desktop et la documentation).</summary>
    public static readonly IReadOnlyList<string> Examples =
    [
        "« Nouveau dépôt » · « Ouvre les commandes » · « Va dans la caisse »",
        "« Cherche Kamga » · « Ouvre le ticket 42 »",
        "« Nouvelle dépense » · « Nouveau client » · « Actualise »",
        "« Deux chemises et un costume pour Awa, express » → dépôt pré-rempli"
    ];

    public static VoiceCommand Parse(string? transcript)
    {
        string spoken = (transcript ?? string.Empty).Trim().TrimEnd('.', '!', '?');
        string text = Simplify(spoken);
        if (text.Length == 0) return new VoiceCommand(VoiceAction.Help, null, null, "Je n'ai rien entendu.");

        if (Has(text, "aide", "que puis je dire", "qu est ce que je peux dire", "commandes vocales"))
            return new VoiceCommand(VoiceAction.Help, null, null, "Commandes vocales");
        if (Has(text, "actualise", "actualiser", "rafraichis", "rafraichir", "mets a jour"))
            return new VoiceCommand(VoiceAction.Refresh, null, null, "Actualisation");
        if (Has(text, "deconnecte", "deconnexion", "se deconnecter", "fermer la session"))
            return new VoiceCommand(VoiceAction.Logout, null, null, "Déconnexion");
        if (Has(text, "nouvelle depense", "ajoute une depense", "ajouter une depense", "enregistre une depense", "enregistrer une depense"))
            return new VoiceCommand(VoiceAction.NewExpense, "expenses", null, "Nouvelle dépense");
        if (Has(text, "nouveau client", "ajoute un client", "ajouter un client", "creer un client", "cree un client"))
            return new VoiceCommand(VoiceAction.NewClient, "clients", null, "Nouveau client");

        Match ticket = TicketRegex().Match(text);
        if (ticket.Success)
        {
            string number = ticket.Groups["num"].Value;
            return new VoiceCommand(VoiceAction.OpenTicket, null, number, $"Ticket {number}");
        }

        Match search = SearchRegex().Match(text);
        if (search.Success)
        {
            // Le terme recherché garde sa graphie d'origine (accents, majuscules) : on le reprend dans la phrase dite.
            // Mots simplifiés avant le terme, puis on saute autant de mots dans la phrase d'origine (« Jean-Paul » = 2).
            int prefixWords = text[..search.Groups["term"].Index].Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
            string[] original = spoken.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            int skipped = 0, counted = 0;
            while (skipped < original.Length && counted < prefixWords)
            {
                counted += Math.Max(1, Simplify(original[skipped]).Split(' ', StringSplitOptions.RemoveEmptyEntries).Length);
                skipped++;
            }

            string term = string.Join(' ', original.Skip(skipped)).Trim(',', ';', ':', '«', '»', '"');
            return new VoiceCommand(VoiceAction.Search, null, term, $"Recherche : {term}");
        }

        // « nouveau dépôt » seul ou une phrase courte de navigation ; une phrase longue est un dépôt dicté.
        bool shortPhrase = text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= 6;
        bool openVerb = OpenVerbs.Any(v => text.StartsWith(v + " ", StringComparison.Ordinal) || text == v);
        foreach ((string key, string label, string[] words) in Screens)
        {
            if (words.Any(w => ContainsWords(text, w)) && (shortPhrase || openVerb))
            {
                if (key == "new-order" && !shortPhrase) break; // « nouveau dépôt de deux chemises pour… » : dépôt dicté
                return new VoiceCommand(VoiceAction.Navigate, key, null, "Ouverture : " + label);
            }
        }

        return new VoiceCommand(VoiceAction.OrderDraft, "new-order", spoken, "Dépôt dicté");
    }

    /// <summary>Minuscules, sans accents ni ponctuation, espaces simples.</summary>
    public static string Simplify(string text)
    {
        string decomposed = text.ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (char c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            builder.Append(char.IsLetterOrDigit(c) ? c : ' ');
        }

        return string.Join(' ', builder.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    private static bool Has(string text, params string[] phrases) => phrases.Any(p => ContainsWords(text, p));

    private static bool ContainsWords(string text, string phrase) =>
        (" " + text + " ").Contains(" " + phrase + " ", StringComparison.Ordinal);

    [GeneratedRegex(@"\b(?:ticket|commande|bon)\s+(?:numero\s+|n\s+)?(?:press\s+\d{4}\s+)?(?<num>\d{1,6})\b")]
    private static partial Regex TicketRegex();

    [GeneratedRegex(@"^(?:cherche|chercher|recherche|rechercher|trouve|trouver)\s+(?:le\s+client\s+|la\s+cliente\s+|le\s+|la\s+|les\s+)?(?<term>.+)$")]
    private static partial Regex SearchRegex();
}
