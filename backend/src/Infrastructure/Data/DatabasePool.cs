using System.Data.Common;
using System.Globalization;
using Npgsql;

namespace Flow4Tech.Infrastructure.Data;

/// <summary>
/// Caps the application's connection pool (F4-0215). Npgsql's default (100) is more than the application role can open with
/// <c>max_connections</c> 100, so under concurrency PostgreSQL answered 53300. A pool size written in the connection string
/// (or <c>maxpoolsize</c> in DATABASE_URL) wins; otherwise the configured value; otherwise <see cref="DefaultMaximum"/>.
/// The cap is PER INSTANCE: see docs/agents/project.md before adding instances.
/// </summary>
public static class DatabasePool
{
    /// <summary>Two instances overlapping in a deploy (80) still leave room for the migrator, the health probe and an operator.</summary>
    public const int DefaultMaximum = 40;

    public static string Cap(string connectionString, string? configured)
    {
        // DbConnectionStringBuilder keeps only what was written; NpgsqlConnectionStringBuilder would not tell a default apart.
        var written = new DbConnectionStringBuilder { ConnectionString = connectionString };
        if (written.Keys.Cast<string>().Any(key => key.Replace(" ", string.Empty, StringComparison.Ordinal).ToUpperInvariant() is "MAXIMUMPOOLSIZE" or "MAXPOOLSIZE"))
        {
            return connectionString;
        }

        var maximum = DefaultMaximum;
        if (!string.IsNullOrWhiteSpace(configured) && (!int.TryParse(configured, NumberStyles.None, CultureInfo.InvariantCulture, out maximum) || maximum < 1))
        {
            throw new InvalidOperationException("Flow4Tech__Banco__PoolMaximo must be a positive whole number.");
        }

        return new NpgsqlConnectionStringBuilder(connectionString) { MaxPoolSize = maximum }.ConnectionString;
    }
}
