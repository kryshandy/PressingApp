using System.Diagnostics;
using System.Net.Sockets;
using Microsoft.Extensions.Logging;
using MySqlConnector;
using Pressing.Core.Options;

namespace Pressing.Core.Data;

public static class EmbeddedMySql
{
    private static bool _startedByUs;

    public static async Task EnsureRunningAsync(PressingDatabaseOptions o, ILogger log, CancellationToken ct = default)
    {
        if (!o.MySqlEmbedded) return;

        if (await IsPortOpenAsync(o.MySqlHost, o.MySqlPort, ct))
        {
            log.LogInformation("MySQL répond déjà sur le port {Port} : on le réutilise.", o.MySqlPort);
            return;
        }

        string mysqld = Path.Combine(o.MySqlHome, "bin", "mysqld.exe");
        if (!File.Exists(mysqld))
            throw new FileNotFoundException("mysqld.exe introuvable : placez MySQL dans le dossier « mysql » du projet.", mysqld);

        bool firstRun = !Directory.Exists(Path.Combine(o.MySqlDataDir, "mysql"));
        Directory.CreateDirectory(o.MySqlDataDir);

        if (firstRun)
        {
            log.LogInformation("Première utilisation : initialisation de MySQL (peut durer 30 s)…");
            var init = new ProcessStartInfo(mysqld) { UseShellExecute = false, CreateNoWindow = true };
            foreach (string a in new[] { "--no-defaults", "--initialize-insecure", $"--basedir={o.MySqlHome}", $"--datadir={o.MySqlDataDir}" })
                init.ArgumentList.Add(a);
            using Process initProc = Process.Start(init)!;
            await initProc.WaitForExitAsync(ct);
            if (initProc.ExitCode != 0)
                throw new InvalidOperationException("L'initialisation de MySQL a échoué (voir mysql-data\\*.err). Supprimez le dossier mysql-data et relancez.");
        }

        var psi = new ProcessStartInfo(mysqld) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = o.MySqlHome };
        foreach (string a in new[]
        {
            "--no-defaults",
            $"--basedir={o.MySqlHome}",
            $"--datadir={o.MySqlDataDir}",
            $"--port={o.MySqlPort}",
            "--bind-address=127.0.0.1",          // jamais visible depuis le réseau
            "--mysqlx=OFF",                      // protocole inutile
            "--skip-log-bin",                    // sinon MySQL 8 écrit un journal binaire qui grossit sans fin
            "--character-set-server=utf8mb4",
            "--innodb-buffer-pool-size=128M",
            "--max-connections=50",
            $"--log-error={Path.Combine(o.MySqlDataDir, "mysql-error.log")}"
        }) psi.ArgumentList.Add(a);

        Process server = Process.Start(psi) ?? throw new InvalidOperationException("Impossible de lancer mysqld.exe.");
        _startedByUs = true;

        DateTime limit = DateTime.UtcNow.AddSeconds(120);
        while (!await IsPortOpenAsync(o.MySqlHost, o.MySqlPort, ct))
        {
            if (server.HasExited) throw new InvalidOperationException("mysqld s'est arrêté au démarrage (voir mysql-data\\mysql-error.log).");
            if (DateTime.UtcNow > limit) throw new TimeoutException("MySQL ne répond pas après 2 minutes.");
            await Task.Delay(500, ct);
        }

        if (firstRun) await BootstrapAsync(o, ct);
        log.LogInformation("MySQL embarqué démarré sur 127.0.0.1:{Port}.", o.MySqlPort);
    }

    // Après --initialize-insecure, root n'a pas de mot de passe : on crée la base, l'utilisateur, et on verrouille root.
    private static async Task BootstrapAsync(PressingDatabaseOptions o, CancellationToken ct)
    {
        string root = new MySqlConnectionStringBuilder
        {
            Server = o.MySqlHost, Port = (uint)o.MySqlPort, UserID = "root", Password = ""
        }.ToString();

        await using var c = new MySqlConnection(root);
        await c.OpenAsync(ct);
        string pwd = o.MySqlPassword.Replace("'", "''");
        foreach (string sql in new[]
        {
            $"CREATE DATABASE IF NOT EXISTS `{o.MySqlDatabase}` CHARACTER SET utf8mb4",
            $"CREATE USER IF NOT EXISTS '{o.MySqlUser}'@'localhost' IDENTIFIED BY '{pwd}'",
            $"GRANT ALL PRIVILEGES ON `{o.MySqlDatabase}`.* TO '{o.MySqlUser}'@'localhost'",
            $"ALTER USER 'root'@'localhost' IDENTIFIED BY '{pwd}'"
        })
        {
            await using var cmd = c.CreateCommand();
            cmd.CommandText = sql;
            await cmd.ExecuteNonQueryAsync(ct);
        }
    }

    // Arrêt propre : MySQL termine ses écritures au lieu d'être tué.
    public static void StopIfStarted(PressingDatabaseOptions o)
    {
        if (!_startedByUs) return;
        try
        {
            string root = new MySqlConnectionStringBuilder
            {
                Server = o.MySqlHost, Port = (uint)o.MySqlPort, UserID = "root", Password = o.MySqlPassword
            }.ToString();
            using var c = new MySqlConnection(root);
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "SHUTDOWN";
            cmd.ExecuteNonQuery();
        }
        catch { /* déjà arrêté */ }
    }

    private static async Task<bool> IsPortOpenAsync(string host, int port, CancellationToken ct)
    {
        try
        {
            using var tcp = new TcpClient();
            await tcp.ConnectAsync(host, port, ct);
            return true;
        }
        catch { return false; }
    }
}

public static class MySqlBackup
{
    // Sauvegarde = fichier .sql produit par mysqldump (livré avec MySQL).
    public static async Task DumpAsync(PressingDatabaseOptions o, string targetFile, CancellationToken ct = default)
    {
        string exe = Path.Combine(o.MySqlHome, "bin", "mysqldump.exe");
        if (!File.Exists(exe)) throw new FileNotFoundException("mysqldump.exe introuvable.", exe);

        var psi = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
        psi.Environment["MYSQL_PWD"] = o.MySqlPassword;   // évite le mot de passe dans la ligne de commande
        foreach (string a in new[]
        {
            "--no-defaults", $"--host={o.MySqlHost}", $"--port={o.MySqlPort}", $"--user={o.MySqlUser}",
            "--single-transaction", "--routines", "--triggers", "--no-tablespaces",
            "--default-character-set=utf8mb4", $"--result-file={targetFile}", o.MySqlDatabase
        }) psi.ArgumentList.Add(a);

        using Process p = Process.Start(psi) ?? throw new InvalidOperationException("mysqldump n'a pas démarré.");
        string err = await p.StandardError.ReadToEndAsync(ct);
        await p.WaitForExitAsync(ct);
        if (p.ExitCode != 0)
        {
            try { File.Delete(targetFile); } catch { }
            throw new InvalidOperationException("mysqldump a échoué : " + err);
        }
    }

    // mysqldump termine un fichier complet par « -- Dump completed » : s'il manque, la sauvegarde est tronquée.
    public static Task<bool> CheckAsync(string file, CancellationToken ct = default)
    {
        try
        {
            using var fs = File.OpenRead(file);
            int len = (int)Math.Min(fs.Length, 1024);
            fs.Seek(-len, SeekOrigin.End);
            byte[] buf = new byte[len];
            fs.ReadExactly(buf, 0, len);
            return Task.FromResult(System.Text.Encoding.UTF8.GetString(buf).Contains("Dump completed"));
        }
        catch { return Task.FromResult(false); }
    }
}