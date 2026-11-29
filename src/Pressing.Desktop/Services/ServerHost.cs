using System.Diagnostics;
using System.Text;
using Pressing.Core.Hosting;

namespace Pressing.Desktop.Services;

/// <summary>État d'un composant du mode serveur (API, site, ngrok).</summary>
public enum ComponentState
{
    /// <summary>Pas démarré (ou arrêté).</summary>
    Stopped,

    /// <summary>Lancé par ce Desktop.</summary>
    Running,

    /// <summary>Déjà en marche avant le lancement du Desktop : il ne sera jamais arrêté par lui.</summary>
    External,

    /// <summary>Le démarrage a échoué.</summary>
    Failed,

    /// <summary>Non activé (ex. NGROK_ENABLED absent).</summary>
    Disabled
}

/// <summary>Résultat du démarrage du serveur : erreur bloquante éventuelle et avertissements non bloquants.</summary>
public sealed record ServerStartResult(bool Ok, string? Error, IReadOnlyList<string> Warnings);

/// <summary>
/// Mode serveur du Desktop : démarre (cachés) l'API, le site web et, si demandé, ngrok ; mémorise les processus qu'il a
/// lui-même lancés et ne tue jamais que ceux-là (par identifiant de processus).
/// </summary>
public sealed class ServerHost
{
    private const string NgrokAddress = NgrokApi.DefaultBaseUrl;

    private readonly int _apiPort;
    private readonly int _webPort;
    private readonly string _installDir;
    private readonly List<(string Name, Process Process, int Pid)> _owned = new();
    private readonly object _logLock = new();
    private string? _logDir;

    public ServerHost(int apiPort, int webPort, string? installDir = null)
    {
        _apiPort = apiPort;
        _webPort = webPort;
        _installDir = installDir ?? InstallDirectory;
    }

    /// <summary>Instance du poste en mode serveur (null en mode client) ; lue par la carte « Serveur et webhooks ».</summary>
    public static ServerHost? Current { get; set; }

    public ComponentState Api { get; private set; } = ComponentState.Stopped;

    public ComponentState Web { get; private set; } = ComponentState.Stopped;

    public ComponentState Ngrok { get; private set; } = ComponentState.Disabled;

    /// <summary>Adresse publique https du tunnel ngrok (null sans tunnel).</summary>
    public string? PublicUrl { get; private set; }

    public int ApiPort => _apiPort;

    public int WebPort => _webPort;

    public string? LogDirectory => _logDir;

    /// <summary>Vrai si au moins un processus lancé par ce Desktop tourne encore.</summary>
    public bool OwnsRunningProcesses => _owned.Any(o => !SafeExited(o.Process));

    public static string InstallDirectory
    {
        get
        {
            string? path = Environment.ProcessPath;
            string? dir = path is null ? null : Path.GetDirectoryName(path);
            return dir ?? AppContext.BaseDirectory;
        }
    }

    public static bool NgrokRequested =>
        string.Equals(Environment.GetEnvironmentVariable("NGROK_ENABLED")?.Trim(), "true", StringComparison.OrdinalIgnoreCase);

