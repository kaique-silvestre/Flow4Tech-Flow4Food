using Flow4Tech.Infrastructure.Data;
using Npgsql;

namespace Flow4Tech.Isolation.Tests;

/// <summary>
/// F4-0297: the chart of accounts replaces the expense categories without losing a number. A database is migrated up to the migration BEFORE the chart, filled with known categories, bills and payments, then the chart
/// migration runs over that data: the bills, their totals and the expense side of the DRE (the SQL of the report, joining the category table) must read the same before and after.
/// </summary>
[Collection(PostgresDefinition.Name)]
public sealed class PlanoDeContasMigracaoIntegrationTests(PostgresFixture postgres)
{
    private const string Chart = "0411_plano_de_contas.sql";

    private static readonly Guid Org = Guid.Parse("0197c000-0000-7000-8000-00000000000c");
    private static readonly Guid Unit = Guid.Parse("0197c000-0000-7000-8000-0000000000c1");
    private static readonly Guid Insumos = Guid.Parse("0197c000-0000-7000-8000-0000000000d1");
    private static readonly Guid Aluguel = Guid.Parse("0197c000-0000-7000-8000-0000000000d2");
    private static readonly Guid Fornecedor = Guid.Parse("0197c000-0000-7000-8000-0000000000d3");

    private const string DreBefore = """
        SELECT k.id, k.nome, SUM(p.valor_centavos)::bigint, COUNT(*)::int
        FROM contas_pagar_pagamentos p
        JOIN contas_pagar c ON c.organizacao_id = p.organizacao_id AND c.id = p.conta_id
        JOIN categorias_despesa k ON k.organizacao_id = c.organizacao_id AND k.id = c.categoria_id
        WHERE c.unidade_id = @u AND p.pago_em BETWEEN '2026-01-01' AND '2026-12-31'
          AND NOT EXISTS (SELECT 1 FROM contas_pagar_estornos e WHERE e.organizacao_id = p.organizacao_id AND e.pagamento_id = p.id)
        GROUP BY k.id, k.nome ORDER BY SUM(p.valor_centavos) DESC, k.nome, k.id
        """;

    [Fact]
    public async Task Bills_and_the_expense_side_of_the_DRE_read_the_same_after_the_chart_migration()
    {
        var antes = Directory.CreateTempSubdirectory("migrations-before-chart").FullName;
        foreach (var file in Directory.EnumerateFiles(PostgresFixture.RealMigrationsDirectory, "*.sql").Where(f => string.CompareOrdinal(Path.GetFileName(f), Chart) < 0))
        {
            File.Copy(file, Path.Combine(antes, Path.GetFileName(file)));
        }

        var db = await postgres.CreateEmptyDatabaseAsync();
        Assert.NotEmpty(await MigrationRunner.ApplyAsync(db.OwnerConnectionString, antes));
        await SeedAsync(db.OwnerConnectionString);
        var dreAntes = await ReadAsync(db.OwnerConnectionString, DreBefore);
        var contasAntes = await ReadAsync(db.OwnerConnectionString, "SELECT id, categoria_id, valor_centavos, pago_centavos, situacao FROM contas_pagar ORDER BY id");
        Assert.Equal(2, dreAntes.Count);

        // Only the chart migration: the ones that came after it are not what this test compares (F4-0342).
        File.Copy(Path.Combine(PostgresFixture.RealMigrationsDirectory, Chart), Path.Combine(antes, Chart));
        Assert.Equal(["0411_plano_de_contas"], await MigrationRunner.ApplyAsync(db.OwnerConnectionString, antes));

        var dreDepois = await ReadAsync(db.OwnerConnectionString, DreBefore.Replace("categorias_despesa", "plano_contas", StringComparison.Ordinal));
        Assert.Equal(dreAntes, dreDepois);
        Assert.Equal(contasAntes, await ReadAsync(db.OwnerConnectionString, "SELECT id, categoria_id, valor_centavos, pago_centavos, situacao FROM contas_pagar ORDER BY id"));
        // Same ids and names, all expense categories, in the group the name says; the old table is still there, untouched.
        Assert.Equal(
            [[Aluguel.ToString("D"), "Aluguel", "despesa", "ocupacao", "True"], [Insumos.ToString("D"), "Insumos", "despesa", "cmv", "True"], [Fornecedor.ToString("D"), "Vale transporte", "despesa", "outras", "False"]],
            (await ReadAsync(db.OwnerConnectionString, "SELECT id, nome, tipo, grupo, ativo FROM plano_contas ORDER BY nome")).Select(l => (IReadOnlyList<string>)[.. l]).ToList());
        Assert.Equal(3, (await ReadAsync(db.OwnerConnectionString, "SELECT id FROM categorias_despesa")).Count);
    }

