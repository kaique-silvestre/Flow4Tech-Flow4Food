using Npgsql;

namespace Flow4Tech.Isolation.Tests;

/// <summary>
/// F4-0248 (Fix 5), static guard over the REAL schema: a unique index or constraint on a table of an organization that does not name <c>organizacao_id</c> is a key shared by every organization, and an insert
/// that collides with a row the RLS hides answers differently from a new value (500, 409 "in use"): it tells one organization that a value exists in another. The only keys without the organization are the
/// primary key on a server-generated <c>id</c> (nobody chooses it) and the short, written list below. The ids a device chooses (<see cref="ClientChosenIds"/>) must have the composite key of migration 0310 (comandas: 0345).
/// </summary>
[Collection(PostgresDefinition.Name)]
public sealed class UniqueKeysIncludeOrganizationIntegrationTests(PostgresFixture postgres)
{
    /// <summary>Tables whose id is chosen by the client (migrations 0310 and 0345): their primary key must be (organizacao_id, id).</summary>
    private static readonly string[] ClientChosenIds = ["pagamentos", "vouchers", "lancamentos_fiado", "divisoes", "rodadas", "comandas"];

    /// <summary>(table, columns of the key) -> why a key without the organization is right. Short on purpose: a new entry needs a reason.</summary>
    private static readonly Dictionary<(string Table, string Columns), string> Exceptions = new()
    {
        [("identidade_emails", "email")] = "global e-mail -> account lookup before any organization is known (login, recovery); no privilege for the application role, reached only through SECURITY DEFINER functions (RlsArchitectureIntegrationTests.Exempt)",
        [("calendario_assinatura_hashes", "token_hash")] = "the hash of a 256-bit iCal token is unique in the world: the public feed finds the organization by it before any context exists; no privilege for the application role, reached only through a SECURITY DEFINER function",
        [("operacao_organizacoes", "chave")] = "the creation key is chosen by the OPERATOR of the console, not by an organization; no privilege for the application role, only the console role reads it",
        [("plataforma_funcionalidades", "funcionalidade")] = "a PLATFORM rule table (F4-0283): organizacao_id and unidade_id name the TARGET of a switch set by a platform administrator, not the owner of the row; no privilege for the application role, only the platform credential reads it (RlsArchitectureIntegrationTests.Exempt)",
        [("identidades_externas", "provedor, sub")] = "the subject a Google account presents is unique in the world: the login finds the account before any organization is known",
    };

    private const string IndexesSql = """
        SELECT c.relname,
               i.relname,
               ix.indisprimary,
               coalesce((SELECT string_agg(a.attname, ', ' ORDER BY k.ord)
                           FROM unnest(ix.indkey::int2[]) WITH ORDINALITY AS k(attnum, ord)
                           JOIN pg_attribute a ON a.attrelid = c.oid AND a.attnum = k.attnum), ''),
               pg_get_indexdef(ix.indexrelid)
          FROM pg_index ix
          JOIN pg_class c ON c.oid = ix.indrelid
          JOIN pg_class i ON i.oid = ix.indexrelid
          JOIN pg_namespace n ON n.oid = c.relnamespace
         WHERE n.nspname = 'public' AND ix.indisunique AND c.relkind IN ('r', 'p') AND NOT c.relispartition
           AND EXISTS (SELECT 1 FROM pg_attribute a WHERE a.attrelid = c.oid AND a.attnum > 0 AND NOT a.attisdropped AND a.attname = 'organizacao_id')
         ORDER BY c.relname, i.relname
        """;

    [Fact]
    public async Task Real_migrations_have_no_unique_key_shared_across_organizations()
    {
        var db = await postgres.CreateDatabaseAsync();
        var violations = await ViolationsAsync(db.OwnerConnectionString);
        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));
    }

    [Fact]
    public async Task A_unique_key_without_the_organization_and_a_client_chosen_id_without_the_composite_key_are_reported()
    {
        var db = await postgres.CreateDatabaseAsync();
        await using (var owner = new NpgsqlConnection(db.OwnerConnectionString))
        {
            await owner.OpenAsync();
            await using var command = new NpgsqlCommand("""
                CREATE TABLE plantada (id uuid PRIMARY KEY, organizacao_id uuid NOT NULL, nome text NOT NULL, UNIQUE (nome));
                CREATE TABLE plantada_ok (id uuid PRIMARY KEY, organizacao_id uuid NOT NULL, nome text NOT NULL, UNIQUE (organizacao_id, nome));
                ALTER TABLE rodadas DROP CONSTRAINT rodadas_pkey;
                ALTER TABLE rodadas ADD PRIMARY KEY (id);
                """, owner);
            await command.ExecuteNonQueryAsync();
        }

        var violations = await ViolationsAsync(db.OwnerConnectionString);

        Assert.Contains(violations, v => v.StartsWith("plantada: ", StringComparison.Ordinal) && v.Contains("nome", StringComparison.Ordinal));
        Assert.Contains(violations, v => v.StartsWith("rodadas: ", StringComparison.Ordinal));
        Assert.DoesNotContain(violations, v => v.StartsWith("plantada_ok: ", StringComparison.Ordinal));
        Assert.DoesNotContain(violations, v => v.StartsWith("plantada: plantada_pkey", StringComparison.Ordinal));
    }

    private static async Task<List<string>> ViolationsAsync(string connectionString)
    {
        var violations = new List<string>();
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(IndexesSql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var (table, index, primary, columns, definition) = (reader.GetString(0), reader.GetString(1), reader.GetBoolean(2), reader.GetString(3), reader.GetString(4));
            var names = columns.Split(", ", StringSplitOptions.RemoveEmptyEntries);
            if (names.Contains("organizacao_id") || (columns.Length == 0 && definition.Contains("organizacao_id", StringComparison.Ordinal)))
            {
                continue;
            }

            if (primary && columns == "id" && !ClientChosenIds.Contains(table))
            {
                continue;
            }

            if (Exceptions.ContainsKey((table, columns)))
            {
                continue;
            }

            var why = primary && ClientChosenIds.Contains(table)
                ? "the id is chosen by the device: the primary key must be (organizacao_id, id), migrations 0310 and 0345"
                : "unique key without organizacao_id: a value of another organization collides here and the answer tells it";
            violations.Add($"{table}: {index} ({columns}) {why}");
        }

        return violations;
    }
}
