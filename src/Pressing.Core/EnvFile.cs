namespace Pressing.Core;

public static class EnvFile
{
    /// <summary>Fichier .env chargé au démarrage (null si aucun) : c'est lui que l'écran « Intégrations » met à jour.</summary>
    public static string? LoadedPath { get; private set; }

    /// <summary>
    /// Fichier .env à mettre à jour : PRESSING_ENV_FILE s'il est défini, sinon celui chargé au démarrage, sinon le
    /// dossier d'installation (parent du dossier api\) ou le dossier courant.
    /// </summary>
    public static string ResolveWritablePath()
    {
        if (Environment.GetEnvironmentVariable("PRESSING_ENV_FILE") is { Length: > 0 } explicitPath) return Path.GetFullPath(explicitPath);
        if (LoadedPath is not null) return LoadedPath;
        DirectoryInfo baseDir = new(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar));
        bool installed = string.Equals(baseDir.Name, "api", StringComparison.OrdinalIgnoreCase) && baseDir.Parent is not null;
        return Path.Combine(installed ? baseDir.Parent!.FullName : Directory.GetCurrentDirectory(), ".env");
    }

    public static void Load(string? startDirectory = null)
    {
        try
        {
            // Fichier imposé (tests, installation particulière) : lui seul, sans recherche dans les dossiers parents.
            if (startDirectory is null && Environment.GetEnvironmentVariable("PRESSING_ENV_FILE") is { Length: > 0 } explicitPath)
            {
                if (File.Exists(explicitPath)) LoadFile(Path.GetFullPath(explicitPath));
                return;
            }

            if (!TryLoadFrom(startDirectory ?? Directory.GetCurrentDirectory()) && startDirectory is null)
            {
                // Service Windows : le répertoire courant est C:\Windows\System32. On remonte alors depuis le
                // dossier de l'application (dist\<version>\api\ → .env du dossier d'installation).
                TryLoadFrom(AppContext.BaseDirectory);
            }
        }
        catch
        {
            // Une configuration absente ne doit jamais empêcher le démarrage.
        }
    }

    private static bool TryLoadFrom(string startDirectory)
    {
        DirectoryInfo? directory = new(startDirectory);
        for (int depth = 0; directory != null && depth < 10; depth++, directory = directory.Parent)
        {
            string path = Path.Combine(directory.FullName, ".env");
            if (File.Exists(path))
            {
                LoadFile(path);
                return true;
            }
        }

        return false;
    }

    public static void LoadFile(string path)
    {
        LoadedPath = Path.GetFullPath(path);
        foreach (string rawLine in File.ReadAllLines(path))
        {
            string line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            int separator = line.IndexOf('=');
            if (separator <= 0)
            {
                continue;
            }

            string key = line[..separator].Trim();
            string value = line[(separator + 1)..].Trim();
            if (value.Length >= 2 && ((value[0] == '"' && value[^1] == '"') || (value[0] == '\'' && value[^1] == '\'')))
            {
                value = value[1..^1];
            }

            if (Environment.GetEnvironmentVariable(key) is null)
            {
                Environment.SetEnvironmentVariable(key, value);
            }
        }
    }
}
