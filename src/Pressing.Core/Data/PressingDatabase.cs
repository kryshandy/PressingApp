using Microsoft.EntityFrameworkCore;
using Npgsql;
using Pressing.Core.Options;

namespace Pressing.Core.Data;

/// <summary>
/// Configuration de la base PostgreSQL : la chaîne de connexion vient de PRESSING_DB_CONNECTION
/// (ou des variables PRESSING_DB_HOST/PORT/NAME/USER/PASSWORD), le serveur étant installé localement
/// par l'installateur de Pressing Éclat.
/// </summary>
public static class PressingDatabase
{
    public const string DefaultHost = "127.0.0.1";
    public const int DefaultPort = 5432;
    public const string DefaultDatabase = "pressing";
    public const string DefaultUsername = "pressing";

    static PressingDatabase()
    {
        // Toute l'application utilise DateTime.Now (heure locale). On conserve donc le mapping Npgsql
        // historique « timestamp without time zone » : sans ce commutateur, Npgsql 6+ refuse un DateTime
        // de Kind Local sur timestamptz et l'application ne pourrait plus démarrer.
        AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);
    }

    public static PressingDatabaseOptions ResolveOptions(string? contentRoot = null)
    {
        string dataDirectory = Env("PRESSING_DATA_DIR")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Pressing");

        if (!Path.IsPathRooted(dataDirectory))
        {
            dataDirectory = Path.GetFullPath(Path.Combine(contentRoot ?? Directory.GetCurrentDirectory(), dataDirectory));
        }

        string backupPath = Env("PRESSING_BACKUP_PATH") ?? Path.Combine(dataDirectory, "Backups");
        if (!Path.IsPathRooted(backupPath))
        {
            backupPath = Path.GetFullPath(Path.Combine(contentRoot ?? Directory.GetCurrentDirectory(), backupPath));
        }

        string connectionString = Env("PRESSING_DB_CONNECTION") ?? BuildConnectionString();

        return new PressingDatabaseOptions
        {
            ConnectionString = connectionString,
            DataDirectory = dataDirectory,
            BackupPath = backupPath,
            SeedDemoData = ReadBool("PRESSING_SEED_DEMO", true),
            AdminUsername = Env("PRESSING_ADMIN_USERNAME") ?? "admin",
            AdminPassword = Env("PRESSING_ADMIN_PASSWORD") ?? "Admin@2026!"
        };
    }

    public static string BuildConnectionString(
        string? host = null, int? port = null, string? database = null, string? username = null, string? password = null)
    {
        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = host ?? Env("PRESSING_DB_HOST") ?? DefaultHost,
            Port = port ?? ReadInt("PRESSING_DB_PORT", DefaultPort),
            Database = database ?? Env("PRESSING_DB_NAME") ?? DefaultDatabase,
            Username = username ?? Env("PRESSING_DB_USER") ?? DefaultUsername,
            Password = password ?? Env("PRESSING_DB_PASSWORD") ?? string.Empty,
            ApplicationName = "PressingEclat",
            Timeout = 15,
            CommandTimeout = 60,
            Pooling = true,
            IncludeErrorDetail = false
        };

        return builder.ConnectionString;
    }

    public static DbContextOptions<PressingDbContext> CreateOptions(string connectionString)
    {
        return new DbContextOptionsBuilder<PressingDbContext>()
            .UseNpgsql(connectionString, npgsql =>
            {
                npgsql.MigrationsAssembly(typeof(PressingDbContext).Assembly.GetName().Name);
                npgsql.CommandTimeout(60);
            })
            .EnableSensitiveDataLogging(false)
            .Options;
    }

    /// <summary>Chaîne de connexion vers la base de maintenance « postgres » (création de la base applicative).</summary>
    public static string BuildMaintenanceConnectionString(string connectionString)
    {
        var builder = new NpgsqlConnectionStringBuilder(connectionString)
        {
            Database = "postgres",
            Pooling = false
        };
        return builder.ConnectionString;
    }

    private static string? Env(string name)
    {
        string? value = Environment.GetEnvironmentVariable(name);
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    private static bool ReadBool(string name, bool fallback)
    {
        string? value = Env(name);
        if (value is null) return fallback;
        return value.Equals("true", StringComparison.OrdinalIgnoreCase)
            || value.Equals("1", StringComparison.OrdinalIgnoreCase)
            || value.Equals("yes", StringComparison.OrdinalIgnoreCase);
    }

    private static int ReadInt(string name, int fallback)
    {
        string? value = Env(name);
        return int.TryParse(value, out int parsed) && parsed is > 0 and < 65536 ? parsed : fallback;
    }
}
