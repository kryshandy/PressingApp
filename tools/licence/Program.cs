using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Pressing.Core.Licensing;
using Pressing.Licence;

// Outil éditeur de licences Pressing Éclat (voir docs/produit/PRODUIT-ET-LICENCE.md, section 4).
//   cle                                   crée la paire de clés (une seule fois) et affiche la clé publique
//   emettre --client "…" --edition pro [--postes 3] [--expire 2027-12-31 | --perpetuelle]
//           [--installation XXXX-XXXX-XXXX-XXXX | --non-liee] [--modules a,b] [--numero PE-…] [--sortie f.lic]
//   emettre --essai --client "…" [--installation …]   clé d'essai officielle (30 jours, Entreprise)
//   verifier <fichier.lic>                vérifie une licence avec la clé publique compilée dans l'application
//   code                                  affiche le code d'installation de CE poste
//   liste                                 toutes les licences émises et leur état (active, à renouveler, expirée…)
//   stats                                 chiffres clés : éditions, renouvellements, essais convertis
//   renouveler <numéro> [--expire AAAA-MM-JJ] [--edition e] [--postes n]   réémet la licence (même client, même poste)
//   revoquer <numéro> --motif "…"         révoque une licence (registre + liste compilée dans la prochaine version)
//   tableau                               tableau de bord HTML des licences (ouvert dans le navigateur)

Console.OutputEncoding = Encoding.UTF8;
string dossier = Environment.GetEnvironmentVariable("PRESSING_LICENCE_EDITEUR_DIR") is { Length: > 0 } d
    ? d
    : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PressingEclat-Editeur");
string clePrivee = Path.Combine(dossier, "licence-privee.pem");
string registre = Path.Combine(dossier, "registre-licences.csv");
var supervision = new Supervision(dossier);
DateOnly jour = DateOnly.FromDateTime(DateTime.Today);

try
{
    return args.FirstOrDefault()?.ToLowerInvariant() switch
    {
        "cle" => CreerCle(),
        "emettre" => Emettre(args.Skip(1).ToArray()),
        "verifier" => Verifier(args.ElementAtOrDefault(1)),
        "code" => Afficher(InstallationCode.Compute()),
        "liste" => Liste(),
        "stats" => Afficher(supervision.Statistiques(jour)),
        "renouveler" => Renouveler(args.Skip(1).ToArray()),
        "revoquer" => Revoquer(args.Skip(1).ToArray()),
        "tableau" => OuvrirTableau(),
        _ => Aide()
    };
}
catch (Exception ex) when (ex is LicenseFormatException or ArgumentException or IOException or CryptographicException)
{
    Console.Error.WriteLine("Erreur : " + ex.Message);
    return 1;
}

int CreerCle()
{
    if (File.Exists(clePrivee))
    {
        Console.Error.WriteLine($"Une clé privée existe déjà ({clePrivee}). Elle n'est JAMAIS remplacée : toutes les licences " +
                                "déjà vendues en dépendent.");
        return 1;
    }

    Directory.CreateDirectory(dossier);
    using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    File.WriteAllText(clePrivee, key.ExportPkcs8PrivateKeyPem());
    Console.WriteLine("Clé privée créée : " + clePrivee);
    Console.WriteLine("SAUVEGARDEZ-LA sur deux supports hors ligne et ne la partagez jamais.");
    Console.WriteLine();
    Console.WriteLine("Clé publique à placer dans src/Pressing.Core/Licensing/LicenseKeys.cs :");
    Console.WriteLine(key.ExportSubjectPublicKeyInfoPem());
    return 0;
}

