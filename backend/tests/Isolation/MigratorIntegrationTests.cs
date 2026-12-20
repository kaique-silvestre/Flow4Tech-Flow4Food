using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Infrastructure.Migrator;
using Npgsql;

namespace Flow4Tech.Isolation.Tests;

/// <summary>The deploy-time migrate entrypoint, driven by environment variables exactly as Railway's pre-deploy command is.</summary>
[Collection(PostgresDefinition.Name)]
public sealed class MigratorIntegrationTests(PostgresFixture postgres)
{
    private static Func<string, string?> Env(params (string Name, string Value)[] values)
    {
        var map = values.ToDictionary(v => v.Name, v => v.Value, StringComparer.Ordinal);
        return name => map.GetValueOrDefault(name);
    }

    private static string AsUrl(string connectionString)
    {
        var b = new NpgsqlConnectionStringBuilder(connectionString);
        return $"postgres://{Uri.EscapeDataString(b.Username!)}:{Uri.EscapeDataString(b.Password!)}@{b.Host}:{b.Port}/{b.Database}";
    }

    private static async Task<(int Code, string Output)> Run(Func<string, string?> env)
    {
        using var output = new StringWriter();
        var code = await MigratorHost.RunAsync(env, output, CancellationToken.None);
        return (code, output.ToString());
    }

    [Fact]
    public async Task Migrates_with_the_owner_credential_provisions_the_app_login_and_the_app_credential_is_restricted()
    {
        var db = await postgres.CreateEmptyDatabaseAsync();

        var (code, output) = await Run(Env(
            ("MIGRATION_DATABASE_URL", AsUrl(db.OwnerConnectionString)),
            ("APP_DB_PASSWORD", PostgresFixture.AppPasswordValue),
            ("DATABASE_URL", AsUrl(db.AppConnectionString)),
            ("MIGRATIONS_DIR", PostgresFixture.RealMigrationsDirectory)));

        Assert.True(code == 0, output);
        Assert.Contains("0001_isolamento_base", output, StringComparison.Ordinal);

        // The application credential now logs in, sees no tenant rows without a context, and cannot do DDL.
        await using var app = new NpgsqlConnection(db.AppConnectionString);
        await app.OpenAsync();
        await using (var count = new NpgsqlCommand("SELECT count(*) FROM organizacoes", app))
        {
            Assert.Equal(0L, await count.ExecuteScalarAsync());
        }

        await using var ddl = new NpgsqlCommand("CREATE TABLE tabela_do_app (id int)", app);
        var denied = await Assert.ThrowsAsync<PostgresException>(() => ddl.ExecuteNonQueryAsync());
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, denied.SqlState);