    // ---- Démarrage -------------------------------------------------------------------------------
    public async Task<ServerStartResult> StartAsync(IProgress<string>? progress = null, CancellationToken ct = default)
    {
        List<string> warnings = new();
        using HttpClient http = new() { Timeout = TimeSpan.FromSeconds(3) };
        PrepareLogDirectory();

        bool apiAlready = await IsApiHealthyAsync(http, ct);
        Ngrok = NgrokRequested ? ComponentState.Stopped : ComponentState.Disabled;

        // 1. ngrok AVANT l'API : l'adresse publique est transmise à l'API au démarrage (PRESSING_PUBLIC_WEBHOOK_URL).
        string? webhookUrl = null;
        if (NgrokRequested)
        {
            progress?.Report("Ouverture du tunnel ngrok…");
            if (apiAlready)
            {
                warnings.Add("L'API tournait déjà : l'adresse ngrok ne peut pas lui être transmise. Arrêtez l'API puis relancez le Desktop.");
                Ngrok = ComponentState.Stopped;
            }
            else
            {
                (webhookUrl, string? ngrokWarning) = await StartNgrokAsync(http, ct);
                if (ngrokWarning is not null)
                {
                    warnings.Add(ngrokWarning);
                }
            }
        }

        // 2. API
        if (apiAlready)
        {
            Api = ComponentState.External;
        }
        else
        {
            progress?.Report("Démarrage de l'API…");
            string? apiExe = FindExe("Pressing.Api", "api", "Pressing.Api");
            if (apiExe is null)
            {
                Api = ComponentState.Failed;
                return new ServerStartResult(false, "L'API est introuvable : le dossier « api » doit se trouver à côté de l'application.", warnings);
            }

            Dictionary<string, string?> env = new() { ["PRESSING_PUBLIC_WEBHOOK_URL"] = webhookUrl };
            Process? api = Launch("api", apiExe, $"--urls http://0.0.0.0:{_apiPort}", env);
            if (api is null)
            {
                Api = ComponentState.Failed;
                return new ServerStartResult(false, "Impossible de lancer l'API (voir le dossier logs).", warnings);
            }

            bool ready = await WaitAsync(() => IsApiHealthyAsync(http, ct), api, TimeSpan.FromSeconds(120), ct);
            if (!ready)
            {
                Api = ComponentState.Failed;
                string reason = SafeExited(api)
                    ? "L'API s'est arrêtée au démarrage."
                    : "L'API ne répond pas après 2 minutes.";
                return new ServerStartResult(false, $"{reason} Consultez {Path.Combine(_logDir ?? "logs", "api.log")}.", warnings);
            }

            Api = ComponentState.Running;
        }

        // 3. Site web
        if (await IsWebUpAsync(http, ct))
        {
            Web = ComponentState.External;
        }
        else
        {
            progress?.Report("Démarrage du site web…");
            string? webExe = FindExe("Pressing.Web", "web", "Pressing.Web");
            if (webExe is null)
            {
                Web = ComponentState.Failed;
                warnings.Add("Le site web est introuvable (dossier « web ») : seul le Desktop est utilisable.");
            }
            else
            {
                Dictionary<string, string?> env = new() { ["PRESSING_PUBLIC_API_URL"] = $"http://127.0.0.1:{_apiPort}" };
                Process? web = Launch("web", webExe, $"--urls http://0.0.0.0:{_webPort}", env);
                bool ready = web is not null && await WaitAsync(() => IsWebUpAsync(http, ct), web, TimeSpan.FromSeconds(60), ct);
                if (ready)
                {
                    Web = ComponentState.Running;
                }
                else
                {
                    Web = ComponentState.Failed;
                    warnings.Add($"Le site web n'a pas démarré (voir {Path.Combine(_logDir ?? "logs", "web.log")}) ; le Desktop reste utilisable.");
                }
            }
        }

        return new ServerStartResult(true, null, warnings);
    }

    private async Task<(string? Url, string? Warning)> StartNgrokAsync(HttpClient http, CancellationToken ct)
    {
        string? exe = FindNgrok();
        if (exe is null)
        {
            return (null, "ngrok.exe est introuvable (dossier de l'application ou PATH) : les webhooks ne seront pas reçus. " +
                          "L'application fonctionne ; les paiements sont vérifiés par relecture du statut.");
        }

        // Une interface ngrok déjà ouverte : on réutilise son tunnel s'il vise notre port, sans y toucher.
        string? existing = await TryReadTunnelAsync(http, ct);
        if (existing is not null)
        {
            Ngrok = ComponentState.External;
            PublicUrl = existing;
            return (existing, null);
        }

        if (await IsLocalPortOpenAsync(4040))
        {
            return (null, "Un autre ngrok occupe déjà l'interface locale (port 4040) sans tunnel vers l'API : arrêtez-le puis relancez le Desktop.");
        }

        Process? process = Launch("ngrok", exe, $"http {_apiPort} --log=stdout", null);
        if (process is null)
        {
            Ngrok = ComponentState.Failed;
            return (null, "ngrok n'a pas pu être lancé (voir logs\\ngrok.log).");
        }

        string? url = await NgrokApi.WaitForPublicUrlAsync(http, NgrokAddress, TimeSpan.FromSeconds(30), _apiPort, () => SafeExited(process), ct);
        if (url is null)
        {
            Ngrok = ComponentState.Failed;
            bool exited = SafeExited(process);
            Kill("ngrok");
            string hint = HasNgrokToken()
                ? "Consultez logs\\ngrok.log."
                : "Aucun jeton ngrok trouvé : exécutez « ngrok config add-authtoken <jeton> » ou renseignez NGROK_AUTHTOKEN dans le .env.";
            return (null, $"ngrok {(exited ? "s'est arrêté" : "n'a pas ouvert de tunnel")} : les webhooks ne seront pas reçus. {hint} " +
                          "L'application fonctionne ; les paiements sont vérifiés par relecture du statut.");
        }

        Ngrok = ComponentState.Running;
        PublicUrl = url;
        return (url, null);
    }

