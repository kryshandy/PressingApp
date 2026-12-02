namespace Pressing.Desktop.Services;

/// <summary>
/// Identifiant aléatoire et stable de ce poste (%LOCALAPPDATA%\PressingEclat\poste-id.txt), envoyé à la connexion pour
/// le quota de postes de la licence. Il ne contient aucune information sur la machine.
/// </summary>
public static class StationIdentity
{
    private static readonly Lazy<string> Current = new(Load);

    public static string Id => Current.Value;

    public static string Name => Environment.MachineName;

    private static string Load()
    {
        string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PressingEclat", "poste-id.txt");
        try
        {
            if (File.Exists(path))
            {
                string existing = File.ReadAllText(path).Trim();
                if (Guid.TryParse(existing, out _)) return existing;
            }

            string id = Guid.NewGuid().ToString();
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, id);
            return id;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Dossier inaccessible : identifiant de session (le poste reprendra une place à chaque lancement).
            return Guid.NewGuid().ToString();
        }
    }
}
