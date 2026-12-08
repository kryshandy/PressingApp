using Microsoft.EntityFrameworkCore;

namespace Pressing.Core.Data;

public partial class DatabaseInitializer
{
    /// <summary>Applique les migrations ; sauvegarde d'abord si la base contient déjà des tables.</summary>
    private async Task MigrateOrAdoptAsync(CancellationToken ct)
    {
        bool pending = (await _db.Database.GetPendingMigrationsAsync(ct)).Any();
        if (pending && await HasTablesAsync(ct))
        {
            await BackupAsync("avant-migration", ct);
        }

        await _db.Database.MigrateAsync(ct);
    }

    private async Task<bool> HasTablesAsync(CancellationToken ct)
    {
        int n = (await _db.Database.SqlQueryRaw<int>(
            "SELECT COUNT(*) AS Value FROM information_schema.tables WHERE table_schema = DATABASE()")
            .ToListAsync(ct)).First();
        return n > 0;
    }

    private async Task BackupAsync(string motif, CancellationToken ct)
    {
        string? dir = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(_options.Path));
        string backups = string.IsNullOrWhiteSpace(_options.BackupPath)
            ? System.IO.Path.Combine(dir ?? ".", "Backups")
            : _options.BackupPath;
        Directory.CreateDirectory(backups);
        string target = System.IO.Path.Combine(backups, $"pressing-{motif}-{DateTime.Now:yyyyMMdd-HHmmss}.sql");
        await MySqlBackup.DumpAsync(_options, target, ct);
    }
}