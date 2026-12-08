using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Npgsql;

namespace Pressing.Core.Data;

/// <summary>
/// Fabrique utilisée uniquement par `dotnet ef` (migrations) : aucune connexion n'est ouverte,
/// seule la chaîne de connexion sert au provider pour générer le SQL PostgreSQL.
/// </summary>
public sealed class PressingDbContextDesignFactory : IDesignTimeDbContextFactory<PressingDbContext>
{
    public PressingDbContext CreateDbContext(string[] args)
    {
        string connectionString = Environment.GetEnvironmentVariable("PRESSING_DB_CONNECTION") is { Length: > 0 } configured
            ? configured
            : PressingDatabase.BuildConnectionString(username: "postgres", password: "postgres");
        return new PressingDbContext(PressingDatabase.CreateOptions(connectionString));
    }
}
