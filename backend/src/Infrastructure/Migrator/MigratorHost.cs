using Flow4Tech.Infrastructure.Data;

namespace Flow4Tech.Infrastructure.Migrator;

/// <summary>
/// Deploy step, configured only by environment variables:
/// <list type="bullet">
/// <item><c>MIGRATION_DATABASE_URL</c> or <c>ConnectionStrings__Migration</c> (required): OWNER credential.</item>
/// <item><c>APP_DB_PASSWORD</c> (optional): gives <c>flow4tech_app</c> LOGIN + this password (idempotent).</item>
/// <item><c>OPERATOR_DB_PASSWORD</c> (optional): gives <c>flow4tech_operador</c> (the operator console role, F4-0250) LOGIN + this password (idempotent). The console connects with it through <c>OPERATOR_DATABASE_URL</c>. WITHOUT the variable a role that has a login ends NOLOGIN with its password cleared (F4-0267; failing the run if that cannot be done) and its open sessions are ended when the owner credential may, so a login lasts only while the variable is set.</item>
/// <item><c>PLATFORM_DB_PASSWORD</c> (optional): gives <c>flow4tech_plataforma</c> (the Control Tower role, F4-0275) LOGIN + this password (idempotent); without it the role ends without a login. The API reads it through <c>PLATFORM_DATABASE_URL</c>.</item>
/// <item><c>DATABASE_URL</c> or <c>ConnectionStrings__Default</c> (required unless SKIP_APP_CHECK=1): the APPLICATION credential, verified to be restricted.</item>
/// <item><c>SKIP_APP_CHECK</c> (<c>1</c>): explicit opt-out for a migrate-only run. Without it a missing application credential FAILS the run (the check is required by default).</item>
/// <item><c>MIGRATIONS_DIR</c> (optional): defaults to <c>migrations</c> next to the binaries.</item>
/// </list>
/// Exit codes: 0 ok, 1 failed (migration or unrestricted application credential), 2 bad configuration. Never prints a secret.
/// </summary>
internal static class MigratorHost
{
    public const int MinimumOperatorPasswordLength = 24;

