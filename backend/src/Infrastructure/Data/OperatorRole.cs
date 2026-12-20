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
}