    private async Task<string?> TryReadTunnelAsync(HttpClient http, CancellationToken ct)
    {
        try
        {
            string json = await http.GetStringAsync(NgrokAddress + "/api/tunnels", ct);
            return NgrokApi.ParsePublicUrl(json, _apiPort);
        }
        catch
        {
            return null;
        }
    }

    // ---- Arrêt ------------------------------------------------------------------------------------
    /// <summary>Arrête, par identifiant de processus, uniquement ce que ce Desktop a lancé. Renvoie les noms arrêtés.</summary>
    public IReadOnlyList<string> StopOwned()
    {
        List<string> stopped = new();
        foreach ((string name, Process process, int pid) in _owned.ToList())
        {
            try
            {
                if (!process.HasExited && process.Id == pid)
                {
                    process.Kill(entireProcessTree: true);
                    process.WaitForExit(8000);
                    stopped.Add(name);
                }
            }
            catch
            {
                // Déjà arrêté : rien à faire.
            }
        }

        _owned.Clear();
        if (Api == ComponentState.Running) Api = ComponentState.Stopped;
        if (Web == ComponentState.Running) Web = ComponentState.Stopped;
        if (Ngrok == ComponentState.Running) Ngrok = ComponentState.Stopped;
        return stopped;
    }

    private void Kill(string name)
    {
        foreach ((string n, Process process, int pid) in _owned.Where(o => o.Name == name).ToList())
        {
            try
            {
                if (!process.HasExited && process.Id == pid)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            catch
            {
                // Sans importance.
            }

            _owned.RemoveAll(o => o.Pid == pid);
        }
    }

    // ---- Processus ------------------------------------------------------------------------------
    private Process? Launch(string name, string exe, string arguments, IDictionary<string, string?>? env)
    {
        try
        {
            ProcessStartInfo info = new(exe, arguments)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
                WorkingDirectory = Path.GetDirectoryName(exe)!
            };
            if (env is not null)
            {
                foreach ((string key, string? value) in env)
                {
                    if (value is null)
                    {
                        continue;
                    }

                    info.Environment[key] = value;
                }
            }

            Process process = new() { StartInfo = info, EnableRaisingEvents = true };
            string logPath = Path.Combine(_logDir ?? Path.GetTempPath(), name + ".log");
            DataReceivedEventHandler handler = (_, e) =>
            {
                if (e.Data is null)
                {
                    return;
                }

                try
                {
                    lock (_logLock)
                    {
                        File.AppendAllText(logPath, e.Data + Environment.NewLine);
                    }
                }
                catch
                {
                    // Journal indisponible : sans importance.
                }
            };
            process.OutputDataReceived += handler;
            process.ErrorDataReceived += handler;
            process.Start();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            _owned.Add((name, process, process.Id));
            return process;
        }
        catch (Exception ex)
        {
            AppendLog(name, "Lancement impossible : " + ex.Message);
            return null;
        }
    }

    private void AppendLog(string name, string message)
    {
        try
        {
            lock (_logLock)
            {
                File.AppendAllText(Path.Combine(_logDir ?? Path.GetTempPath(), name + ".log"), message + Environment.NewLine);
            }
        }
        catch
        {
            // Sans importance.
        }
    }

    private void PrepareLogDirectory()
    {
        foreach (string candidate in new[]
                 {
                     Path.Combine(_installDir, "logs"),
                     Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PressingEclat", "logs")
                 })
        {
            try
            {
                Directory.CreateDirectory(candidate);
                string probe = Path.Combine(candidate, ".ecriture");
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
                _logDir = candidate;
                return;
            }
            catch
            {
                // Dossier non inscriptible (Program Files) : on essaie le suivant.
            }
        }
    }

