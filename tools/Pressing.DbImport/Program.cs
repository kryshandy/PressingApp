using Microsoft.EntityFrameworkCore;
using Pressing.Core.Data;
using Pressing.Core.Entities;

namespace Pressing.DbImport;

/// <summary>
/// Reprise d'une base SQLite (ancienne version de Pressing Éclat) vers la base PostgreSQL livrée avec
/// l'application. Les identifiants sont conservés, les séquences sont recalées et les données existantes de la
/// cible ne sont jamais écrasées sans l'option --replace.
///
/// Exemples :
///   Pressing.DbImport.exe
///   Pressing.DbImport.exe --source "C:\...\pressing.db" --target "Host=127.0.0.1;Port=5432;Database=pressing;Username=pressing;Password=..."
///   Pressing.DbImport.exe --replace
/// </summary>
internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        string source = Option(args, "--source") ?? string.Empty;
        if (source.Length == 0)
        {
            source = Environment.GetEnvironmentVariable("PRESSING_SQLITE_PATH") is { Length: > 0 } fromEnv
                ? fromEnv
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Pressing", "pressing.db");
        }

        string targetConnection = Option(args, "--target") ?? string.Empty;
        if (targetConnection.Length == 0)
        {
            targetConnection = Environment.GetEnvironmentVariable("PRESSING_DB_CONNECTION") is { Length: > 0 } connection
                ? connection
                : PressingDatabase.BuildConnectionString();
        }

        bool replace = args.Any(a => a.Equals("--replace", StringComparison.OrdinalIgnoreCase));

        source = Path.GetFullPath(source);
        if (!File.Exists(source))
        {
            Console.Error.WriteLine($"Base SQLite introuvable : {source}");
            return 2;
        }

        Console.WriteLine($"Source SQLite : {source}");
        Console.WriteLine($"Cible         : {Describe(targetConnection)}");

        var sourceOptions = new DbContextOptionsBuilder<PressingDbContext>()
            .UseSqlite($"Data Source={source}")
            .Options;

        var targetOptions = PressingDatabase.CreateOptions(targetConnection);

        await using var from = new PressingDbContext(sourceOptions);
        await using var to = new PressingDbContext(targetOptions);

        await to.Database.MigrateAsync();
        Console.WriteLine("Schéma PostgreSQL à jour.");

        bool hasData = await to.Clients.AnyAsync() || await to.Orders.AnyAsync() || await to.StaffUsers.AnyAsync();
        if (hasData && !replace)
        {
            Console.Error.WriteLine(
                "La base PostgreSQL contient déjà des données. Relancez avec --replace pour la vider avant l'import " +
                "(les données actuelles seront perdues).");
            return 3;
        }

        await using var transaction = await to.Database.BeginTransactionAsync();
        if (replace)
        {
            Console.WriteLine("Purge de la base cible (--replace)...");
            await to.Database.ExecuteSqlRawAsync(
                "TRUNCATE TABLE \"AppSettings\", \"StaffUsers\", \"Clients\", \"Categories\", \"CategoryPrices\", " +
                "\"Promotions\", \"Orders\", \"OrderItems\", \"Payments\", \"Pickups\", \"PickupItems\", " +
                "\"LoyaltyTransactions\", \"EmailMessages\", \"PasswordResetTokens\", \"StaffNotifications\", " +
                "\"AuditLogs\", \"ReminderLogs\", \"CashClosings\", \"Feedbacks\", \"OnlinePayments\", " +
                "\"ItemPhotos\", \"Expenses\" RESTART IDENTITY CASCADE");
        }

        int total = 0;
        // Ordre compatible avec les clés étrangères.
        total += await CopyAsync(from, to, x => x.AppSettings, "AppSettings");
        total += await CopyAsync(from, to, x => x.StaffUsers, "StaffUsers");
        total += await CopyAsync(from, to, x => x.Clients, "Clients");
        total += await CopyAsync(from, to, x => x.Categories, "Categories");
        total += await CopyAsync(from, to, x => x.CategoryPrices, "CategoryPrices");
        total += await CopyAsync(from, to, x => x.Promotions, "Promotions");
        total += await CopyAsync(from, to, x => x.Orders, "Orders");
        total += await CopyAsync(from, to, x => x.OrderItems, "OrderItems");
        total += await CopyAsync(from, to, x => x.Payments, "Payments");
        total += await CopyAsync(from, to, x => x.Pickups, "Pickups");
        total += await CopyAsync(from, to, x => x.PickupItems, "PickupItems");
        total += await CopyAsync(from, to, x => x.LoyaltyTransactions, "LoyaltyTransactions");
        total += await CopyAsync(from, to, x => x.EmailMessages, "EmailMessages");
        total += await CopyAsync(from, to, x => x.PasswordResetTokens, "PasswordResetTokens");
        total += await CopyAsync(from, to, x => x.StaffNotifications, "StaffNotifications");
        total += await CopyAsync(from, to, x => x.AuditLogs, "AuditLogs");
        total += await CopyAsync(from, to, x => x.ReminderLogs, "ReminderLogs");
        total += await CopyAsync(from, to, x => x.CashClosings, "CashClosings");
        total += await CopyAsync(from, to, x => x.Feedbacks, "Feedbacks");
        total += await CopyAsync(from, to, x => x.OnlinePayments, "OnlinePayments");
        total += await CopyAsync(from, to, x => x.ItemPhotos, "ItemPhotos");
        total += await CopyAsync(from, to, x => x.Expenses, "Expenses");

        await ResetSequencesAsync(to);
        await transaction.CommitAsync();

        Console.WriteLine($"Import terminé : {total} ligne(s) copiée(s).");
        Console.WriteLine("Conservez la base SQLite d'origine jusqu'à validation complète de l'application.");
        return 0;
    }

    private static async Task<int> CopyAsync<TEntity>(
        PressingDbContext from, PressingDbContext to, Func<PressingDbContext, DbSet<TEntity>> set, string name)
        where TEntity : class
    {
        List<TEntity> rows = await set(from).AsNoTracking().ToListAsync();
        if (rows.Count == 0)
        {
            Console.WriteLine($"{name,-22} {0,8}");
            return 0;
        }

        set(to).AddRange(rows);
        await to.SaveChangesAsync();
        to.ChangeTracker.Clear();
        Console.WriteLine($"{name,-22} {rows.Count,8}");
        return rows.Count;
    }

    private static async Task ResetSequencesAsync(PressingDbContext to)
    {
        string[] tables =
        [
            "StaffUsers", "Clients", "Categories", "CategoryPrices", "Promotions", "Orders", "OrderItems",
            "Payments", "Pickups", "PickupItems", "LoyaltyTransactions", "EmailMessages", "PasswordResetTokens",
            "StaffNotifications", "AuditLogs", "ReminderLogs", "CashClosings", "Feedbacks", "OnlinePayments",
            "ItemPhotos", "Expenses"
        ];

        foreach (string table in tables)
        {
            // Les noms de tables viennent de la liste ci-dessus (constantes du schéma), pas d'une entrée utilisateur.
#pragma warning disable EF1003
            await to.Database.ExecuteSqlRawAsync(
                $"SELECT setval(pg_get_serial_sequence('\"{table}\"', 'Id'), " +
                $"COALESCE((SELECT MAX(\"Id\") FROM \"{table}\"), 0) + 1, false)");
#pragma warning restore EF1003
        }
    }

    private static string? Option(string[] args, string name)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i].Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return args[i + 1];
            }
        }

        return null;
    }

    private static string Describe(string connectionString)
    {
        var builder = new Npgsql.NpgsqlConnectionStringBuilder(connectionString);
        return $"{builder.Host}:{builder.Port}/{builder.Database} (utilisateur {builder.Username})";
    }
}