int Emettre(string[] options)
{
    if (!File.Exists(clePrivee)) throw new ArgumentException($"Clé privée introuvable ({clePrivee}) : lancez d'abord « cle ».");

    // Clé d'essai officielle : 30 jours, édition Entreprise (toutes fonctions), non liée par défaut.
    bool essai = options.Contains("--essai");
    string client = Option(options, "--client") ?? throw new ArgumentException("--client est obligatoire.");
    string edition = (Option(options, "--edition") ?? (essai ? LicenseEditions.Entreprise : null)
                      ?? throw new ArgumentException("--edition est obligatoire (essentiel, pro, entreprise)."))
        .ToLowerInvariant();
    if (!LicenseEditions.IsKnown(edition)) throw new ArgumentException("Édition inconnue : essentiel, pro ou entreprise.");

    int postes = Option(options, "--postes") is { } p ? int.Parse(p, CultureInfo.InvariantCulture) : LicenseEditions.DefaultStations(edition);
    DateOnly aujourdHui = DateOnly.FromDateTime(DateTime.Today);
    DateOnly? expire = options.Contains("--perpetuelle")
        ? null
        : Option(options, "--expire") is { } e
            ? DateOnly.ParseExact(e, "yyyy-MM-dd", CultureInfo.InvariantCulture)
            : essai ? aujourdHui.AddDays(30) : aujourdHui.AddYears(1);

    string? installation = null;
    if (!options.Contains("--non-liee") && !(essai && Option(options, "--installation") is null))
    {
        installation = InstallationCode.Normalize(Option(options, "--installation"))
                       ?? throw new ArgumentException("--installation XXXX-XXXX-XXXX-XXXX est obligatoire (ou --non-liee pour une démonstration).");
    }

    IReadOnlyList<string> modules = Option(options, "--modules") is { } m
        ? m.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        : LicenseEditions.DefaultFeatures(edition);
    string numero = Option(options, "--numero") ?? $"PE-{(essai ? "ESSAI-" : string.Empty)}{aujourdHui:yyyyMMdd}-{RandomNumberGenerator.GetHexString(4)}";

    var licence = new LicensePayload(numero, client, edition, postes, modules.ToArray(), aujourdHui, expire, installation);
    string texte = LicenseCodec.Sign(licence, File.ReadAllText(clePrivee));
    string sortie = Option(options, "--sortie") ?? numero + ".lic";
    File.WriteAllText(sortie, texte);

    bool nouveau = !File.Exists(registre);
    File.AppendAllText(registre, (nouveau ? "numero;client;edition;postes;modules;emise;echeance;installation\n" : string.Empty) +
        string.Join(';', numero, client.Replace(';', ','), edition, postes, string.Join('+', modules), aujourdHui.ToString("yyyy-MM-dd"),
            expire?.ToString("yyyy-MM-dd") ?? "perpetuelle", installation ?? "non-liee") + "\n");

    Console.WriteLine($"Licence {numero} émise : {Path.GetFullPath(sortie)}");
    Console.WriteLine($"  {client} · {LicenseEditions.Label(edition)} · {(postes == 0 ? "postes illimités" : postes + " poste(s)")} · " +
                      $"{(expire is null ? "perpétuelle" : "jusqu'au " + expire.Value.ToString("dd/MM/yyyy"))} · " +
                      $"{(installation ?? "non liée")}");
    Console.WriteLine();
    Console.WriteLine(texte);
    return 0;
}

int Verifier(string? fichier)
{
    if (fichier is null || !File.Exists(fichier)) throw new ArgumentException("Fichier de licence introuvable.");
    LicensePayload licence = LicenseCodec.Verify(File.ReadAllText(fichier), LicenseKeys.PublicKeyPem);
    Console.WriteLine($"Signature valide : {licence.Id} · {licence.Customer} · {LicenseEditions.Label(licence.Edition)} · " +
                      $"{(licence.Stations == 0 ? "postes illimités" : licence.Stations + " poste(s)")} · " +
                      $"{(licence.ExpiresAt is null ? "perpétuelle" : "échéance " + licence.ExpiresAt.Value.ToString("dd/MM/yyyy"))} · " +
                      $"modules : {(licence.Modules.Count == 0 ? "aucun" : string.Join(", ", licence.Modules))} · " +
                      $"installation : {licence.Installation ?? "non liée"}");
    return 0;
}

int Liste()
{
    IReadOnlyList<LicenceEmise> licences = supervision.Licences();
    if (licences.Count == 0) return Afficher("Aucune licence dans le registre.");
    Console.WriteLine($"{"NUMÉRO",-26} {"CLIENT",-28} {"ÉDITION",-11} {"ÉCHÉANCE",-11} {"INSTALLATION",-20} ÉTAT");
    foreach (LicenceEmise l in licences)
    {
        Console.WriteLine($"{l.Numero,-26} {Couper(l.Client, 28),-28} {LicenseEditions.Label(l.Edition),-11} " +
                          $"{(l.Echeance?.ToString("dd/MM/yyyy") ?? "perpétuelle"),-11} {l.Installation,-20} {supervision.Etat(l, jour)}");
    }

    return 0;
}