    private static async Task SeedAsync(string ownerConnection)
    {
        await using var source = NpgsqlDataSource.Create(ownerConnection);
        await using var tx = await new TenantDatabase(source).BeginAsync(new Kernel.OrganizationContext(Org, Unit));
        await Exec(tx, "INSERT INTO organizacoes (id, nome) VALUES (@o, 'Bar')", ("o", Org));
        await Exec(tx, "INSERT INTO unidades (id, organizacao_id, nome) VALUES (@u, @o, 'Centro')", ("u", Unit), ("o", Org));
        foreach (var (id, nome, ativo) in new[] { (Insumos, "Insumos", true), (Aluguel, "Aluguel", true), (Fornecedor, "Vale transporte", false) })
        {
            await Exec(tx, "INSERT INTO categorias_despesa (id, organizacao_id, nome, ativo, criado_em) VALUES (@i, @o, @n, @a, now())", ("i", id), ("o", Org), ("n", nome), ("a", ativo));
        }

        foreach (var (conta, categoria, valor, pago) in new[] { (Guid.CreateVersion7(), Insumos, 12_345L, 12_345L), (Guid.CreateVersion7(), Aluguel, 200_000L, 50_000L), (Guid.CreateVersion7(), Aluguel, 1_000L, 0L) })
        {
            await Exec(
                tx,
                "INSERT INTO contas_pagar (id, organizacao_id, unidade_id, grupo_id, parcela, parcelas, tipo, descricao, categoria_id, valor_centavos, vence_em, pago_centavos, situacao, criada_por, criada_em, atualizada_em) "
                + "VALUES (@i, @o, @u, @i, 1, 1, 'avulsa', 'Conta', @c, @v, '2026-06-10', @p, CASE WHEN @p = @v THEN 'paga' ELSE 'aberta' END, @i, now(), now())",
                ("i", conta), ("o", Org), ("u", Unit), ("c", categoria), ("v", valor), ("p", pago));
            if (pago > 0)
            {
                await Exec(tx, "INSERT INTO contas_pagar_pagamentos (id, organizacao_id, conta_id, valor_centavos, metodo, pago_em, usuario_id, criado_em) VALUES (@g, @o, @c, @v, 'pix', '2026-06-11', @g, now())", ("g", Guid.CreateVersion7()), ("o", Org), ("c", conta), ("v", pago));
            }
        }

        await tx.CommitAsync();
    }

    private static async Task Exec(TenantTransaction tx, string sql, params (string Name, object Value)[] args)
    {
        await using var command = new NpgsqlCommand(sql, tx.Connection, tx.Transaction);
        foreach (var (name, value) in args)
        {
            command.Parameters.AddWithValue(name, value);
        }

        await command.ExecuteNonQueryAsync();
    }

    private static async Task<List<List<string>>> ReadAsync(string ownerConnection, string sql)
    {
        await using var source = NpgsqlDataSource.Create(ownerConnection);
        await using var tx = await new TenantDatabase(source).BeginAsync(new Kernel.OrganizationContext(Org, Unit));
        await using var command = new NpgsqlCommand(sql, tx.Connection, tx.Transaction);
        command.Parameters.AddWithValue("u", Unit);
        await using var reader = await command.ExecuteReaderAsync();
        var lines = new List<List<string>>();
        while (await reader.ReadAsync())
        {
            lines.Add([.. Enumerable.Range(0, reader.FieldCount).Select(i => Convert.ToString(reader.GetValue(i), System.Globalization.CultureInfo.InvariantCulture) ?? "")]);
        }

        return lines;
    }
}