    private static bool SafeExited(Process process)
    {
        try
        {
            return process.HasExited;
        }
        catch
        {
            return true;
        }
    }

    // ---- Recherche des exécutables ----------------------------------------------------------------
    /// <summary>api\Pressing.Api.exe à côté de l'exe, sinon (développement) la sortie de compilation du dépôt.</summary>
    public string? FindExe(string exeName, string folder, string project)
    {
        string file = exeName + ".exe";
        foreach (string baseDir in new[] { _installDir, Path.GetFullPath(Path.Combine(_installDir, "..")) })
        {
            string candidate = Path.Combine(baseDir, folder, file);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        DirectoryInfo? dir = new(_installDir);
        for (int depth = 0; dir is not null && depth < 8; depth++, dir = dir.Parent)
        {
            string src = Path.Combine(dir.FullName, "src", project, "bin");
            if (!Directory.Exists(src))
            {
                continue;
            }

            string? best = new[] { "Release", "Debug" }
                .SelectMany(cfg => Directory.Exists(Path.Combine(src, cfg))
                    ? Directory.EnumerateFiles(Path.Combine(src, cfg), file, SearchOption.AllDirectories)
                    : Enumerable.Empty<string>())
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault();
            if (best is not null)
            {
                return best;
            }
        }

        return null;
    }

    public string? FindNgrok()
    {
        string local = Path.Combine(_installDir, "ngrok.exe");
        if (File.Exists(local))
        {
            return local;
        }

        foreach (string dir in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                string candidate = Path.Combine(dir.Trim().Trim('"'), "ngrok.exe");
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
            catch
            {
                // Entrée du PATH invalide.
            }
        }

        return null;
    }

    /// <summary>Vrai si un jeton ngrok est visible (variable NGROK_AUTHTOKEN ou fichier de configuration existant).</summary>
    public static bool HasNgrokToken()
    {
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("NGROK_AUTHTOKEN")))
        {
            return true;
        }

        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        List<string> files = new()
        {
            Path.Combine(local, "ngrok", "ngrok.yml"),
            Path.Combine(roaming, "ngrok", "ngrok.yml"),
            Path.Combine(home, ".config", "ngrok", "ngrok.yml"),
            Path.Combine(home, ".ngrok2", "ngrok.yml")
        };
        try
        {
            string packages = Path.Combine(local, "Packages");
            if (Directory.Exists(packages))
            {
                foreach (string package in Directory.EnumerateDirectories(packages, "*ngrok*"))
                {
                    files.Add(Path.Combine(package, "LocalCache", "Local", "ngrok", "ngrok.yml"));
                }
            }
        }
        catch
        {
            // Dossier illisible.
        }

        foreach (string file in files)
        {
            try
            {
                if (File.Exists(file) && File.ReadLines(file).Any(l => l.TrimStart().StartsWith("authtoken:", StringComparison.OrdinalIgnoreCase)))
                {
                    return true;
                }
            }
            catch
            {
                // Fichier illisible.
            }
        }

        return false;
    }

    // ---- Sondes ----------------------------------------------------------------------------------
    private async Task<bool> IsApiHealthyAsync(HttpClient http, CancellationToken ct)
    {
        try
        {
            using HttpResponseMessage response = await http.GetAsync($"http://127.0.0.1:{_apiPort}/api/health", ct);
            return response.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    private async Task<bool> IsWebUpAsync(HttpClient http, CancellationToken ct)
    {
        try
        {
            using HttpResponseMessage response = await http.GetAsync($"http://127.0.0.1:{_webPort}/", ct);
            return (int)response.StatusCode < 500;
        }
        catch
        {
            return false;
        }
    }

    private static async Task<bool> IsLocalPortOpenAsync(int port)
    {
        try
        {
            using System.Net.Sockets.TcpClient client = new();
            using CancellationTokenSource timeout = new(TimeSpan.FromMilliseconds(800));
            await client.ConnectAsync("127.0.0.1", port, timeout.Token);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static async Task<bool> WaitAsync(Func<Task<bool>> probe, Process process, TimeSpan timeout, CancellationToken ct)
    {
        DateTime limit = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < limit && !ct.IsCancellationRequested)
        {
            if (await probe())
            {
                return true;
            }

            if (SafeExited(process))
            {
                return false;
            }

            await Task.Delay(500, CancellationToken.None);
        }

        return false;
    }
}
