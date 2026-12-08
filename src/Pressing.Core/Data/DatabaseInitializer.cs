using Microsoft.EntityFrameworkCore;
using Npgsql;
using Pressing.Core.Options;
using Pressing.Core.Security;

namespace Pressing.Core.Data;

public partial class DatabaseInitializer
{
    private readonly PressingDbContext _db;
    private readonly PressingDatabaseOptions _options;

    public DatabaseInitializer(PressingDbContext db, PressingDatabaseOptions options)
    {
        _db = db;
        _options = options;
    }

    public async Task InitializeAsync(CancellationToken ct = default)
    {
        Directory.CreateDirectory(_options.DataDirectory);

        // Le serveur PostgreSQL est installé et démarré par l'installateur. La base elle-même peut être
        // créée ici si le rôle applicatif en a le droit (utile en développement et sur une base neuve).
        await EnsureDatabaseExistsAsync(ct);

        // Schéma versionné : migrations EF Core (voir CONTRIBUTING §5).
        await _db.Database.MigrateAsync(ct);

        await DbSeeder.SeedSettingsAsync(_db, ct);
        await DbSeeder.SeedStaffAsync(_db, _options.AdminUsername, _options.AdminPassword, ct);
        await DbSeeder.SeedCatalogAsync(_db, ct);
        await DbSeeder.SeedPromotionsAsync(_db, ct);

        if (_options.SeedDemoData)
        {
            await DbSeeder.SeedDemoAsync(_db, ct);
        }

        await RenormalizePhonesAsync(ct);
    }

    private async Task EnsureDatabaseExistsAsync(CancellationToken ct)
    {
        string connectionString = _db.Database.GetConnectionString() ?? _options.ConnectionString;
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "Aucune connexion PostgreSQL configurée : renseignez PRESSING_DB_CONNECTION dans le fichier .env " +
                "(l'installateur la crée automatiquement).");
        }

        try
        {
            await using var probe = new NpgsqlConnection(connectionString);
            await probe.OpenAsync(ct);
            return;
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.InvalidCatalogName)
        {
            // Base absente : on la crée ci-dessous.
        }
        catch (NpgsqlException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.InvalidCatalogName })
        {
        }

        var builder = new NpgsqlConnectionStringBuilder(connectionString);
        await using var maintenance = new NpgsqlConnection(PressingDatabase.BuildMaintenanceConnectionString(connectionString));
        await maintenance.OpenAsync(ct);

        string database = builder.Database ?? PressingDatabase.DefaultDatabase;
        await using var command = maintenance.CreateCommand();
        command.CommandText = $"CREATE DATABASE \"{database.Replace("\"", "\"\"")}\" ENCODING 'UTF8'";
        try
        {
            await command.ExecuteNonQueryAsync(ct);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.DuplicateDatabase)
        {
            // Un autre processus l'a créée entre-temps : rien à faire.
        }
    }

    /// <summary>
    /// Recalcule PhoneNormalized avec la règle courante (bases créées avec une ancienne règle).
    /// Idempotent : ne touche que les clients dont la valeur diffère. Si deux clients aboutissent au même
    /// numéro canonique (index unique), le second est laissé tel quel pour ne pas bloquer le démarrage.
    /// </summary>
    private async Task RenormalizePhonesAsync(CancellationToken ct)
    {
        var clients = await _db.Clients.ToListAsync(ct);
        var taken = new HashSet<string>(clients.Select(c => c.PhoneNormalized));
        bool changed = false;

        foreach (var client in clients)
        {
            string expected = PhoneNormalizer.Normalize(client.Phone);
            if (expected == client.PhoneNormalized)
            {
                continue;
            }

            if (taken.Contains(expected))
            {
                continue;
            }

            taken.Remove(client.PhoneNormalized);
            taken.Add(expected);
            client.PhoneNormalized = expected;
            changed = true;
        }

        if (changed)
        {
            // Mise à jour en deux temps possible si des échanges de valeurs existent : les collisions sont ignorées plus haut.
            await _db.SaveChangesAsync(ct);
        }
    }
}
