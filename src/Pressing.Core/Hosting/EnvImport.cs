using System.Text.RegularExpressions;

namespace Pressing.Core.Hosting;

/// <summary>Résultat d'un import de .env : jamais de valeur du fichier dans le message.</summary>
public sealed record EnvImportResult(bool Ok, string Message);

/// <summary>
/// Import du fichier .env du serveur (clés CamerPay, SasPay, WhatsApp...) dans le dossier d'installation.
/// Le fichier est contrôlé (clé=valeur, variables connues) puis copié ; un .env déjà présent n'est JAMAIS écrasé.
/// Aucun message, ni aucune exception, ne contient de valeur du fichier.
/// </summary>
public static partial class EnvImport
{
    public const int MaxBytes = 256 * 1024;

    private static readonly string[] KnownPrefixes =
    {
        "PRESSING_", "CAMERPAY_", "SASPAY_", "GREENAPI_", "WHATSAPP_", "EMAIL_", "SMTP_", "RESEND_", "PAYMENT_",
        "NGROK_", "BACKUP_", "REMINDERS_", "ASSISTANT_", "ONLINE_PAYMENT_", "ASPNETCORE_"
    };

    [GeneratedRegex(@"^\s*([A-Za-z_][A-Za-z0-9_]*)\s*=")]
    private static partial Regex Assignment();

    /// <summary>Message d'erreur (en français, sans valeur) si le fichier n'est pas un .env exploitable, sinon null.</summary>
    public static string? Validate(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return "Le fichier choisi est introuvable.";
        }

        try
        {
            FileInfo info = new(path);
            if (info.Length == 0)
            {
                return "Le fichier est vide.";
            }

            if (info.Length > MaxBytes)
            {
                return "Ce fichier est trop volumineux pour être un fichier .env.";
            }

            byte[] bytes = File.ReadAllBytes(path);
            if (Array.IndexOf(bytes, (byte)0) >= 0)
            {
                return "Ce fichier n'est pas un fichier texte (.env attendu).";
            }

            string[] lines = System.Text.Encoding.UTF8.GetString(bytes).Split('\n');
            int assignments = 0;
            bool known = false;
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0 || line.StartsWith('#'))
                {
                    continue;
                }

                Match match = Assignment().Match(line);
                if (!match.Success)
                {
                    return $"Ligne {i + 1} invalide : chaque ligne doit être de la forme CLE=valeur (ou un commentaire commençant par #).";
                }

                assignments++;
                string key = match.Groups[1].Value;
                known |= KnownPrefixes.Any(p => key.StartsWith(p, StringComparison.OrdinalIgnoreCase));
            }

            if (assignments == 0)
            {
                return "Aucune variable CLE=valeur trouvée dans ce fichier.";
            }

            if (!known)
            {
                return "Ce fichier ne contient aucune variable de Pressing Éclat (PRESSING_ADMIN_PASSWORD, CAMERPAY_..., etc.).";
            }

            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return "Le fichier ne peut pas être lu (" + ex.GetType().Name + ").";
        }
    }

    /// <summary>Copie <paramref name="sourcePath"/> en <c>.env</c> dans <paramref name="installDir"/> sans jamais écraser un .env existant.</summary>
    public static EnvImportResult Import(string? sourcePath, string installDir)
    {
        string? error = Validate(sourcePath);
        if (error is not null)
        {
            return new EnvImportResult(false, error);
        }

        string destination = Path.Combine(installDir, ".env");
        if (File.Exists(destination))
        {
            return new EnvImportResult(false, "Un fichier .env existe déjà dans le dossier d'installation : il n'est jamais écrasé.");
        }

        string temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.Copy(sourcePath!, temporary);
            File.Move(temporary, destination, overwrite: false);
            return new EnvImportResult(true, "Configuration importée.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            try
            {
                File.Delete(temporary);
            }
            catch
            {
                // Sans importance.
            }

            return new EnvImportResult(false, ex is UnauthorizedAccessException
                ? "Le dossier d'installation n'est pas modifiable par ce compte : copiez le fichier .env à la main à côté de PressingEclat.exe."
                : "La copie du fichier .env a échoué (" + ex.GetType().Name + ").");
        }
    }
}
