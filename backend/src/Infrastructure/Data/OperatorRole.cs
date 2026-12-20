namespace Flow4Tech.Infrastructure.Data;

/// <summary>
/// The role of the operator console (<c>flow4tech_operador</c>, created NOLOGIN by migration 0270). It inherits what the application role can do (RLS still applies, the organization
/// context is set as always) and adds only the update of the suspension columns and the read of the platform registry. The migrator gives it LOGIN and a password from
/// <c>OPERATOR_DB_PASSWORD</c> (never from the repo); the console reads its connection from <c>OPERATOR_DATABASE_URL</c>. The web application never holds this credential.
/// </summary>
public static class OperatorRole
{
    public const string Name = "flow4tech_operador";

    /// <summary>
    /// Makes the console role a member of the application role (it inherits what the application can do), IDEMPOTENTLY and on every migrator run: <c>pg_dump</c> does not carry role memberships and a restored
    /// journal already says 0270 is applied, so without this a restored database has a console that cannot read a table. Does nothing when either role does not exist (a database migrated without 0270). Owner credential.
    /// </summary>
    public static async Task EnsureMembershipAsync(string ownerConnectionString, CancellationToken cancellationToken = default)
    {
        await using var connection = new Npgsql.NpgsqlConnection(ownerConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new Npgsql.NpgsqlCommand(
            "DO $$ BEGIN IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'flow4tech_operador') AND EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'flow4tech_app') " +
            "AND NOT pg_has_role('flow4tech_operador', 'flow4tech_app', 'MEMBER') THEN GRANT flow4tech_app TO flow4tech_operador; END IF; END $$",
            connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>Idempotent: sets LOGIN and the password. Runs with the OWNER credential.</summary>
    public static Task SetLoginAsync(string ownerConnectionString, string password, CancellationToken cancellationToken = default) =>
        AppRole.SetLoginAsync(ownerConnectionString, Name, password, cancellationToken);

    /// <summary>
    /// Makes sure the console role ends WITHOUT a login (F4-0267). Only when it HAS one does it act: <c>NOLOGIN</c> and the password cleared (so the old password does not come back if a login is given again), then ends the sessions
    /// the role still has when the owner credential is allowed to (superuser, or member of <c>pg_signal_backend</c>); a session it may not end is only counted: it lasts until it disconnects. When the role has no login nothing is
    /// altered (an owner credential that may not alter the role still deploys). If the login exists and cannot be removed the exception propagates: the deploy must fail, because success would be false. Idempotent. Only this role is
    /// touched: the application role and its sessions are never named here. Owner credential. Null when the role does not exist.
    /// </summary>
    public static async Task<LoginRemoval?> RemoveLoginAsync(string ownerConnectionString, CancellationToken cancellationToken = default)
    {
        await using var connection = new Npgsql.NpgsqlConnection(ownerConnectionString);
        await connection.OpenAsync(cancellationToken);
        bool hadLogin;
        await using (var look = new Npgsql.NpgsqlCommand("SELECT rolcanlogin FROM pg_roles WHERE rolname = 'flow4tech_operador'", connection))
        {
            if (await look.ExecuteScalarAsync(cancellationToken) is not bool login)
            {
                return null;
            }

            hadLogin = login;
        }

        if (!hadLogin)
        {
            return new LoginRemoval(false, 0, 0);
        }

        await using (var alter = new Npgsql.NpgsqlCommand("ALTER ROLE flow4tech_operador NOLOGIN PASSWORD NULL", connection))
        {
            await alter.ExecuteNonQueryAsync(cancellationToken);
        }

        var pids = new List<int>();
        await using (var sessions = new Npgsql.NpgsqlCommand("SELECT pid FROM pg_stat_activity WHERE usename = 'flow4tech_operador' AND pid <> pg_backend_pid()", connection))
        await using (var reader = await sessions.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                pids.Add(reader.GetInt32(0));
            }
        }

        var ended = 0;
        var remaining = 0;
        foreach (var pid in pids)
        {
            await using var terminate = new Npgsql.NpgsqlCommand("SELECT pg_terminate_backend(@pid)", connection);
            terminate.Parameters.AddWithValue("pid", pid);
            try
            {
                await terminate.ExecuteScalarAsync(cancellationToken);
                ended++;
            }
            catch (Npgsql.PostgresException ex) when (ex.SqlState == Npgsql.PostgresErrorCodes.InsufficientPrivilege)
            {
                remaining++;
            }
        }

        return new LoginRemoval(true, ended, remaining);
    }
}

/// <summary>What <see cref="OperatorRole.RemoveLoginAsync"/> found and did: whether the role had a login, how many open sessions were ended and how many could not be.</summary>
public sealed record LoginRemoval(bool HadLogin, int SessionsEnded, int SessionsRemaining);
