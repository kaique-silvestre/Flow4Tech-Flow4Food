using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Flow4Tech.Infrastructure.Audit;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Infrastructure.Outbox;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Npgsql;

namespace Flow4Tech.RestoreCheck;

/// <summary>
/// Used by <c>scripts/backup/restore-test.sh</c>. <c>seed</c> fills a migrated database with SYNTHETIC data of two organizations (rows, a verifiable audit chain each);
/// <c>journal</c> compares the migrations journal of the restored copy with the source's BEFORE the migrator runs (the migrator fills empty checksums and could hide a gap); <c>verify</c> compares a restored copy with its source: migrations with hashes, RLS with the application credential, audit chain per organization, row counts.
/// Credentials come only from environment variables (never argv, never printed): RESTORE_SOURCE_OWNER_URL, RESTORE_TARGET_OWNER_URL, RESTORE_TARGET_APP_URL,
/// RESTORE_SEED_OWNER_URL, RESTORE_SEED_APP_URL, MIGRATIONS_DIR. Exit 0 = every check passed, 1 = a check failed, 2 = bad usage.
/// </summary>
internal static class Entry
{
    private static readonly Guid OrgA = Guid.Parse("0197c000-0000-7000-8000-00000000000a");
    private static readonly Guid OrgB = Guid.Parse("0197c000-0000-7000-8000-00000000000b");
    private static readonly Guid UnitA = Guid.Parse("0197c000-0000-7000-8000-0000000000a1");
    private static readonly Guid UnitB = Guid.Parse("0197c000-0000-7000-8000-0000000000b1");
    private static readonly Guid[] Organizations = [OrgA, OrgB];

    private static async Task<int> Main(string[] args)
    {
        try
        {
            return args is ["seed"] ? await SeedAsync()
                : args is ["verify"] ? await VerifyAsync()
                : args is ["journal"] ? await JournalAsync()
                : Usage();
        }
        catch (Exception ex) when (ex is System.Data.Common.DbException or InvalidOperationException or IOException or FormatException)
        {
            // Provider messages name the failing object, not the password; connection strings are never printed.
            await Console.Out.WriteLineAsync($"restore-check: error: {ex.Message}");
            return 1;
        }
    }

    private static int Usage()
    {
        Console.Error.WriteLine("usage: Flow4Tech.RestoreCheck seed | verify (configuration by environment variables, see the script)");
        return 2;
    }

    private static string Url(string name) =>
        DatabaseUrl.Resolve(null, Environment.GetEnvironmentVariable(name)) ?? throw new InvalidOperationException($"{name} is not set.");

    private static async Task<int> SeedAsync()
    {
        await using var owner = NpgsqlDataSource.Create(Url("RESTORE_SEED_OWNER_URL"));
        await using var app = NpgsqlDataSource.Create(Url("RESTORE_SEED_APP_URL"));
        var ownerTenant = new TenantDatabase(owner);
        foreach (var (org, unit, prefix, cents) in new[] { (OrgA, UnitA, "A", 1000L), (OrgB, UnitB, "B", 1077L) })
        {
            await using var tx = await ownerTenant.BeginAsync(new OrganizationContext(org, unit));
            await ExecAsync(tx, "INSERT INTO organizacoes (id, nome) VALUES (@o, @n)", ("o", org), ("n", $"{prefix}-Bar sintetico"));
            await ExecAsync(tx, "INSERT INTO unidades (id, organizacao_id, nome) VALUES (@u, @o, @n)", ("u", unit), ("o", org), ("n", $"{prefix}-Centro"));
            for (var i = 1; i <= 25; i++)
            {
                await ExecAsync(
                    tx,
                    "INSERT INTO amostra_itens (id, organizacao_id, unidade_id, nome, valor_centavos) VALUES (@i, @o, @u, @n, @v)",
                    ("i", Guid.CreateVersion7()), ("o", org), ("u", unit), ("n", $"{prefix}-Item {i}"), ("v", cents + i));
            }

            await tx.CommitAsync();
        }

        var clock = new SystemClock();
        var tenant = new TenantDatabase(app);
        var log = new PostgresAuditLog(tenant, clock);
        foreach (var (org, unit, count) in new[] { (OrgA, UnitA, 30), (OrgB, UnitB, 12) })
        {
            for (var i = 1; i <= count; i++)
            {
                await log.RecordDetachedAsync(new OrganizationContext(org, unit), new AuditEntry
                {
                    Action = "sessao:trocar-unidade",
                    Result = AuditResult.Sucesso,
                    UserId = Guid.Parse("0197c000-0000-7000-8000-0000000000c1"),
                    SessionId = Guid.Parse("0197c000-0000-7000-8000-0000000000d1"),
                    UnitId = unit,
                    ObjectType = "unidade",
                    ObjectId = "sintetico-" + i.ToString(CultureInfo.InvariantCulture),
                    Before = new JsonObject { ["nome"] = "antes-" + i.ToString(CultureInfo.InvariantCulture) },
                    After = new JsonObject { ["nome"] = "depois-" + i.ToString(CultureInfo.InvariantCulture) },
                });
            }
        }

        await Console.Out.WriteLineAsync("restore-check: seeded 2 synthetic organizations (25 items and an audit chain each)");
        return 0;
    }

