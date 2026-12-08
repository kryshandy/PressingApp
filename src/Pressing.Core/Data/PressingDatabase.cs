using System.Security.Cryptography;
using MySqlConnector;
using Pressing.Core.Options;

namespace Pressing.Core.Data;

public static class PressingDatabase
{
    public static PressingDatabaseOptions ResolveOptions(string? contentRoot = null)
    {
        string? envPath = Environment.GetEnvironmentVariable("PRESSING_DB_PATH");
        string defaultRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Pressing");

        string databasePath = !string.IsNullOrWhiteSpace(envPath)
            ? envPath
            : Path.Combine(defaultRoot, "pressing.db");

        if (!Path.IsPathRooted(databasePath))
        {
            databasePath = Path.GetFullPath(Path.Combine(contentRoot ?? Directory.GetCurrentDirectory(), databasePath));
        }

        string? envBackup = Environment.GetEnvironmentVariable("PRESSING_BACKUP_PATH");
        string backupPath = !string.IsNullOrWhiteSpace(envBackup)
            ? envBackup
            : Path.Combine(Path.GetDirectoryName(databasePath) ?? defaultRoot, "Backups");

        if (!Path.IsPathRooted(backupPath))
        {
            backupPath = Path.GetFullPath(Path.Combine(contentRoot ?? Directory.GetCurrentDirectory(), backupPath));
        }

        return new PressingDatabaseOptions
        {
            Path = databasePath,
            BackupPath = backupPath,
            SeedDemoData = ReadBool("PRESSING_SEED_DEMO", true),
            AdminUsername = Environment.GetEnvironmentVariable("PRESSING_ADMIN_USERNAME") ?? "admin",
            AdminPassword = Environment.GetEnvironmentVariable("PRESSING_ADMIN_PASSWORD") ?? "Admin@2026!"
        };
    }

    public static void CompleteMySqlOptions(PressingDatabaseOptions o)
    {
        string dataFolder = Path.GetDirectoryName(Path.GetFullPath(o.Path))!;
        o.MySqlEmbedded = ReadBool("PRESSING_MYSQL_EMBEDDED", true);
        o.MySqlHost = Environment.GetEnvironmentVariable("PRESSING_MYSQL_HOST") ?? "127.0.0.1";
        o.MySqlPort = int.TryParse(Environment.GetEnvironmentVariable("PRESSING_MYSQL_PORT"), out int p) ? p : 3307;
        o.MySqlDatabase = Environment.GetEnvironmentVariable("PRESSING_MYSQL_DATABASE") ?? "pressing";
        o.MySqlUser = Environment.GetEnvironmentVariable("PRESSING_MYSQL_USER") ?? "pressing_app";
        o.MySqlDataDir = Path.Combine(dataFolder, "mysql-data");
        o.MySqlHome = Environment.GetEnvironmentVariable("PRESSING_MYSQL_HOME") ?? FindMysqlHome() ?? string.Empty;
        o.MySqlPassword = Environment.GetEnvironmentVariable("PRESSING_MYSQL_PASSWORD")
            ?? (o.MySqlEmbedded ? GetOrCreateSecret(dataFolder) : string.Empty);
    }

    public static string BuildConnectionString(PressingDatabaseOptions o) =>
        new MySqlConnectionStringBuilder
        {
            Server = o.MySqlHost,
            Port = (uint)o.MySqlPort,
            Database = o.MySqlDatabase,
            UserID = o.MySqlUser,
            Password = o.MySqlPassword,
            CharacterSet = "utf8mb4",
            ConnectionTimeout = 10,
            Pooling = true
        }.ToString();

    // Cherche mysql\bin\mysqld.exe en remontant depuis l'exe : marche en développement ET une fois publié.
    private static string? FindMysqlHome()
    {
        string? dir = AppContext.BaseDirectory;
        for (int i = 0; i < 8 && dir is not null; i++, dir = Path.GetDirectoryName(dir))
        {
            string candidate = Path.Combine(dir, "mysql");
            if (File.Exists(Path.Combine(candidate, "bin", "mysqld.exe"))) return candidate;
        }
        return null;
    }

    // Mot de passe généré une fois, rangé à côté de jwt.key.
    private static string GetOrCreateSecret(string dataFolder)
    {
        string file = Path.Combine(dataFolder, "mysql.pwd");
        if (File.Exists(file))
        {
            string existing = File.ReadAllText(file).Trim();
            if (existing.Length >= 32) return existing;
        }
        Directory.CreateDirectory(dataFolder);
        string pwd = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        File.WriteAllText(file, pwd);
        return pwd;
    }

    public static void EnsureDirectory(string databasePath)
    {
        string? directory = Path.GetDirectoryName(Path.GetFullPath(databasePath));
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }
    }

    private static bool ReadBool(string name, bool fallback)
    {
        string? value = Environment.GetEnvironmentVariable(name);
        if (string.IsNullOrWhiteSpace(value)) return fallback;
        return value.Equals("true", StringComparison.OrdinalIgnoreCase)
            || value.Equals("1", StringComparison.OrdinalIgnoreCase)
            || value.Equals("yes", StringComparison.OrdinalIgnoreCase);
    }
}