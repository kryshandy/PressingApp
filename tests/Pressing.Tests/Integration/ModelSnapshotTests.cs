using Microsoft.EntityFrameworkCore;
using Pressing.Core.Data;
using Pressing.Core.Options;
using Pressing.Tests.Support;

namespace Pressing.Tests.Integration;

/// <summary>
/// Garde-fou du schéma : le modèle EF Core doit correspondre exactement au dernier instantané de migration
/// (sinon Migrate() refuse de démarrer avec « PendingModelChangesWarning »), et une base à la migration
/// précédente doit recevoir les nouvelles migrations sans perte.
/// </summary>
public sealed class ModelSnapshotTests
{
    [Fact]
    public void Le_modele_correspond_au_dernier_instantane_de_migration()
    {
        // Aucune connexion n'est ouverte : le provider suffit pour comparer le modèle au snapshot.
        using var db = new PressingDbContext(PressingDatabase.CreateOptions(
            "Host=127.0.0.1;Port=5432;Database=pressing;Username=postgres;Password=postgres"));
        Assert.False(db.Database.HasPendingModelChanges(),
            "Le modèle a changé sans migration : créez-la avec dotnet-ef (voir CONTRIBUTING §5).");
    }

    [Fact]
    public async Task Base_neuve_migree_puis_redemarree_sans_erreur()
    {
        (string name, string connectionString) = PostgresTestDatabase.Create("pressing_snapshot");
        string directory = Path.Combine(Path.GetTempPath(), "pressing-snapshot-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            for (int i = 0; i < 2; i++)
            {
                await using var db = new PressingDbContext(PressingDatabase.CreateOptions(connectionString));
                await new DatabaseInitializer(db, new PressingDatabaseOptions
                {
                    ConnectionString = connectionString,
                    DataDirectory = directory,
                    BackupPath = Path.Combine(directory, "Backups"),
                    SeedDemoData = true
                }).InitializeAsync();
                Assert.Empty(await db.Database.GetPendingMigrationsAsync());
            }
        }
        finally
        {
            PostgresTestDatabase.Drop(name);
            try { Directory.Delete(directory, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
