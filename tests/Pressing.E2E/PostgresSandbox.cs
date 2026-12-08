using Npgsql;

namespace Pressing.E2E;

/// <summary>
/// Base PostgreSQL jetable pour les sites E2E : créée avant le démarrage de l'API, supprimée à la fin.
/// La connexion d'administration est lue dans PRESSING_TEST_DB_CONNECTION (défaut : postgres/postgres sur
/// 127.0.0.1:5432).
/// </summary>
public static class PostgresSandbox
{
    public static string MaintenanceConnectionString =>
        Environment.GetEnvironmentVariable("PRESSING_TEST_DB_CONNECTION") is { Length: > 0 } configured
            ? configured.Trim()
            : "Host=127.0.0.1;Port=5432;Database=postgres;Username=postgres;Password=postgres;Pooling=false";

    public static (string Name, string ConnectionString) Create(string prefix)
    {
        string name = prefix + "_" + Guid.NewGuid().ToString("N");
        Execute($"CREATE DATABASE \"{name}\" ENCODING 'UTF8'");
        var builder = new NpgsqlConnectionStringBuilder(MaintenanceConnectionString)
        {
            Database = name,
            Pooling = false,
            ApplicationName = "PressingE2E"
        };
        return (name, builder.ConnectionString);
    }

    public static void Drop(string name)
    {
        Execute($"SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = '{name}' AND pid <> pg_backend_pid()");
        Execute($"DROP DATABASE IF EXISTS \"{name}\"");
    }

    private static void Execute(string sql)
    {
        using var connection = new NpgsqlConnection(MaintenanceConnectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
