using Npgsql;

namespace Flow4Tech.Infrastructure.Data;

/// <summary>
/// The role of the Control Tower (<c>flow4tech_plataforma</c>, created NOLOGIN by migration 0350). It owns no table and does not inherit the application role: it reads and writes only
/// the <c>plataforma_*</c> tables. The migrator gives it LOGIN and a password from <c>PLATFORM_DB_PASSWORD</c> (never from the repo); the API reads its connection from
/// <c>PLATFORM_DATABASE_URL</c>. The console role is a member of it (to create the first super admin); the web application credential is not.
/// </summary>
public static class PlatformRole
{
    public const string Name = "flow4tech_plataforma";

    /// <summary>Idempotent: sets LOGIN and the password. Runs with the OWNER credential.</summary>
    public static Task SetLoginAsync(string ownerConnectionString, string password, CancellationToken cancellationToken = default) =>
        AppRole.SetLoginAsync(ownerConnectionString, Name, password, cancellationToken);

    /// <summary>
    /// Makes sure the role ends WITHOUT a login and without a password (when it has one), and returns whether it had one; null when the role does not exist. Sessions already open are left to end
    /// by themselves (the web credential never holds them). Owner credential.
    /// </summary>
    public static async Task<bool?> RemoveLoginAsync(string ownerConnectionString, CancellationToken cancellationToken = default)
    {
        await using var connection = new NpgsqlConnection(ownerConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using (var look = new NpgsqlCommand("SELECT rolcanlogin FROM pg_roles WHERE rolname = 'flow4tech_plataforma'", connection))
        {
            if (await look.ExecuteScalarAsync(cancellationToken) is not bool login)
            {
                return null;
            }

            if (!login)
            {
                return false;
            }
        }

        await using var alter = new NpgsqlCommand("ALTER ROLE flow4tech_plataforma NOLOGIN PASSWORD NULL", connection);
        await alter.ExecuteNonQueryAsync(cancellationToken);
        return true;
    }

    /// <summary>Makes the console role a member of the platform role, IDEMPOTENTLY and on every migrator run (a dump does not carry memberships). Does nothing when either role does not exist.</summary>
    public static async Task EnsureConsoleMembershipAsync(string ownerConnectionString, CancellationToken cancellationToken = default)
    {
        await using var connection = new NpgsqlConnection(ownerConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            "DO $$ BEGIN IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'flow4tech_operador') AND EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'flow4tech_plataforma') " +
            "AND NOT pg_has_role('flow4tech_operador', 'flow4tech_plataforma', 'MEMBER') THEN GRANT flow4tech_plataforma TO flow4tech_operador; END IF; END $$",
            connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
