using System.Diagnostics;
using Npgsql;

namespace Pressing.Core.Data;

/// <summary>
/// Localisation et exécution des outils PostgreSQL (pg_dump, pg_restore) livrés avec le serveur embarqué.
/// Les binaires sont cherchés dans PRESSING_PG_BIN, puis dans le dossier « pgsql\bin » de l'installation
/// (à côté de api\), puis dans le PATH.
/// </summary>
public static class PostgresTools
{
    public record ToolResult(int ExitCode, string StandardOutput, string StandardError)
    {
        public bool Succeeded => ExitCode == 0;
    }

    public static string Require(string executable) =>
        Find(executable) ?? throw new InvalidOperationException(
            $"Outil PostgreSQL introuvable : {executable}. Le serveur livré avec Pressing Éclat doit être installé " +
            "(dossier pgsql\\bin) ou PRESSING_PG_BIN doit pointer vers ses binaires.");

    public static string? Find(string executable)
    {
        string fileName = OperatingSystem.IsWindows() ? executable + ".exe" : executable;

        foreach (string directory in CandidateDirectories())
        {
            string candidate = Path.Combine(directory, fileName);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        string? path = Environment.GetEnvironmentVariable("PATH");
        if (!string.IsNullOrWhiteSpace(path))
        {
            foreach (string entry in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                try
                {
                    string candidate = Path.Combine(entry.Trim().Trim('"'), fileName);
                    if (File.Exists(candidate))
                    {
                        return candidate;
                    }
                }
                catch (ArgumentException)
                {
                    // Entrée de PATH invalide : ignorée.
                }
            }
        }

        return null;
    }

    private static IEnumerable<string> CandidateDirectories()
    {
        string? configured = Environment.GetEnvironmentVariable("PRESSING_PG_BIN");
        if (!string.IsNullOrWhiteSpace(configured))
        {
            yield return Path.GetFullPath(configured.Trim());
        }

        // Arborescence livrée : <installation>\PressingEclat.exe, <installation>\api\Pressing.Api.exe et
        // <installation>\pgsql\bin\*.exe.
        string baseDirectory = AppContext.BaseDirectory;
        foreach (string relative in new[] { "pgsql/bin", "../pgsql/bin", "../../pgsql/bin" })
        {
            yield return Path.GetFullPath(Path.Combine(baseDirectory, relative));
        }
    }

    /// <summary>Paramètres pg_dump/pg_restore déduits de la chaîne de connexion Npgsql.</summary>
    public static IReadOnlyList<string> ConnectionArguments(string connectionString)
    {
        var builder = new NpgsqlConnectionStringBuilder(connectionString);
        var arguments = new List<string>();
        if (!string.IsNullOrWhiteSpace(builder.Host))
        {
            arguments.Add("--host=" + builder.Host);
        }

        if (builder.Port > 0)
        {
            arguments.Add("--port=" + builder.Port);
        }

        if (!string.IsNullOrWhiteSpace(builder.Username))
        {
            arguments.Add("--username=" + builder.Username);
        }

        if (!string.IsNullOrWhiteSpace(builder.Database))
        {
            arguments.Add("--dbname=" + builder.Database);
        }

        return arguments;
    }

    public static string? Password(string connectionString)
    {
        string? password = new NpgsqlConnectionStringBuilder(connectionString).Password;
        return string.IsNullOrEmpty(password) ? null : password;
    }

    public static async Task<ToolResult> RunAsync(
        string executable, IEnumerable<string> arguments, string? password, CancellationToken ct = default)
    {
        var startInfo = new ProcessStartInfo(Require(executable))
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        foreach (string argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        if (!string.IsNullOrEmpty(password))
        {
            startInfo.Environment["PGPASSWORD"] = password;
        }

        startInfo.Environment["PGCONNECT_TIMEOUT"] = "15";

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException($"Impossible de démarrer {executable}.");
        Task<string> standardOutput = process.StandardOutput.ReadToEndAsync(ct);
        Task<string> standardError = process.StandardError.ReadToEndAsync(ct);
        await process.WaitForExitAsync(ct);
        return new ToolResult(process.ExitCode, await standardOutput, await standardError);
    }
}
