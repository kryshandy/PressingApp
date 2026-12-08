using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Npgsql;
using Pressing.Core.Data;
using Pressing.Core.Entities;

namespace Pressing.DbImport;

/// <summary>
/// Reprise d'une base SQLite (ancienne version de Pressing Éclat) vers la base PostgreSQL livrée avec
/// l'application. Les identifiants sont conservés, les séquences sont recalées et les données existantes de la
/// cible ne sont jamais écrasées sans l'option --replace.
///
/// Les anciennes bases SQLite n'ont pas forcément toutes les tables ni toutes les colonnes du schéma actuel :
/// l'import ne lit que ce qui existe dans la source et laisse les nouveautés à leur valeur par défaut.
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
            await TruncateAllTablesAsync(to);
        }

        int total = 0;
        // Ordre compatible avec les clés étrangères. Les tables absentes de l'ancienne base sont ignorées.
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
        IEntityType entityType = to.Model.FindEntityType(typeof(TEntity))
            ?? throw new InvalidOperationException($"Type {typeof(TEntity).Name} absent du modèle PostgreSQL.");
        string tableName = entityType.GetTableName()
            ?? throw new InvalidOperationException($"Table absente pour {typeof(TEntity).Name}.");

        if (!await SourceTableExistsAsync(from, tableName))
        {
            Console.WriteLine($"{name,-22} {0,8}  (table absente de la source)");
            return 0;
        }

        HashSet<string> sourceColumns = await GetSourceColumnsAsync(from, tableName);
        List<IProperty> properties = entityType.GetProperties()
            .Where(p => p.GetColumnName() is not null)
            .ToList();

        var selectList = new List<string>(properties.Count);
        foreach (IProperty property in properties)
        {
            string column = property.GetColumnName()!;
            selectList.Add(sourceColumns.Contains(column)
                ? $"\"{column}\""
                : $"{DefaultSqlLiteral(property)} AS \"{column}\"");
        }

        // La source peut être plus ancienne que le modèle : on complète les colonnes manquantes avec des
        // valeurs neutres pour qu'EF puisse matérialiser l'entité sans erreur de schéma.
        string sql = $"SELECT {string.Join(", ", selectList)} FROM \"{tableName}\"";
        List<TEntity> rows;
        try
        {
            rows = await set(from).FromSqlRaw(sql).AsNoTracking().ToListAsync();
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Lecture de la table SQLite « {tableName} » impossible.", ex);
        }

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

    private static async Task<bool> SourceTableExistsAsync(PressingDbContext source, string tableName)
    {
        DbConnection connection = source.Database.GetDbConnection();
        bool opened = connection.State != ConnectionState.Open;
        if (opened)
        {
            await connection.OpenAsync();
        }

        try
        {
            await using DbCommand command = connection.CreateCommand();
            command.CommandText = "SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = $name LIMIT 1";
            DbParameter parameter = command.CreateParameter();
            parameter.ParameterName = "$name";
            parameter.Value = tableName;
            command.Parameters.Add(parameter);
            return await command.ExecuteScalarAsync() is not null;
        }
        finally
        {
            if (opened)
            {
                await connection.CloseAsync();
            }
        }
    }

    private static async Task<HashSet<string>> GetSourceColumnsAsync(PressingDbContext source, string tableName)
    {
        var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        DbConnection connection = source.Database.GetDbConnection();
        bool opened = connection.State != ConnectionState.Open;
        if (opened)
        {
            await connection.OpenAsync();
        }

        try
        {
            await using DbCommand command = connection.CreateCommand();
            command.CommandText = $"PRAGMA table_info(\"{tableName.Replace("\"", "\"\"")}\")";
            await using DbDataReader reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                columns.Add(reader.GetString(1));
            }
        }
        finally
        {
            if (opened)
            {
                await connection.CloseAsync();
            }
        }

        return columns;
    }

    private static string DefaultSqlLiteral(IProperty property)
    {
        Type clrType = Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType;
        bool nullable = property.IsNullable || Nullable.GetUnderlyingType(property.ClrType) is not null;
        if (nullable)
        {
            return "NULL";
        }

        if (clrType == typeof(string))
        {
            return "''";
        }

        if (clrType == typeof(bool))
        {
            return "0";
        }

        if (clrType == typeof(DateTime))
        {
            return "'0001-01-01 00:00:00'";
        }

        if (clrType == typeof(DateTimeOffset))
        {
            return "'0001-01-01 00:00:00+00:00'";
        }

        if (clrType == typeof(Guid))
        {
            return "'00000000-0000-0000-0000-000000000000'";
        }

        if (clrType == typeof(byte[]))
        {
            return "X''";
        }

        return "0";
    }

    private static async Task TruncateAllTablesAsync(PressingDbContext target)
    {
        List<string> tables = await ReadStringsAsync(
            target,
            "SELECT tablename FROM pg_tables WHERE schemaname = 'public' AND tablename <> '__EFMigrationsHistory'");
        if (tables.Count == 0)
        {
            return;
        }

        string list = string.Join(", ", tables.Select(QuoteIdentifier));
        // Les noms de tables viennent de pg_tables (schéma), pas d'une entrée utilisateur.
#pragma warning disable EF1002
        await target.Database.ExecuteSqlRawAsync($"TRUNCATE TABLE {list} RESTART IDENTITY CASCADE");
#pragma warning restore EF1002
    }

    private static async Task ResetSequencesAsync(PressingDbContext target)
    {
        var columns = new List<(string Table, string Column)>();
        DbConnection connection = target.Database.GetDbConnection();
        bool opened = connection.State != ConnectionState.Open;
        if (opened)
        {
            await connection.OpenAsync();
        }

        try
        {
            await using DbCommand command = connection.CreateCommand();
            command.CommandText = @"
                SELECT table_name, column_name
                FROM information_schema.columns
                WHERE table_schema = 'public'
                  AND is_identity = 'YES'
                  AND table_name <> '__EFMigrationsHistory'
                ORDER BY table_name, column_name";
            await using DbDataReader reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                columns.Add((reader.GetString(0), reader.GetString(1)));
            }
        }
        finally
        {
            if (opened)
            {
                await connection.CloseAsync();
            }
        }

        foreach ((string table, string column) in columns)
        {
            string quotedTable = QuoteIdentifier(table);
            string quotedColumn = QuoteIdentifier(column);
            // Les identifiants viennent de information_schema (noms du schéma), jamais d'une saisie libre.
#pragma warning disable EF1003
            await target.Database.ExecuteSqlRawAsync(
                $"SELECT setval(pg_get_serial_sequence(@table, @column), " +
                $"COALESCE((SELECT MAX({quotedColumn}) FROM {quotedTable}), 0) + 1, false)",
                new NpgsqlParameter("table", quotedTable),
                new NpgsqlParameter("column", column));
#pragma warning restore EF1003
        }
    }

    private static async Task<List<string>> ReadStringsAsync(PressingDbContext context, string sql)
    {
        var values = new List<string>();
        DbConnection connection = context.Database.GetDbConnection();
        bool opened = connection.State != ConnectionState.Open;
        if (opened)
        {
            await connection.OpenAsync();
        }

        try
        {
            await using DbCommand command = connection.CreateCommand();
            command.CommandText = sql;
            await using DbDataReader reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                values.Add(reader.GetString(0));
            }
        }
        finally
        {
            if (opened)
            {
                await connection.CloseAsync();
            }
        }

        return values;
    }

    private static string QuoteIdentifier(string identifier) =>
        "\"" + identifier.Replace("\"", "\"\"") + "\"";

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
        var builder = new NpgsqlConnectionStringBuilder(connectionString);
        return $"{builder.Host}:{builder.Port}/{builder.Database} (utilisateur {builder.Username})";
    }
}
