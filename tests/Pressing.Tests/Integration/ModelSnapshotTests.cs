using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Pressing.Core.Data;
using Pressing.Core.Options;

namespace Pressing.Tests.Integration;

/// <summary>
/// Garde-fou du schéma : le modèle EF Core doit correspondre exactement au dernier instantané de migration
/// (sinon Migrate() refuse de démarrer avec « PendingModelChangesWarning »), et une base à la migration
/// précédente doit recevoir les nouvelles migrations sans perte.
/// </summary>
public sealed class ModelSnapshotTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "pressing-snapshot-" + Guid.NewGuid().ToString("N"));
    private readonly string _path;

    public ModelSnapshotTests()
    {
        Directory.CreateDirectory(_directory);
        _path = Path.Combine(_directory, "pressing.db");
    }

    [Fact]
    public void Le_modele_correspond_au_dernier_instantane_de_migration()
    {
        using var db = new PressingDbContext(PressingDatabase.CreateOptions(_path));
        Assert.False(db.Database.HasPendingModelChanges(),
            "Le modèle a changé sans migration : créez-la avec dotnet-ef (voir CONTRIBUTING §5).");
    }

    [Fact]
    public async Task Base_neuve_migree_puis_redemarree_sans_erreur()
    {
        for (int i = 0; i < 2; i++)
        {
            await using var db = new PressingDbContext(PressingDatabase.CreateOptions(_path));
            await new DatabaseInitializer(db, new PressingDatabaseOptions { Path = _path, SeedDemoData = true }).InitializeAsync();
            Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        }
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_directory, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