    public static async Task<int> RunAsync(Func<string, string?> environment, TextWriter output, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(output);

        string owner;
        string? app;
        string directory;
        try
        {
            owner = DatabaseUrl.Resolve(environment("ConnectionStrings__Migration"), environment("MIGRATION_DATABASE_URL"))
                ?? throw new InvalidOperationException("No migration (owner) credential: set MIGRATION_DATABASE_URL (postgres://...) or ConnectionStrings__Migration.");
            app = DatabaseUrl.Resolve(environment("ConnectionStrings__Default"), environment("DATABASE_URL"));
            directory = environment("MIGRATIONS_DIR") is { Length: > 0 } configured ? configured : Path.Combine(AppContext.BaseDirectory, "migrations");
            if (environment("OPERATOR_DB_PASSWORD") is { Length: > 0 and < MinimumOperatorPasswordLength })
            {
                throw new InvalidOperationException($"OPERATOR_DB_PASSWORD is too short: the console role has database-wide reach, use at least {MinimumOperatorPasswordLength} characters.");
            }

            if (environment("PLATFORM_DB_PASSWORD") is { Length: > 0 and < MinimumOperatorPasswordLength })
            {
                throw new InvalidOperationException($"PLATFORM_DB_PASSWORD is too short: the platform role reaches every administrator, use at least {MinimumOperatorPasswordLength} characters.");
            }

            if (!Directory.Exists(directory))
            {
                throw new InvalidOperationException($"Migrations directory not found (MIGRATIONS_DIR): {directory}");
            }
        }
        catch (Exception ex) when (ex is FormatException or InvalidOperationException)
        {
            await output.WriteLineAsync($"migrate: configuration error: {ex.Message}");
            return 2;
        }

        try
        {
            // The database of a test environment may be asleep (F4-0384). When it does not come up, the migration below fails with the real reason.
            _ = await EsperaDoBanco.EsperarAsync(owner, TimeSpan.FromSeconds(60), cancellationToken);
            var applied = await MigrationRunner.ApplyAsync(owner, directory, cancellationToken);
            await output.WriteLineAsync(applied.Count == 0 ? "migrate: schema already up to date" : $"migrate: applied {string.Join(", ", applied)}");

            if (environment("APP_DB_PASSWORD") is { Length: > 0 } password)
            {
                await AppRole.SetLoginAsync(owner, password, cancellationToken);
                await output.WriteLineAsync($"migrate: role {AppRole.Name} has LOGIN and the configured password");
            }
            else
            {
                await output.WriteLineAsync("migrate: APP_DB_PASSWORD not set, role provisioning skipped");
            }

            if (environment("OPERATOR_DB_PASSWORD") is { Length: > 0 } operatorPassword)
            {
                await OperatorRole.SetLoginAsync(owner, operatorPassword, cancellationToken);
                await output.WriteLineAsync($"migrate: role {OperatorRole.Name} has LOGIN and the configured password");
            }

            else
            {
                // Without the variable the console role must END without a login, whatever it was before (a login given in an earlier deploy would keep the old password alive).
                LoginRemoval? removal;
                try
                {
                    removal = await OperatorRole.RemoveLoginAsync(owner, cancellationToken);
                }
                catch (System.Data.Common.DbException ex)
                {
                    await output.WriteLineAsync($"migrate: OPERATOR_DB_PASSWORD not set and role {OperatorRole.Name} HAS a login that could NOT be removed ({ex.Message}): the operator console login is still open, so this deploy fails. Fix the owner credential's rights on the role, or run ALTER ROLE {OperatorRole.Name} NOLOGIN PASSWORD NULL as a superuser");
                    return 1;
                }

                await output.WriteLineAsync(DescribeRemoval(removal));
            }

            if (environment("PLATFORM_DB_PASSWORD") is { Length: > 0 } platformPassword)
            {
                await PlatformRole.SetLoginAsync(owner, platformPassword, cancellationToken);
                await output.WriteLineAsync($"migrate: role {PlatformRole.Name} has LOGIN and the configured password");
            }
            else
            {
                var hadLogin = await PlatformRole.RemoveLoginAsync(owner, cancellationToken);
                await output.WriteLineAsync(hadLogin switch
                {
                    null => $"migrate: PLATFORM_DB_PASSWORD not set: role {PlatformRole.Name} does not exist, nothing to remove",
                    true => $"migrate: PLATFORM_DB_PASSWORD not set: login of role {PlatformRole.Name} REMOVED (password cleared). The Control Tower cannot connect until the variable is set again",
                    false => $"migrate: PLATFORM_DB_PASSWORD not set: role {PlatformRole.Name} has NO login (nothing to remove)",
                });
            }

            await PlatformRole.EnsureConsoleMembershipAsync(owner, cancellationToken);
            var platformProblems = await AppRole.FindProblemsOfRoleAsync(owner, PlatformRole.Name, cancellationToken);
            if (platformProblems is { Count: > 0 })
            {
                await output.WriteLineAsync($"migrate: the Control Tower role is not restricted: {string.Join("; ", platformProblems)}");
                return 1;
            }

            // The console role's membership in the application role is not carried by a dump: ensured on every run, before the check below reports it.
            await OperatorRole.EnsureMembershipAsync(owner, cancellationToken);

            // The console role must be restricted whether or not it has a login (checked from the catalog, with the owner connection).
            var operatorProblems = await AppRole.FindProblemsOfRoleAsync(owner, OperatorRole.Name, cancellationToken);
            if (operatorProblems is { Count: > 0 })
            {
                await output.WriteLineAsync($"migrate: the operator console role is not restricted: {string.Join("; ", operatorProblems)}");
                return 1;
            }

            if (operatorProblems is not null)
            {
                await output.WriteLineAsync($"migrate: role {OperatorRole.Name} verified (no superuser, no BYPASSRLS, no table ownership, no CREATE on public)");
            }

            if (app is null)
            {
                if (environment("SKIP_APP_CHECK") is not ("1" or "true"))
                {
                    await output.WriteLineAsync("migrate: no application credential configured (DATABASE_URL / ConnectionStrings__Default), so the restricted-credential check cannot run; configure it, or set SKIP_APP_CHECK=1 for a migrate-only run (never in staging/production)");
                    return 1;
                }

                await output.WriteLineAsync("migrate: SKIP_APP_CHECK is set, restricted-credential check skipped");
                return 0;
            }

            var problems = await AppRole.FindProblemsAsync(app, cancellationToken);
            if (problems.Count > 0)
            {
                await output.WriteLineAsync($"migrate: the application credential is not restricted: {string.Join("; ", problems)}");
                return 1;
            }

            await output.WriteLineAsync("migrate: application credential verified (no superuser, no BYPASSRLS, no table ownership, no DDL)");
            return 0;
        }
        catch (Exception ex) when (ex is System.Data.Common.DbException or InvalidOperationException or IOException)
        {
            // Provider messages name the failing object, not the password; the connection strings are never printed.
            await output.WriteLineAsync($"migrate: failed: {ex.Message}");
            return 1;
        }
    }

    private static string DescribeRemoval(LoginRemoval? removal)
    {
        const string head = "migrate: OPERATOR_DB_PASSWORD not set: ";
        if (removal is null)
        {
            return $"{head}role {OperatorRole.Name} does not exist, nothing to remove";
        }

        var state = removal.HadLogin
            ? $"login of role {OperatorRole.Name} REMOVED (password cleared)"
            : $"role {OperatorRole.Name} has NO login (nothing to remove)";
        var sessions = (removal.SessionsEnded, removal.SessionsRemaining) switch
        {
            (0, 0) => "",
            (var ended, 0) => $"; {ended} open session(s) ended",
            (var ended, var remaining) => $"; {ended} open session(s) ended, {remaining} open session(s) NOT ended (the migration credential may not terminate them): they last until they disconnect",
        };
        return $"{head}{state}{sessions}. The operator console cannot connect until the variable is set again";
    }
}
