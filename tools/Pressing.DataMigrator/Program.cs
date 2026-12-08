using System.Globalization;
using Microsoft.Data.Sqlite;
using MySqlConnector;

if (args.Length < 2)
{
    Console.WriteLine("Usage : DataMigrator <copie-de-pressing.db> <chaîne de connexion MySQL>");
    return 1;
}

await using var src = new SqliteConnection($"Data Source={args[0]}");
await using var dst = new MySqlConnection(args[1]);
await src.OpenAsync();
await dst.OpenAsync();

// Vide le journal WAL dans le fichier principal : toutes les données sont dans pressing.db
await ExecAsync(src, "PRAGMA wal_checkpoint(TRUNCATE);");
// Autorise l'insertion dans n'importe quel ordre de tables
await ExecAsync(dst, "SET FOREIGN_KEY_CHECKS=0;");

var tables = new List<string>();
await using (var cmd = src.CreateCommand())
{
    cmd.CommandText = "SELECT name FROM sqlite_master WHERE type='table' AND name NOT LIKE 'sqlite_%' AND name <> '__EFMigrationsHistory' ORDER BY name";
    await using var r = await cmd.ExecuteReaderAsync();
    while (await r.ReadAsync()) tables.Add(r.GetString(0));
}

bool allOk = true;
foreach (string table in tables)
{
    // Colonnes côté MySQL (nom -> type)
    var dstCols = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    await using (var cmd = dst.CreateCommand())
    {
        cmd.CommandText = "SELECT column_name, data_type FROM information_schema.columns WHERE table_schema = DATABASE() AND LOWER(table_name) = LOWER(@t)";
        cmd.Parameters.AddWithValue("@t", table);
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync()) dstCols[r.GetString(0)] = r.GetString(1).ToLowerInvariant();
    }
    if (dstCols.Count == 0) { Console.WriteLine($"[ERREUR] {table} : table absente dans MySQL"); allOk = false; continue; }

    // Colonnes côté SQLite
    var cols = new List<string>();
    await using (var cmd = src.CreateCommand())
    {
        cmd.CommandText = $"SELECT name FROM pragma_table_info('{table}')";
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync()) cols.Add(r.GetString(0));
    }
    string? missing = cols.FirstOrDefault(c => !dstCols.ContainsKey(c));
    if (missing is not null) { Console.WriteLine($"[ERREUR] {table}.{missing} n'existe pas dans MySQL"); allOk = false; continue; }

    // On remplace le contenu de la table (les lignes créées par le remplissage de départ disparaissent)
    await ExecAsync(dst, $"DELETE FROM `{table}`;");

    string colList = string.Join(",", cols.Select(c => $"`{c}`"));
    string paramList = string.Join(",", cols.Select((_, i) => $"@p{i}"));

    await using var tx = await dst.BeginTransactionAsync();
    await using var ins = dst.CreateCommand();
    ins.Transaction = tx;
    ins.CommandText = $"INSERT INTO `{table}` ({colList}) VALUES ({paramList})";
    for (int i = 0; i < cols.Count; i++) ins.Parameters.Add(new MySqlParameter($"@p{i}", null));

    await using (var cmd = src.CreateCommand())
    {
        cmd.CommandText = $"SELECT {string.Join(",", cols.Select(c => $"\"{c}\""))} FROM \"{table}\"";
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
        {
            for (int i = 0; i < cols.Count; i++)
            {
                object v = r.GetValue(i);
                if (v is DBNull) { ins.Parameters[i].Value = DBNull.Value; continue; }
                // SQLite stocke les dates en texte ; MySQL attend un vrai DateTime
                if (v is string s && dstCols[cols[i]] is "datetime" or "timestamp" or "date")
                    v = DateTime.Parse(s, CultureInfo.InvariantCulture);
                ins.Parameters[i].Value = v;
            }
            await ins.ExecuteNonQueryAsync();
        }
    }
    await tx.CommitAsync();

    // Contrôle : mêmes nombres de lignes des deux côtés
    long inMySql = Convert.ToInt64(await ScalarAsync(dst, $"SELECT COUNT(*) FROM `{table}`"));
    long inSqlite = Convert.ToInt64(await ScalarAsync(src, $"SELECT COUNT(*) FROM \"{table}\""));
    bool ok = inMySql == inSqlite;
    allOk &= ok;
    Console.WriteLine($"[{(ok ? "OK" : "ERREUR")}] {table,-28} SQLite={inSqlite,6}  MySQL={inMySql,6}");
}

await ExecAsync(dst, "SET FOREIGN_KEY_CHECKS=1;");
Console.WriteLine(allOk ? "\nMigration terminée : tous les comptes concordent." : "\nATTENTION : au moins une table est en erreur.");
return allOk ? 0 : 2;

static async Task ExecAsync(System.Data.Common.DbConnection c, string sql)
{
    await using var cmd = c.CreateCommand();
    cmd.CommandText = sql;
    await cmd.ExecuteNonQueryAsync();
}

static async Task<object?> ScalarAsync(System.Data.Common.DbConnection c, string sql)
{
    await using var cmd = c.CreateCommand();
    cmd.CommandText = sql;
    return await cmd.ExecuteScalarAsync();
}