    private static async Task<int> VerifyAsync()
    {
        var directory = Environment.GetEnvironmentVariable("MIGRATIONS_DIR") is { Length: > 0 } d ? d : throw new InvalidOperationException("MIGRATIONS_DIR is not set.");
        await using var source = NpgsqlDataSource.Create(Url("RESTORE_SOURCE_OWNER_URL"));
        await using var target = NpgsqlDataSource.Create(Url("RESTORE_TARGET_OWNER_URL"));
        await using var app = NpgsqlDataSource.Create(Url("RESTORE_TARGET_APP_URL"));
        var failures = new List<string>();

        failures.AddRange(await CheckMigrationsAsync(target, directory));
        failures.AddRange(await CheckRowCountsAsync(source, target));
        failures.AddRange(await CheckRlsAsync(source, target, app));
        failures.AddRange(await CheckAuditChainsAsync(source, app));

        foreach (var failure in failures)
        {
            await Console.Out.WriteLineAsync($"restore-check: FAIL {failure}");
        }

        await Console.Out.WriteLineAsync(failures.Count == 0 ? "restore-check: all checks passed" : $"restore-check: {failures.Count} check(s) failed");
        return failures.Count == 0 ? 0 : 1;
    }

    private static async Task<int> JournalAsync()
    {
        await using var source = NpgsqlDataSource.Create(Url("RESTORE_SOURCE_OWNER_URL"));
        await using var target = NpgsqlDataSource.Create(Url("RESTORE_TARGET_OWNER_URL"));
        var expected = await ListAsync(source, "SELECT version || ' ' || coalesce(checksum, '<null>') FROM schema_migrations ORDER BY version");
        var actual = await ListAsync(target, "SELECT version || ' ' || coalesce(checksum, '<null>') FROM schema_migrations ORDER BY version");
        var failures = expected.Except(actual, StringComparer.Ordinal).Select(e => $"journal: restored copy lacks or differs on '{e}'")
            .Concat(actual.Except(expected, StringComparer.Ordinal).Select(e => $"journal: restored copy has the extra or different entry '{e}'")).ToList();
        foreach (var failure in failures)
        {
            await Console.Out.WriteLineAsync($"restore-check: FAIL {failure}");
        }

        await Console.Out.WriteLineAsync(failures.Count == 0 ? $"restore-check: journal {expected.Count} entries identical to the source before the migrator" : $"restore-check: journal differs ({failures.Count})");
        return failures.Count == 0 ? 0 : 1;
    }

