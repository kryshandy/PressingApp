using System.Text;
using Pressing.Core.Licensing;

namespace Pressing.Desktop.Services;

/// <summary>
/// Commandes utilisées par le setup (sans fenêtre) pour exiger une clé d'activation officielle :
/// <list type="bullet">
/// <item><c>--setup-code &lt;sortie&gt;</c> : écrit le code d'installation de ce poste ;</item>
/// <item><c>--setup-licence &lt;clé ou fichier&gt; &lt;sortie&gt; server|client</c> : vérifie la signature et l'échéance (et,
/// pour le serveur, le code d'installation) ; écrit « OK » ou « ERREUR » puis un message lisible.</item>
/// </list>
/// Le résultat est écrit en UTF-8 sans BOM (lu par le script Pascal d'Inno Setup). Code de retour : 0 si valide (c'est lui
/// qui fait foi pour le setup ; le texte ne sert qu'à l'affichage).
/// </summary>
public static class SetupActivation
{
    public static int? TryRun(string[] args)
    {
        int index = Array.FindIndex(args, a => a.Equals("--setup-code", StringComparison.OrdinalIgnoreCase));
        if (index >= 0 && index + 1 < args.Length)
        {
            Write(args[index + 1], InstallationCode.Compute());
            return 0;
        }

        index = Array.FindIndex(args, a => a.Equals("--setup-licence", StringComparison.OrdinalIgnoreCase));
        if (index >= 0 && index + 2 < args.Length)
        {
            string role = index + 3 < args.Length ? args[index + 3] : "server";
            (bool ok, string message) = Verify(args[index + 1], role, DateOnly.FromDateTime(DateTime.Today), InstallationCode.Compute());
            Write(args[index + 2], (ok ? "OK" : "ERREUR") + "\r\n" + message);
            return ok ? 0 : 1;
        }

        return null;
    }

    /// <summary>Vérification commune (testable) : clé collée ou chemin d'un fichier .lic.</summary>
    public static (bool Ok, string Message) Verify(string keyOrPath, string role, DateOnly today, string installationCode,
        string? publicKeyPem = null)
    {
        string text = keyOrPath;
        try
        {
            if (keyOrPath.Length < 400 && File.Exists(keyOrPath)) text = File.ReadAllText(keyOrPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return (false, "Le fichier de licence est illisible.");
        }

        LicensePayload license;
        try
        {
            license = LicenseCodec.Verify(text, publicKeyPem ?? LicenseKeys.PublicKeyPem);
        }
        catch (LicenseFormatException ex)
        {
            return (false, ex.Message);
        }

        if (LicenseRevocations.IsRevoked(license.Id))
            return (false, $"Cette clé d'activation ({license.Id}) a été révoquée par l'éditeur. Contactez votre revendeur.");

        if (license.ExpiresAt is { } expires && expires < today)
            return (false, $"Cette clé d'activation a expiré le {expires:dd/MM/yyyy}. Demandez son renouvellement à votre revendeur.");

        bool server = !role.Equals("client", StringComparison.OrdinalIgnoreCase);
        if (server && license.Installation is not null && !InstallationCode.Matches(license.Installation, installationCode))
            return (false, $"Cette clé a été émise pour une autre installation ({license.Installation}). " +
                           $"Code de cet ordinateur : {installationCode}. Transmettez-le à votre revendeur.");

        string validity = license.ExpiresAt is { } end ? $"valable jusqu'au {end:dd/MM/yyyy}" : "perpétuelle";
        string stations = license.Stations == 0 ? "postes illimités" : $"{license.Stations} poste(s)";
        return (true, $"Licence {LicenseEditions.Label(license.Edition)} {license.Id} au nom de {license.Customer}, {validity}, {stations}.");
    }

    private static void Write(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }
}