        // Migrations were recorded by the owner credential.
        await using var owner = new NpgsqlConnection(db.OwnerConnectionString);
        await owner.OpenAsync();
        await using var applied = new NpgsqlCommand("SELECT count(*) FROM schema_migrations", owner);
        Assert.True((long)(await applied.ExecuteScalarAsync())! >= 3);
    }

    private const string ConsolePassword = "console-password-0123456789-abcdef";

    private static Func<string, string?> EnvOf(TestDatabase db, params (string Name, string Value)[] extra) =>
        Env([("MIGRATION_DATABASE_URL", AsUrl(db.OwnerConnectionString)), ("APP_DB_PASSWORD", PostgresFixture.AppPasswordValue), ("DATABASE_URL", AsUrl(db.AppConnectionString)), ("MIGRATIONS_DIR", PostgresFixture.RealMigrationsDirectory), .. extra]);

    private static string OperatorConnection(TestDatabase db) =>
        new NpgsqlConnectionStringBuilder(db.OwnerConnectionString) { Username = "flow4tech_operador", Password = ConsolePassword, Pooling = false }.ConnectionString;

    private static async Task<bool> CanLoginAsync(string connection)
    {
        try
        {
            await using var c = new NpgsqlConnection(connection);
            await c.OpenAsync();
            return true;
        }
        catch (PostgresException ex) when (ex.SqlState is "28000" or "28P01")
        {
            return false;
        }
    }

    [Fact]
    public async Task Says_clearly_when_the_console_role_has_no_login_and_still_checks_that_it_is_restricted()
    {
        var db = await postgres.CreateEmptyDatabaseAsync();
        Assert.Equal(0, (await Run(EnvOf(db))).Code); // creates the role (migration 0270)
        await postgres.ExecuteAsSuperuserAsync("ALTER ROLE flow4tech_operador NOLOGIN PASSWORD NULL");

        var (code, output) = await Run(EnvOf(db));

        Assert.True(code == 0, output);
        Assert.Contains("OPERATOR_DB_PASSWORD not set", output, StringComparison.Ordinal);
        Assert.Contains("has NO login", output, StringComparison.Ordinal);
        Assert.DoesNotContain("REMOVED", output, StringComparison.Ordinal);
        Assert.Contains("flow4tech_operador verified", output, StringComparison.Ordinal);
        Assert.False(await RoleCanLoginAsync(db));
    }

    private static async Task<bool> RoleCanLoginAsync(TestDatabase db)
    {
        await using var owner = new NpgsqlConnection(db.OwnerConnectionString);
        await owner.OpenAsync();
        await using var login = new NpgsqlCommand("SELECT rolcanlogin FROM pg_roles WHERE rolname = 'flow4tech_operador'", owner);
        return (bool)(await login.ExecuteScalarAsync())!;
    }

    [Fact]
    public async Task Without_the_console_password_a_role_that_had_login_loses_it_with_the_old_password_and_the_application_role_is_untouched()
    {
        var db = await postgres.CreateEmptyDatabaseAsync();
        var first = await Run(EnvOf(db, ("OPERATOR_DB_PASSWORD", ConsolePassword)));
        Assert.True(first.Code == 0, first.Output);
        Assert.True(await CanLoginAsync(OperatorConnection(db)));
        await using var app = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(db.AppConnectionString) { Pooling = false }.ConnectionString);
        await app.OpenAsync();

        var (code, output) = await Run(EnvOf(db));

        Assert.True(code == 0, output);
        Assert.Contains("login of role flow4tech_operador REMOVED", output, StringComparison.Ordinal);
        Assert.False(await RoleCanLoginAsync(db));
        Assert.False(await CanLoginAsync(OperatorConnection(db)));
        // The old password itself is gone, not only the login flag: forcing LOGIN back (as a superuser would) does not let it in.
        await postgres.ExecuteAsSuperuserAsync("ALTER ROLE flow4tech_operador LOGIN");
        try
        {
            Assert.False(await CanLoginAsync(OperatorConnection(db)));
        }
        finally
        {
            await postgres.ExecuteAsSuperuserAsync("ALTER ROLE flow4tech_operador NOLOGIN");
        }

        // The application role: still has its login, its open session still answers, and a new one opens.
        await using (var still = new NpgsqlCommand("SELECT 1", app))
        {
            Assert.Equal(1, await still.ExecuteScalarAsync());
        }

        Assert.True(await CanLoginAsync(new NpgsqlConnectionStringBuilder(db.AppConnectionString) { Pooling = false }.ConnectionString));

        // Giving the variable back restores the console login with the NEW password only (the old one is gone).
        var again = await Run(EnvOf(db, ("OPERATOR_DB_PASSWORD", ConsolePassword)));
        Assert.True(again.Code == 0, again.Output);
        Assert.True(await CanLoginAsync(OperatorConnection(db)));
    }

    private const string RestoreAdmin = "GRANT flow4tech_operador TO flow4tech_owner WITH ADMIN OPTION, INHERIT FALSE, SET FALSE";

    [Fact]
    public async Task An_owner_credential_that_may_not_alter_the_console_role_still_deploys_when_the_role_has_no_login_and_fails_clearly_when_it_has_one()
    {
        var db = await postgres.CreateEmptyDatabaseAsync();
        Assert.Equal(0, (await Run(EnvOf(db))).Code); // migrates and creates the role without login
        await postgres.ExecuteAsSuperuserAsync("ALTER ROLE flow4tech_operador NOLOGIN PASSWORD NULL");
        await postgres.ExecuteAsSuperuserAsync("REVOKE flow4tech_operador FROM flow4tech_owner"); // the owner loses its admin over the role: ALTER ROLE would be refused
        try
        {
            var (ok, output) = await Run(EnvOf(db));
            Assert.True(ok == 0, output);
            Assert.Contains("has NO login", output, StringComparison.Ordinal);

            await postgres.ExecuteAsSuperuserAsync("ALTER ROLE flow4tech_operador LOGIN PASSWORD 'qualquer-senha-0123456789'");
            var (code, failed) = await Run(EnvOf(db));
            Assert.Equal(1, code);
            Assert.Contains("could NOT be removed", failed, StringComparison.Ordinal);
            Assert.Contains("this deploy fails", failed, StringComparison.Ordinal);
            Assert.DoesNotContain("qualquer-senha", failed, StringComparison.Ordinal);
            Assert.True(await RoleCanLoginAsync(db)); // the failure told the truth: the login is still there
        }
        finally
        {
            await postgres.ExecuteAsSuperuserAsync(RestoreAdmin);
            await postgres.ExecuteAsSuperuserAsync("ALTER ROLE flow4tech_operador NOLOGIN PASSWORD NULL");
        }
    }

    [Fact]
    public async Task Open_sessions_of_the_console_role_are_ended_when_the_migration_credential_may_terminate_them()
    {
        var db = await postgres.CreateEmptyDatabaseAsync();
        Assert.Equal(0, (await Run(EnvOf(db, ("OPERATOR_DB_PASSWORD", ConsolePassword)))).Code);
        await postgres.ExecuteAsSuperuserAsync("GRANT pg_signal_backend TO flow4tech_owner");
        try
        {
            await using var session = new NpgsqlConnection(OperatorConnection(db));
            await session.OpenAsync();

            var (code, output) = await Run(EnvOf(db));

            Assert.True(code == 0, output);
            Assert.Contains("1 open session(s) ended", output, StringComparison.Ordinal);
            await using var probe = new NpgsqlCommand("SELECT 1", session);
            await Assert.ThrowsAnyAsync<Exception>(() => probe.ExecuteScalarAsync());
        }
        finally
        {
            await postgres.ExecuteAsSuperuserAsync("REVOKE pg_signal_backend FROM flow4tech_owner");
        }
    }

    [Fact]
    public async Task Open_sessions_the_migration_credential_may_not_terminate_are_named_as_lasting_until_they_disconnect()
    {
        var db = await postgres.CreateEmptyDatabaseAsync();
        Assert.Equal(0, (await Run(EnvOf(db, ("OPERATOR_DB_PASSWORD", ConsolePassword)))).Code);
        await using var session = new NpgsqlConnection(OperatorConnection(db));
        await session.OpenAsync();

        var (code, output) = await Run(EnvOf(db));

        Assert.True(code == 0, output); // the deploy does not fail because it could not end a session
        Assert.Contains("login of role flow4tech_operador REMOVED", output, StringComparison.Ordinal);
        Assert.Contains("1 open session(s) NOT ended", output, StringComparison.Ordinal);
        Assert.Contains("until they disconnect", output, StringComparison.Ordinal);
        await using var probe = new NpgsqlCommand("SELECT 1", session);
        Assert.Equal(1, await probe.ExecuteScalarAsync()); // still open: the message told the truth
        Assert.False(await CanLoginAsync(OperatorConnection(db)));
    }

    [Fact]
    public async Task Refuses_a_short_console_password_before_touching_the_database()
    {
        var db = await postgres.CreateEmptyDatabaseAsync();

        var (code, output) = await Run(Env(
            ("MIGRATION_DATABASE_URL", AsUrl(db.OwnerConnectionString)),
            ("OPERATOR_DB_PASSWORD", new string('a', 23)),
            ("SKIP_APP_CHECK", "1"),
            ("MIGRATIONS_DIR", PostgresFixture.RealMigrationsDirectory)));

        Assert.Equal(2, code);
        Assert.Contains("OPERATOR_DB_PASSWORD is too short", output, StringComparison.Ordinal);
        await using var owner = new NpgsqlConnection(db.OwnerConnectionString);
        await owner.OpenAsync();
        await using var tables = new NpgsqlCommand("SELECT to_regclass('public.schema_migrations') IS NULL", owner);
        Assert.True((bool)(await tables.ExecuteScalarAsync())!); // nothing was migrated
    }

    [Fact]
    public async Task Fails_the_deploy_when_the_console_role_is_not_restricted_even_without_a_login()
    {
        var db = await postgres.CreateEmptyDatabaseAsync();
        var first = await Run(Env(("MIGRATION_DATABASE_URL", AsUrl(db.OwnerConnectionString)), ("SKIP_APP_CHECK", "1"), ("MIGRATIONS_DIR", PostgresFixture.RealMigrationsDirectory)));
        Assert.True(first.Code == 0, first.Output);
        await postgres.ExecuteAsSuperuserAsync("ALTER ROLE flow4tech_operador BYPASSRLS");
        try
        {
            var (code, output) = await Run(Env(("MIGRATION_DATABASE_URL", AsUrl(db.OwnerConnectionString)), ("SKIP_APP_CHECK", "1"), ("MIGRATIONS_DIR", PostgresFixture.RealMigrationsDirectory)));

            Assert.Equal(1, code);
            Assert.Contains("operator console role is not restricted", output, StringComparison.Ordinal);
            Assert.Contains("BYPASSRLS", output, StringComparison.Ordinal);
        }
        finally
        {
            await postgres.ExecuteAsSuperuserAsync("ALTER ROLE flow4tech_operador NOBYPASSRLS");
        }
    }

    [Fact]
    public async Task Running_twice_is_idempotent()
    {
        var db = await postgres.CreateEmptyDatabaseAsync();
        var env = Env(
            ("ConnectionStrings__Migration", db.OwnerConnectionString),
            ("APP_DB_PASSWORD", PostgresFixture.AppPasswordValue),
            ("ConnectionStrings__Default", db.AppConnectionString),
            ("MIGRATIONS_DIR", PostgresFixture.RealMigrationsDirectory));

        Assert.Equal(0, (await Run(env)).Code);
        var (code, output) = await Run(env);

        Assert.True(code == 0, output);
        Assert.Contains("already up to date", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_an_owner_credential_it_exits_2_and_names_the_variables()
    {
        var (code, output) = await Run(Env(("ConnectionStrings__Default", "Host=x;Username=app;Password=SECRETVALUE")));

        Assert.Equal(2, code);
        Assert.Contains("MIGRATION_DATABASE_URL", output, StringComparison.Ordinal);
        Assert.Contains("ConnectionStrings__Migration", output, StringComparison.Ordinal);
        Assert.DoesNotContain("SECRETVALUE", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_invalid_url_exits_2_without_echoing_the_secret()
    {
        var (code, output) = await Run(Env(("MIGRATION_DATABASE_URL", "postgres://owner:TOPSECRET@:badport/db")));

        Assert.Equal(2, code);
        Assert.DoesNotContain("TOPSECRET", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_failing_migration_exits_1_and_does_not_leak_the_password()
    {
        var db = await postgres.CreateEmptyDatabaseAsync();
        var dir = Directory.CreateTempSubdirectory("migrator-bad").FullName;
        await File.WriteAllTextAsync(Path.Combine(dir, "0001_quebrada.sql"), "SELECT * FROM tabela_que_nao_existe;");

        var (code, output) = await Run(Env(
            ("MIGRATION_DATABASE_URL", AsUrl(db.OwnerConnectionString)),
            ("MIGRATIONS_DIR", dir)));

        Assert.Equal(1, code);
        Assert.Contains("tabela_que_nao_existe", output, StringComparison.Ordinal);
        Assert.DoesNotContain("owner-pw", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_missing_migrations_directory_exits_2()
    {
        var db = await postgres.CreateEmptyDatabaseAsync();

        var (code, output) = await Run(Env(
            ("MIGRATION_DATABASE_URL", AsUrl(db.OwnerConnectionString)),
            ("MIGRATIONS_DIR", Path.Combine(Path.GetTempPath(), "does-not-exist-" + Guid.NewGuid().ToString("N")))));

        Assert.Equal(2, code);
        Assert.Contains("MIGRATIONS_DIR", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Deploy_is_refused_when_the_application_credential_is_actually_the_owner()
    {
        var db = await postgres.CreateEmptyDatabaseAsync();

        var (code, output) = await Run(Env(
            ("MIGRATION_DATABASE_URL", AsUrl(db.OwnerConnectionString)),
            ("DATABASE_URL", AsUrl(db.OwnerConnectionString)), // misconfiguration: app runs as the owner
            ("MIGRATIONS_DIR", PostgresFixture.RealMigrationsDirectory)));

        Assert.Equal(1, code);
        Assert.Contains("not restricted", output, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("owner-pw", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_restricted_check_passes_for_the_provisioned_app_role()
    {
        var db = await postgres.CreateDatabaseAsync();

        Assert.Empty(await AppRole.FindProblemsAsync(db.AppConnectionString));
        Assert.NotEmpty(await AppRole.FindProblemsAsync(db.OwnerConnectionString));
    }

    private async Task<(TestDatabase Db, string Role, string Connection)> DatabaseWithExtraLogin(string grantSql)
    {
        var db = await postgres.CreateDatabaseAsync();
        var role = "probe_" + Guid.NewGuid().ToString("N");
        await postgres.ExecuteAsSuperuserAsync($"CREATE ROLE {role} LOGIN PASSWORD 'probe-pw' NOSUPERUSER NOBYPASSRLS");
        if (grantSql.Length > 0)
        {
            await postgres.ExecuteAsSuperuserAsync(grantSql.Replace("{role}", role, StringComparison.Ordinal));
        }

        var database = new NpgsqlConnectionStringBuilder(db.OwnerConnectionString).Database!;
        return (db, role, postgres.ConnectionFor(role, "probe-pw", database));
    }

    [Fact]
    public async Task The_check_flags_membership_in_the_owner_role()
    {
        var (_, _, connection) = await DatabaseWithExtraLogin($"GRANT {PostgresFixture.OwnerRole} TO {{role}}");

        var problems = await AppRole.FindProblemsAsync(connection);

        Assert.Contains(problems, p => p.Contains("member of the role that owns", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("pg_write_all_data")]
    [InlineData("pg_read_all_data")]
    [InlineData("pg_execute_server_program")]
    public async Task The_check_flags_privileged_builtin_memberships(string builtin)
    {
        var (_, _, connection) = await DatabaseWithExtraLogin($"GRANT {builtin} TO {{role}}");

        var problems = await AppRole.FindProblemsAsync(connection);

        Assert.Contains(problems, p => p.Contains(builtin, StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_check_flags_a_create_privilege_on_the_schema_even_before_trying_ddl()
    {
        var (db, role, connection) = await DatabaseWithExtraLogin(string.Empty);
        await using (var owner = new NpgsqlConnection(db.OwnerConnectionString))
        {
            await owner.OpenAsync();
            await using var grant = new NpgsqlCommand($"GRANT CREATE ON SCHEMA public TO {role}", owner);
            await grant.ExecuteNonQueryAsync();
        }

        var problems = await AppRole.FindProblemsAsync(connection);

        Assert.Contains(problems, p => p.Contains("CREATE privilege on schema public", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_plain_login_role_without_extra_grants_has_no_problems()
    {
        var (_, _, connection) = await DatabaseWithExtraLogin(string.Empty);

        Assert.Empty(await AppRole.FindProblemsAsync(connection));
    }

    [Fact]
    public async Task A_missing_application_credential_fails_the_deploy_by_default()
    {
        var db = await postgres.CreateEmptyDatabaseAsync();

        var (code, output) = await Run(Env(
            ("MIGRATION_DATABASE_URL", AsUrl(db.OwnerConnectionString)),
            ("MIGRATIONS_DIR", PostgresFixture.RealMigrationsDirectory)));

        Assert.Equal(1, code);
        Assert.Contains("SKIP_APP_CHECK", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SKIP_APP_CHECK_is_the_explicit_opt_out_for_a_migrate_only_run()
    {
        var db = await postgres.CreateEmptyDatabaseAsync();

        var (code, output) = await Run(Env(
            ("MIGRATION_DATABASE_URL", AsUrl(db.OwnerConnectionString)),
            ("MIGRATIONS_DIR", PostgresFixture.RealMigrationsDirectory),
            ("SKIP_APP_CHECK", "1")));

        Assert.True(code == 0, output);
        Assert.Contains("skipped", output, StringComparison.OrdinalIgnoreCase);
    }
}
