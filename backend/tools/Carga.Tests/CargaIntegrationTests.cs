using Flow4Tech.Carga;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Isolation.Tests;
using Flow4Tech.Kernel;
using Npgsql;

namespace Flow4Tech.Carga.Tests;

/// <summary>The command line of the volume tool against a real PostgreSQL: roles, migrations, row-level security and constraints are the production ones.</summary>
[Collection(PostgresDefinition.Name)]
public sealed class CargaIntegrationTests(PostgresFixture postgres) : IDisposable
{
    private static readonly DateOnly Fim = new(2026, 12, 18);

    private readonly string _saida = Path.Combine(Path.GetTempPath(), "carga-" + Guid.NewGuid().ToString("N"));

    private static PerfilDeVolume Perfil() => new(
        "teste",
        42,
        Fim,
        5,
        [
            new OrganizacaoDeVolume(0, "Casa A (teste)", 30, 3, 2, 6, 10, 20),
            new OrganizacaoDeVolume(1, "Casa B (teste)", 12, 2, 1, 4, 8, 12),
        ]);

    public void Dispose()
    {
        if (Directory.Exists(_saida))
        {
            Directory.Delete(_saida, true);
        }

        GC.SuppressFinalize(this);
    }

    private ConfiguracaoDeCarga Configuracao(TestDatabase db, bool escrever = true) => new(db.OwnerConnectionString, db.AppConnectionString, "carga-teste-senha-descartavel", _saida, Perfil(), escrever, null);

    private static async Task<long> ContarAsync(TestDatabase db, Guid org, string sql, params (string, object)[] parametros)
    {
        await using var fonte = NpgsqlDataSource.Create(db.AppConnectionString);
        await using var tx = await new TenantDatabase(fonte).BeginAsync(new OrganizationContext(org, Guid.Empty));
        return await Sql.EscalarAsync(tx, sql, parametros);
    }

    private static Guid OrganizacaoDe(int casa) => CatalogoDeVolume.Gerar(Perfil(), Perfil().Organizacoes[casa]).OrganizacaoId;

    [Fact]
    public async Task Generating_writes_the_history_of_both_houses_passes_every_check_and_a_second_run_changes_nothing()
    {
        var db = await postgres.CreateDatabaseAsync();

        Assert.Equal(0, await CargaMain.ExecutarAsync(Configuracao(db)));
        var orgA = OrganizacaoDe(0);
        var orgB = OrganizacaoDe(1);
        var comandasA = await ContarAsync(db, orgA, "SELECT count(*) FROM comandas");
        var comandasB = await ContarAsync(db, orgB, "SELECT count(*) FROM comandas");
        var eventosA = await ContarAsync(db, orgA, "SELECT count(*) FROM outbox_eventos");

        Assert.True(comandasA > 5 * 10);
        Assert.True(comandasB > 0 && comandasB < comandasA);

        // Creating the accounts goes through the real services, whose security events the worker of the in-process host may still be delivering: only the history has to be consumed.
        Assert.Equal(0, await ContarAsync(db, orgA, "SELECT count(*) FROM outbox_eventos WHERE processado_em IS NULL AND tipo NOT LIKE 'seguranca.%'"));
        var repassesA = await ContarAsync(db, orgA, "SELECT count(*) FROM contas_receber");
        var lancamentosA = await ContarAsync(db, orgA, "SELECT count(*) FROM lancamentos_financeiros");
        Assert.True(repassesA > 0);
        Assert.Equal(repassesA, await ContarAsync(db, orgA, "SELECT count(*) FROM pagamentos WHERE metodo IN ('credito', 'debito')"));
        Assert.True(lancamentosA > 0);
        Assert.Equal(0, await CargaMain.ExecutarAsync(Configuracao(db)));
        Assert.Equal((repassesA, lancamentosA), (await ContarAsync(db, orgA, "SELECT count(*) FROM contas_receber"), await ContarAsync(db, orgA, "SELECT count(*) FROM lancamentos_financeiros")));
        Assert.Equal(comandasA, await ContarAsync(db, orgA, "SELECT count(*) FROM comandas"));
        Assert.Equal(eventosA, await ContarAsync(db, orgA, "SELECT count(*) FROM outbox_eventos"));
        Assert.True(File.Exists(Path.Combine(_saida, "carga-volume.json")));
    }

    [Fact]
    public async Task A_planted_divergence_in_the_read_base_or_in_the_stock_fails_the_check()
    {
        var db = await postgres.CreateDatabaseAsync();
        Assert.Equal(0, await CargaMain.ExecutarAsync(Configuracao(db)));
        var org = OrganizacaoDe(0);
        await using var fonte = NpgsqlDataSource.Create(db.AppConnectionString);

        await using (var tx = await new TenantDatabase(fonte).BeginAsync(new OrganizationContext(org, Guid.Empty)))
        {
            _ = await Sql.ExecutarAsync(tx, "UPDATE relatorio_comandas SET total_centavos = total_centavos + 1 WHERE comanda_id = (SELECT comanda_id FROM relatorio_comandas WHERE estado = 'fechada' LIMIT 1)");
            await tx.CommitAsync();
        }

        Assert.Equal(1, await CargaMain.ExecutarAsync(Configuracao(db, escrever: false)));
        Assert.Contains("base de leitura", await File.ReadAllTextAsync(Path.Combine(_saida, "carga-verificacoes.json")), StringComparison.Ordinal);

        await using (var tx = await new TenantDatabase(fonte).BeginAsync(new OrganizationContext(org, Guid.Empty)))
        {
            _ = await Sql.ExecutarAsync(tx, "UPDATE relatorio_comandas SET total_centavos = total_centavos - 1 WHERE comanda_id = (SELECT comanda_id FROM relatorio_comandas WHERE estado = 'fechada' LIMIT 1)");
            _ = await Sql.ExecutarAsync(tx, "UPDATE estoque_saldos SET quantidade = quantidade + 1 WHERE insumo_id = (SELECT insumo_id FROM estoque_saldos LIMIT 1)");
            await tx.CommitAsync();
        }

        Assert.Equal(1, await CargaMain.ExecutarAsync(Configuracao(db, escrever: false)));
        Assert.Contains("estoque", await File.ReadAllTextAsync(Path.Combine(_saida, "carga-verificacoes.json")), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_database_that_is_not_local_is_refused_before_any_connection()
    {
        var remoto = new ConfiguracaoDeCarga("postgres://dono:x@staging-db.example.com:5432/flow4tech", "postgres://app:x@staging-db.example.com:5432/flow4tech", "x", _saida, Perfil(), true, null);

        _ = await Assert.ThrowsAsync<BancoNaoLocalException>(() => CargaMain.ExecutarAsync(remoto));
        Assert.False(Directory.Exists(_saida));
    }
}
