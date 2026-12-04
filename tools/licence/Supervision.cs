using System.Globalization;
using System.Net;
using System.Text;
using Pressing.Core.Licensing;

namespace Pressing.Licence;

/// <summary>Une ligne du registre des licences émises (la plus récente l'emporte pour un même numéro).</summary>
public sealed record LicenceEmise(
    string Numero, string Client, string Edition, int Postes, string Modules, DateOnly Emise, DateOnly? Echeance, string Installation)
{
    public bool Essai => Numero.Contains("ESSAI", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Supervision des licences par l'éditeur : registre (CSV), révocations, statistiques, relances et tableau de bord HTML.
/// Tout reste sur le poste de l'éditeur (aucun serveur) : c'est le modèle « licences hors ligne signées ».
/// </summary>
public sealed class Supervision(string dossier)
{
    public string Registre => Path.Combine(dossier, "registre-licences.csv");
    public string Revocations => Path.Combine(dossier, "revocations.csv");
    public string Tableau => Path.Combine(dossier, "tableau-licences.html");

    public IReadOnlyList<LicenceEmise> Licences()
    {
        if (!File.Exists(Registre)) return [];
        var parLicence = new Dictionary<string, LicenceEmise>(StringComparer.OrdinalIgnoreCase);
        foreach (string ligne in File.ReadAllLines(Registre).Skip(1))
        {
            string[] c = ligne.Split(';');
            if (c.Length < 8) continue;
            DateOnly? echeance = c[6] == "perpetuelle" ? null : DateOnly.ParseExact(c[6], "yyyy-MM-dd", CultureInfo.InvariantCulture);
            parLicence[c[0]] = new LicenceEmise(c[0], c[1], c[2], int.Parse(c[3], CultureInfo.InvariantCulture), c[4],
                DateOnly.ParseExact(c[5], "yyyy-MM-dd", CultureInfo.InvariantCulture), echeance, c[7]);
        }

        return parLicence.Values.OrderBy(l => l.Echeance ?? DateOnly.MaxValue).ToList();
    }

    public Dictionary<string, (DateOnly Date, string Motif)> Revoquees()
    {
        var revoquees = new Dictionary<string, (DateOnly, string)>(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(Revocations)) return revoquees;
        foreach (string ligne in File.ReadAllLines(Revocations).Skip(1))
        {
            string[] c = ligne.Split(';', 3);
            if (c.Length == 3) revoquees[c[0]] = (DateOnly.ParseExact(c[1], "yyyy-MM-dd", CultureInfo.InvariantCulture), c[2]);
        }

        return revoquees;
    }

    public string Etat(LicenceEmise l, DateOnly aujourdHui)
    {
        if (Revoquees().ContainsKey(l.Numero)) return "révoquée";
        if (l.Echeance is not { } fin) return "perpétuelle";
        int jours = fin.DayNumber - aujourdHui.DayNumber;
        return jours < 0 ? "expirée" : jours <= 30 ? $"à renouveler ({jours} j)" : "active";
    }

    public void Revoquer(string numero, string motif, DateOnly aujourdHui, string? fichierApplication)
    {
        if (Licences().All(l => !l.Numero.Equals(numero, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException($"Licence {numero} absente du registre.");
        bool nouveau = !File.Exists(Revocations);
        File.AppendAllText(Revocations, (nouveau ? "numero;date;motif\n" : string.Empty) +
                                        $"{numero};{aujourdHui:yyyy-MM-dd};{motif.Replace(';', ',').Replace('\n', ' ')}\n");

        // Liste compilée dans l'application (src/Pressing.Core/Licensing/revocations.txt) : effet à la prochaine version.
        if (fichierApplication is not null && File.Exists(fichierApplication) &&
            !File.ReadAllLines(fichierApplication).Any(x => x.Trim().Equals(numero, StringComparison.OrdinalIgnoreCase)))
        {
            File.AppendAllText(fichierApplication, numero + Environment.NewLine);
        }
    }

    public string Statistiques(DateOnly aujourdHui)
    {
        IReadOnlyList<LicenceEmise> toutes = Licences();
        var sb = new StringBuilder();
        sb.AppendLine($"Licences émises : {toutes.Count} (dont {toutes.Count(l => l.Essai)} clés d'essai)");
        foreach (var groupe in toutes.Where(l => !l.Essai).GroupBy(l => LicenseEditions.Label(l.Edition)))
            sb.AppendLine($"  {groupe.Key,-11} {groupe.Count(),3}");
        sb.AppendLine($"Actives         : {toutes.Count(l => Etat(l, aujourdHui) is "active" or "perpétuelle")}");
        sb.AppendLine($"À renouveler    : {toutes.Count(l => Etat(l, aujourdHui).StartsWith("à renouveler", StringComparison.Ordinal))} (échéance sous 30 jours)");
        sb.AppendLine($"Expirées        : {toutes.Count(l => Etat(l, aujourdHui) == "expirée")}");
        sb.AppendLine($"Révoquées       : {toutes.Count(l => Etat(l, aujourdHui) == "révoquée")}");
        int essais = toutes.Count(l => l.Essai);
        int convertis = toutes.Where(l => l.Essai).Count(e => toutes.Any(p => !p.Essai && p.Client.Equals(e.Client, StringComparison.OrdinalIgnoreCase)));
        if (essais > 0) sb.AppendLine($"Essais convertis en licence : {convertis}/{essais} ({100.0 * convertis / essais:0} %)");
        return sb.ToString();
    }

    /// <summary>Tableau de bord HTML autonome (aucune donnée envoyée sur Internet).</summary>
    public string GenererTableau(DateOnly aujourdHui)
    {
        IReadOnlyList<LicenceEmise> toutes = Licences();
        static string E(string s) => WebUtility.HtmlEncode(s);
        string Ligne(LicenceEmise l)
        {
            string etat = Etat(l, aujourdHui);
            string classe = etat switch
            {
                "active" or "perpétuelle" => "ok",
                "expirée" or "révoquée" => "ko",
                _ => "warn"
            };
            return $"<tr><td>{E(l.Numero)}</td><td>{E(l.Client)}</td><td>{E(LicenseEditions.Label(l.Edition))}</td>" +
                   $"<td>{(l.Postes == 0 ? "illimités" : l.Postes)}</td><td>{l.Emise:dd/MM/yyyy}</td>" +
                   $"<td>{(l.Echeance is { } f ? f.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : "—")}</td>" +
                   $"<td><code>{E(l.Installation)}</code></td><td><span class=\"{classe}\">{E(etat)}</span></td></tr>";
        }

        string html = $$"""
            <!DOCTYPE html><html lang="fr"><head><meta charset="utf-8"><title>Licences Pressing Éclat</title>
            <style>
              body{font-family:"Segoe UI",system-ui,sans-serif;margin:32px;background:#F8F5EE;color:#1B2333}
              h1{font-family:Georgia,serif;font-weight:600} .grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(180px,1fr));gap:16px;margin:24px 0}
              .kpi{background:#fff;border:1px solid #E4DCCB;border-radius:14px;padding:18px} .kpi b{display:block;font-size:2rem;font-family:Georgia,serif}
              table{width:100%;border-collapse:collapse;background:#fff;border:1px solid #E4DCCB;border-radius:14px;overflow:hidden}
              th,td{padding:10px 12px;border-bottom:1px solid #EFE8DA;text-align:left;font-size:.92rem} th{background:#0B1222;color:#F8F5EE}
              .ok{color:#0E7A55;font-weight:600}.warn{color:#B26A00;font-weight:600}.ko{color:#B4442F;font-weight:600} code{font-size:.85rem}
            </style></head><body>
            <h1>Licences Pressing Éclat</h1><p>Tableau généré le {{aujourdHui:dd/MM/yyyy}} depuis le registre de l'éditeur.</p>
            <div class="grid">
              <div class="kpi">Licences vendues<b>{{toutes.Count(l => !l.Essai)}}</b></div>
              <div class="kpi">Clés d'essai<b>{{toutes.Count(l => l.Essai)}}</b></div>
              <div class="kpi">À renouveler (30 j)<b>{{toutes.Count(l => Etat(l, aujourdHui).StartsWith("à renouveler", StringComparison.Ordinal))}}</b></div>
              <div class="kpi">Expirées<b>{{toutes.Count(l => Etat(l, aujourdHui) == "expirée")}}</b></div>
              <div class="kpi">Révoquées<b>{{toutes.Count(l => Etat(l, aujourdHui) == "révoquée")}}</b></div>
            </div>
            <table><thead><tr><th>Numéro</th><th>Client</th><th>Édition</th><th>Postes</th><th>Émise</th><th>Échéance</th><th>Installation</th><th>État</th></tr></thead>
            <tbody>{{string.Concat(toutes.Select(Ligne))}}</tbody></table></body></html>
            """;
        File.WriteAllText(Tableau, html, new UTF8Encoding(false));
        return Tableau;
    }
}