int Renouveler(string[] options)
{
    string numero = options.FirstOrDefault() ?? throw new ArgumentException("Indiquez le numéro de la licence à renouveler.");
    LicenceEmise l = supervision.Licences().FirstOrDefault(x => x.Numero.Equals(numero, StringComparison.OrdinalIgnoreCase))
                     ?? throw new ArgumentException($"Licence {numero} absente du registre.");
    if (supervision.Revoquees().ContainsKey(l.Numero)) throw new ArgumentException($"La licence {numero} est révoquée : émettez-en une nouvelle.");
    DateOnly depart = l.Echeance is { } fin && fin > jour ? fin : jour;
    var nouvelles = new List<string>
    {
        "--client", l.Client, "--numero", l.Numero,
        "--edition", Option(options, "--edition") ?? l.Edition,
        "--postes", Option(options, "--postes") ?? l.Postes.ToString(CultureInfo.InvariantCulture),
        "--expire", Option(options, "--expire") ?? depart.AddYears(1).ToString("yyyy-MM-dd"),
        "--sortie", Option(options, "--sortie") ?? $"{l.Numero}-{jour:yyyyMMdd}.lic"
    };
    nouvelles.AddRange(l.Installation == "non-liee" ? ["--non-liee"] : ["--installation", l.Installation]);
    if (Option(options, "--edition") is null) nouvelles.AddRange(["--modules", l.Modules.Replace('+', ',')]);
    return Emettre(nouvelles.ToArray());
}

int Revoquer(string[] options)
{
    string numero = options.FirstOrDefault() ?? throw new ArgumentException("Indiquez le numéro de la licence à révoquer.");
    string motif = Option(options, "--motif") ?? throw new ArgumentException("--motif \"…\" est obligatoire (impayé, fraude, remboursement…).");
    string? application = Path.Combine(Directory.GetCurrentDirectory(), "src", "Pressing.Core", "Licensing", "revocations.txt");
    supervision.Revoquer(numero, motif, jour, File.Exists(application) ? application : null);
    Console.WriteLine($"Licence {numero} révoquée ({motif}).");
    Console.WriteLine(File.Exists(application)
        ? "Ajoutée à src/Pressing.Core/Licensing/revocations.txt : elle sera refusée par la prochaine version publiée (et par le setup)."
        : "Lancez cette commande depuis la racine du dépôt pour l'ajouter aussi à la liste compilée dans l'application.");
    return 0;
}

int OuvrirTableau()
{
    string fichier = supervision.GenererTableau(jour);
    Console.WriteLine("Tableau de bord : " + fichier);
    try
    {
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(fichier) { UseShellExecute = true });
    }
    catch (System.ComponentModel.Win32Exception)
    {
        // Pas de navigateur associé : le chemin est affiché.
    }

    return 0;
}

static string Couper(string texte, int max) => texte.Length <= max ? texte : texte[..(max - 1)] + "…";

int Afficher(string code)
{
    Console.WriteLine(code);
    return 0;
}

int Aide()
{
    Console.WriteLine("""
        Outil éditeur de licences Pressing Éclat
          cle                       crée la paire de clés (une seule fois)
          emettre --client "Nom" --edition essentiel|pro|entreprise [--postes N] [--expire AAAA-MM-JJ | --perpetuelle]
                  [--installation XXXX-XXXX-XXXX-XXXX | --non-liee] [--modules portal,online-payments,whatsapp,assistant]
                  [--numero PE-…] [--sortie fichier.lic]
          emettre --essai --client "Nom" [--installation …]   clé d'essai officielle : 30 jours, toutes fonctions
          liste                     licences émises et leur état
          stats                     chiffres clés (éditions, renouvellements, essais convertis)
          renouveler PE-… [--expire AAAA-MM-JJ] [--edition e] [--postes n]
          revoquer PE-… --motif "…" révoque une licence
          tableau                   tableau de bord HTML
          verifier fichier.lic      vérifie une licence
          code                      code d'installation de ce poste
        """);
    return 2;
}

static string? Option(string[] options, string name)
{
    int i = Array.FindIndex(options, o => o.Equals(name, StringComparison.OrdinalIgnoreCase));
    return i >= 0 && i + 1 < options.Length ? options[i + 1] : null;
}