    /// <summary>Runbook check 2: every file of the repository is recorded in schema_migrations with its SHA-256 (line endings normalized, as the runner does).</summary>
    private static async Task<List<string>> CheckMigrationsAsync(NpgsqlDataSource target, string directory)
    {
        var failures = new List<string>();
        var recorded = new Dictionary<string, string?>(StringComparer.Ordinal);
        await using (var command = target.CreateCommand("SELECT version, checksum FROM schema_migrations"))
        await using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                recorded[reader.GetString(0)] = await reader.IsDBNullAsync(1) ? null : reader.GetString(1);
            }
        }

        var files = Directory.EnumerateFiles(directory, "*.sql").Order(StringComparer.Ordinal).ToList();
        foreach (var file in files)
        {
            var version = Path.GetFileNameWithoutExtension(file);
            var text = (await File.ReadAllTextAsync(file)).Replace("\r\n", "\n", StringComparison.Ordinal);
            var checksum = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
            if (!recorded.TryGetValue(version, out var stored))
            {
                failures.Add($"migration {version} is not recorded in schema_migrations");
            }
            else if (!string.Equals(stored, checksum, StringComparison.OrdinalIgnoreCase))
            {
                failures.Add($"migration {version} was recorded with a different checksum");
            }
        }

        var extra = recorded.Keys.Except(files.Select(Path.GetFileNameWithoutExtension), StringComparer.Ordinal).ToList();
        failures.AddRange(extra.Select(v => $"schema_migrations records {v}, which is not in the repository"));
        await Console.Out.WriteLineAsync($"restore-check: migrations {files.Count} files checked against schema_migrations");
        return failures;
    }

    /// <summary>Same row count in every table of the public schema, source against restored copy (both read with the owner credential).</summary>
    private static async Task<List<string>> CheckRowCountsAsync(NpgsqlDataSource source, NpgsqlDataSource target)
    {
        var failures = new List<string>();
        var tables = await TablesAsync(source);
        long total = 0;
        foreach (var table in tables)
        {
            var expected = await CountAsync(source, table);
            var actual = await CountOrMissingAsync(target, table);
            total += expected;
            if (actual != expected)
            {
                failures.Add($"table {table}: source has {expected} rows, restored copy has {(actual is null ? "no table" : actual.Value.ToString(CultureInfo.InvariantCulture))}");
            }
        }

        await Console.Out.WriteLineAsync($"restore-check: row counts {tables.Count} tables, {total} rows compared");
        return failures;
    }

    /// <summary>
    /// Runbook check 3. The list of protected tables comes from the SOURCE (a table that lost RLS in the copy must not drop out of the check): every table must exist in the copy with the
    /// same RLS flags and policies; then the application credential sees no row of those tables without a tenant context, and only its own organization's with one.
    /// </summary>
    private static async Task<List<string>> CheckRlsAsync(NpgsqlDataSource source, NpgsqlDataSource target, NpgsqlDataSource app)
    {
        var failures = new List<string>();
        var expected = await RlsSignaturesAsync(source);
        var actual = await RlsSignaturesAsync(target);
        foreach (var (table, signature) in expected)
        {
            if (!actual.TryGetValue(table, out var found))
            {
                failures.Add($"table {table} is missing in the restored copy");
            }
            else if (!string.Equals(signature, found, StringComparison.Ordinal))
            {
                failures.Add($"table {table}: row level security or policies differ from the source (source '{signature}', copy '{found}')");
            }
        }

        failures.AddRange(actual.Keys.Except(expected.Keys, StringComparer.Ordinal).Select(t => $"table {t} exists only in the restored copy"));

        var tables = await ProtectedTablesAsync(source);
        if (tables.Count == 0)
        {
            failures.Add("no table with row level security found in the source");
        }

        foreach (var table in tables)
        {
            var visible = await CountOrDeniedAsync(app, table);
            if (visible is > 0)
            {
                failures.Add($"table {table}: the application credential sees {visible} rows without a tenant context");
            }
        }

        var database = new TenantDatabase(app);
        await using (var tx = await database.BeginAsync(new OrganizationContext(OrgA, UnitA)))
        {
            var own = await ScalarAsync(tx, "SELECT count(*) FROM amostra_itens WHERE organizacao_id = @o", ("o", OrgA));
            var other = await ScalarAsync(tx, "SELECT count(*) FROM amostra_itens WHERE organizacao_id = @o", ("o", OrgB));
            if (own != 25 || other != 0)
            {
                failures.Add($"with the context of one organization the application credential sees {own} own rows (expected 25) and {other} of the other (expected 0)");
            }
        }

        await Console.Out.WriteLineAsync($"restore-check: RLS {expected.Count} tables have the same flags and policies as the source; {tables.Count} protected tables seen as zero rows without a tenant context");
        return failures;
    }

    /// <summary>Per table of the public schema: RLS enabled, forced, and every policy (name, command, roles, expressions), as one comparable string.</summary>
    private static async Task<Dictionary<string, string>> RlsSignaturesAsync(NpgsqlDataSource source)
    {
        const string sql = "SELECT c.relname, c.relrowsecurity::text || '/' || c.relforcerowsecurity::text || '/' || coalesce((SELECT string_agg(p.policyname || ':' || p.cmd || ':' || p.permissive || ':' || p.roles::text || ':' || coalesce(p.qual, '') || ':' || coalesce(p.with_check, ''), ' | ' ORDER BY p.policyname) FROM pg_policies p WHERE p.schemaname = n.nspname AND p.tablename = c.relname), '') " +
            "FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = 'public' AND c.relkind IN ('r', 'p') ORDER BY c.relname";
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        await using var command = source.CreateCommand(sql);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            result[reader.GetString(0)] = reader.GetString(1);
        }

        return result;
    }

    /// <summary>Runbook check 4: the chain of every organization verifies and ends where the source's chain ended (a shorter copy is a truncation).</summary>
    private static async Task<List<string>> CheckAuditChainsAsync(NpgsqlDataSource source, NpgsqlDataSource app)
    {
        var failures = new List<string>();
        var clock = new SystemClock();
        var tenant = new TenantDatabase(app);
        var verifier = new AuditChainVerifier(tenant, new OutboxWriter(clock), clock);
        foreach (var org in Organizations)
        {
            var anchor = await SourceHeadAsync(source, org);
            var result = await verifier.VerifyAsync(new OrganizationContext(org, Guid.Empty), anchor);
            if (!result.IsValid)
            {
                failures.Add($"audit chain of {org}: {string.Join(", ", result.Violations.Select(v => $"{v.Kind} at {v.Sequence}"))}");
            }
            else if (result.Records == 0)
            {
                failures.Add($"audit chain of {org} is empty");
            }

            await Console.Out.WriteLineAsync($"restore-check: audit chain {org}: {(result.IsValid ? "valid" : "INVALID")}, {result.Records} records");
        }

        return failures;
    }

    private static async Task<AuditHead?> SourceHeadAsync(NpgsqlDataSource source, Guid org)
    {
        var database = new TenantDatabase(source);
        await using var tx = await database.BeginAsync(new OrganizationContext(org, Guid.Empty));
        await using var command = new NpgsqlCommand("SELECT sequencia, encode(hash, 'hex') FROM auditoria_registros WHERE organizacao_id = @o ORDER BY sequencia DESC LIMIT 1", tx.Connection, tx.Transaction);
        command.Parameters.AddWithValue("o", org);
        await using var reader = await command.ExecuteReaderAsync();
        return await reader.ReadAsync() ? new AuditHead(reader.GetInt64(0), reader.GetString(1)) : null;
    }

    private static async Task<List<string>> TablesAsync(NpgsqlDataSource source) =>
        await ListAsync(source, "SELECT tablename FROM pg_tables WHERE schemaname = 'public' ORDER BY tablename");

    private static async Task<List<string>> ProtectedTablesAsync(NpgsqlDataSource source) =>
        await ListAsync(source, "SELECT c.relname FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = 'public' AND c.relkind IN ('r', 'p') AND c.relrowsecurity ORDER BY c.relname");

    private static async Task<List<string>> ListAsync(NpgsqlDataSource source, string sql)
    {
        var names = new List<string>();
        await using var command = source.CreateCommand(sql);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            names.Add(reader.GetString(0));
        }

        return names;
    }

    // Table names come from the catalog of the database itself, quoted by the server (format %I), never from input.
    private static async Task<long> CountAsync(NpgsqlDataSource source, string table) =>
        await CountOrMissingAsync(source, table) ?? throw new InvalidOperationException($"table {table} is missing");

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The table name is read from pg_tables and quoted with quote_ident by the server.")]
    private static async Task<long?> CountOrMissingAsync(NpgsqlDataSource source, string table)
    {
        await using var connection = await source.OpenConnectionAsync();
        await using var command = new NpgsqlCommand("SELECT CASE WHEN to_regclass(quote_ident(@t)) IS NULL THEN NULL ELSE (xpath('/row/c/text()', query_to_xml(format('SELECT count(*) AS c FROM %I', @t), false, true, '')))[1]::text::bigint END", connection);
        command.Parameters.AddWithValue("t", table);
        var value = await command.ExecuteScalarAsync();
        return value is null or DBNull ? null : Convert.ToInt64(value, CultureInfo.InvariantCulture);
    }

    /// <summary>Rows the credential sees; an error from the database (the policy raising without a context) also counts as seeing nothing.</summary>
    private static async Task<long?> CountOrDeniedAsync(NpgsqlDataSource app, string table)
    {
        try
        {
            return await CountOrMissingAsync(app, table);
        }
        catch (PostgresException)
        {
            return 0;
        }
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "Only called with fixed SQL literals of this file.")]
    private static async Task<long> ScalarAsync(TenantTransaction tx, string sql, params (string Name, object Value)[] args)
    {
        await using var command = new NpgsqlCommand(sql, tx.Connection, tx.Transaction);
        foreach (var (name, value) in args)
        {
            command.Parameters.AddWithValue(name, value);
        }

        return Convert.ToInt64(await command.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "Only called with fixed SQL literals of this file.")]
    private static async Task ExecAsync(TenantTransaction tx, string sql, params (string Name, object Value)[] args)
    {
        await using var command = new NpgsqlCommand(sql, tx.Connection, tx.Transaction);
        foreach (var (name, value) in args)
        {
            command.Parameters.AddWithValue(name, value);
        }

        await command.ExecuteNonQueryAsync();
    }

    private sealed class SystemClock : IClock
    {
        public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
    }
}
