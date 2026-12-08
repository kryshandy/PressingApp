using Npgsql;
using Pressing.Core.Data;

namespace Pressing.Tests.Support;

/// <summary>
/// Bases PostgreSQL jetables pour les tests : une base neuve par test (créée via la base de maintenance
/// « postgres »), supprimée à la fin. Le serveur doit être démarré (voir docs/DEVELOPPEMENT.md) et sa connexion
/// d'administration fournie par PRESSING_TEST_DB_CONNECTION (défaut : postgres/postgres sur 127.0.0.1:5432).
/// </summary>
public static class PostgresTestDatabase
{
    public static string MaintenanceConnectionString => ResolveMaintenanceConnectionString();

    /// <summary>Crée une base vide et renvoie son nom et sa chaîne de connexion applicative.</summary>
    public static (string Name, string ConnectionString) Create(string prefix = "pressing_test")
    {
        string name = prefix + "_" + Guid.NewGuid().ToString("N");
        ExecuteMaintenance($"CREATE DATABASE \"{name}\" ENCODING 'UTF8'");
        return (name, BuildConnectionString(name));
    }

    /// <summary>Chaîne de connexion vers une base créée par <see cref="Create"/>.</summary>
    public static string BuildConnectionString(string database)
    {
        var builder = new NpgsqlConnectionStringBuilder(MaintenanceConnectionString)
        {
            Database = database,
            // Pas de pool : chaque test ferme réellement ses connexions, ce qui permet de supprimer sa base
            // sans toucher aux autres tests qui s'exécutent en parallèle.
            Pooling = false,
            ApplicationName = "PressingTests"
        };
        return builder.ConnectionString;
    }

    /// <summary>Ferme les connexions restantes puis supprime la base (silencieux si déjà absente).</summary>
    public static void Drop(string name)
    {
        ExecuteMaintenance(
            $"SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = '{name}' AND pid <> pg_backend_pid()");
        ExecuteMaintenance($"DROP DATABASE IF EXISTS \"{name}\"");
    }

    private static void ExecuteMaintenance(string sql)
    {
        using var connection = new NpgsqlConnection(MaintenanceConnectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static string ResolveMaintenanceConnectionString()
    {
        string? configured = Environment.GetEnvironmentVariable("PRESSING_TEST_DB_CONNECTION");
        return string.IsNullOrWhiteSpace(configured)
            ? PressingDatabase.BuildConnectionString(
                host: "127.0.0.1", port: 5432, database: "postgres", username: "postgres", password: "postgres")
            : configured.Trim();
    }
}
