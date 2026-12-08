using Microsoft.EntityFrameworkCore;
using Npgsql;
using Pressing.Core;
using Pressing.Core.Data;
using Pressing.Core.Entities;
using Pressing.Core.Options;
using Pressing.Tests.Support;

namespace Pressing.Tests.Integration;

/// <summary>
/// Démarrage sur PostgreSQL : création de la base si elle manque, application des migrations EF Core,
/// amorçage idempotent, et contraintes propres au serveur (index unique filtré des clôtures validées).
/// </summary>
public sealed class MigrationTests
{
    [Fact]
    public async Task Base_neuve_recoit_toutes_les_migrations_et_le_catalogue()
    {
        (string name, string connectionString) = PostgresTestDatabase.Create("pressing_migration");
        try
        {
            await InitializeAsync(connectionString);

            await using var db = NewContext(connectionString);
            Assert.Empty(await db.Database.GetPendingMigrationsAsync());
            Assert.NotEmpty(db.Database.GetAppliedMigrations());
            Assert.True(await db.Categories.AnyAsync(), "catalogue initial");
            Assert.Empty(await db.ReminderLogs.ToListAsync());
        }
        finally
        {
            PostgresTestDatabase.Drop(name);
        }
    }

    [Fact]
    public async Task Base_absente_est_creee_au_premier_demarrage()
    {
        string name = "pressing_created_" + Guid.NewGuid().ToString("N");
        string connectionString = PostgresTestDatabase.BuildConnectionString(name);
        try
        {
            await InitializeAsync(connectionString);

            await using var db = NewContext(connectionString);
            Assert.True(await db.Database.CanConnectAsync());
            Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        }
        finally
        {
            PostgresTestDatabase.Drop(name);
        }
    }

    [Fact]
    public async Task Deuxieme_demarrage_ne_refait_rien()
    {
        (string name, string connectionString) = PostgresTestDatabase.Create("pressing_restart");
        try
        {
            await InitializeAsync(connectionString);
            await using (var db = NewContext(connectionString))
            {
                int categories = await db.Categories.CountAsync();
                await InitializeAsync(connectionString);
                await using var again = NewContext(connectionString);
                Assert.Equal(categories, await again.Categories.CountAsync());
                Assert.Empty(await again.Database.GetPendingMigrationsAsync());
            }
        }
        finally
        {
            PostgresTestDatabase.Drop(name);
        }
    }

    [Fact]
    public async Task Horodatages_stockes_sans_fuseau_horaire()
    {
        (string name, string connectionString) = PostgresTestDatabase.Create("pressing_timestamp");
        try
        {
            await InitializeAsync(connectionString);

            await using var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText =
                "SELECT data_type FROM information_schema.columns WHERE table_name = 'Clients' AND column_name = 'CreatedAt'";
            Assert.Equal("timestamp without time zone", await command.ExecuteScalarAsync());
        }
        finally
        {
            PostgresTestDatabase.Drop(name);
        }
    }

    [Fact]
    public async Task Index_unique_filtre_des_clotures_validees()
    {
        (string name, string connectionString) = PostgresTestDatabase.Create("pressing_cashclosing");
        try
        {
            await InitializeAsync(connectionString);
            DateTime day = new(2026, 11, 1);

            await using (var db = NewContext(connectionString))
            {
                db.CashClosings.Add(NewClosing(day, CashClosingStatus.Draft));
                db.CashClosings.Add(NewClosing(day, CashClosingStatus.Draft));
                await db.SaveChangesAsync();
                db.CashClosings.Add(NewClosing(day, CashClosingStatus.Validated));
                await db.SaveChangesAsync();
            }

            await using (var db = NewContext(connectionString))
            {
                Assert.Equal(2, await db.CashClosings.CountAsync(c => c.Status == CashClosingStatus.Draft));
                Assert.Equal(1, await db.CashClosings.CountAsync(c => c.Status == CashClosingStatus.Validated));

                db.CashClosings.Add(NewClosing(day, CashClosingStatus.Validated));
                await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            }
        }
        finally
        {
            PostgresTestDatabase.Drop(name);
        }
    }

    private static CashClosing NewClosing(DateTime businessDate, CashClosingStatus status) => new()
    {
        BusinessDate = businessDate,
        Status = status,
        CreatedByName = "Test",
        CreatedAt = businessDate,
        UpdatedAt = businessDate
    };

    private static async Task InitializeAsync(string connectionString)
    {
        await using var db = NewContext(connectionString);
        var options = new PressingDatabaseOptions
        {
            ConnectionString = connectionString,
            DataDirectory = Path.Combine(Path.GetTempPath(), "pressing-migration-data"),
            BackupPath = Path.Combine(Path.GetTempPath(), "pressing-migration-data", "Backups"),
            SeedDemoData = false
        };
        await new DatabaseInitializer(db, options).InitializeAsync();
    }

    private static PressingDbContext NewContext(string connectionString) =>
        new(PressingDatabase.CreateOptions(connectionString));
}
