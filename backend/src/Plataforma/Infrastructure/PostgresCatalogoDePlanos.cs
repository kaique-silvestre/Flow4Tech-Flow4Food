using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Kernel;
using Flow4Tech.Plataforma.Application;
using Microsoft.EntityFrameworkCore;

namespace Flow4Tech.Plataforma.Infrastructure;

internal sealed class PlanoDoCatalogoRow
{
    public Guid Id { get; set; }

    public string Nome { get; set; } = "";

    public long? PrecoCentavos { get; set; }

    public string Moeda { get; set; } = "";

    public int? LimiteUsuarios { get; set; }

    public int? LimiteUnidades { get; set; }

    public bool Ativo { get; set; }

    public DateTimeOffset CriadoEm { get; set; }

    public DateTimeOffset AtualizadoEm { get; set; }
}

/// <summary>The plan catalog on PostgreSQL (migration 0390, <c>plataforma_planos</c>), on the transaction of the platform unit of work in progress. The platform role has SELECT, INSERT and UPDATE: a plan is never deleted.</summary>
internal sealed class PostgresCatalogoDePlanos : ICatalogoDePlanos
{
    public async Task<IReadOnlyList<PlanoDaPlataforma>> ListarAsync(CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        var linhas = await context.Database.SqlQuery<PlanoDoCatalogoRow>(
            $"""
            SELECT id AS "Id", nome AS "Nome", preco_mensal_centavos AS "PrecoCentavos", moeda AS "Moeda", limite_usuarios AS "LimiteUsuarios", limite_unidades AS "LimiteUnidades",
                   ativo AS "Ativo", criado_em AS "CriadoEm", atualizado_em AS "AtualizadoEm"
              FROM plataforma_planos ORDER BY ativo DESC, lower(nome), id
            """).ToListAsync(cancellationToken);
        return [.. linhas.Select(Mapear)];
    }

    public async Task<PlanoDaPlataforma?> ObterAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        var linhas = await context.Database.SqlQuery<PlanoDoCatalogoRow>(
            $"""
            SELECT id AS "Id", nome AS "Nome", preco_mensal_centavos AS "PrecoCentavos", moeda AS "Moeda", limite_usuarios AS "LimiteUsuarios", limite_unidades AS "LimiteUnidades",
                   ativo AS "Ativo", criado_em AS "CriadoEm", atualizado_em AS "AtualizadoEm"
              FROM plataforma_planos WHERE id = {id}
            """).ToListAsync(cancellationToken);
        return linhas.Count == 0 ? null : Mapear(linhas[0]);
    }

    public async Task<bool> NomeEmUsoAsync(string nome, Guid? exceto, CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        var achados = await context.Database.SqlQuery<int>($"SELECT 1 AS \"Value\" FROM plataforma_planos WHERE lower(nome) = lower({nome}) AND id <> COALESCE({exceto}, '00000000-0000-0000-0000-000000000000'::uuid) LIMIT 1").ToListAsync(cancellationToken);
        return achados.Count > 0;
    }

    public async Task InserirAsync(PlanoDaPlataforma plano, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plano);
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        var preco = plano.PrecoMensal?.Cents;
        await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO plataforma_planos (id, nome, preco_mensal_centavos, moeda, limite_usuarios, limite_unidades, ativo, criado_em, atualizado_em)
            VALUES ({plano.Id}, {plano.Nome}, {preco}, {plano.PrecoMensal?.Currency ?? "BRL"}, {plano.LimiteUsuarios}, {plano.LimiteUnidades}, {plano.Ativo}, {plano.CriadoEm}, {plano.AtualizadoEm})
            """,
            cancellationToken);
    }

    public async Task<string> AtualizarAsync(PlanoDaPlataforma plano, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plano);
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        var preco = plano.PrecoMensal?.Cents;
        var moeda = plano.PrecoMensal?.Currency ?? "BRL";
        var respostas = await context.Database.SqlQuery<string>(
            $"SELECT plataforma_atualizar_plano({plano.Id}, {plano.Nome}, {preco}, {moeda}, {plano.LimiteUsuarios}, {plano.LimiteUnidades}, {plano.Ativo}, {plano.AtualizadoEm}) AS \"Value\"").ToListAsync(cancellationToken);
        return respostas.Single();
    }

    private static PlanoDaPlataforma Mapear(PlanoDoCatalogoRow l) =>
        new(l.Id, l.Nome, l.PrecoCentavos is { } centavos ? new Money(centavos, l.Moeda) : null, l.LimiteUsuarios, l.LimiteUnidades, l.Ativo, l.CriadoEm, l.AtualizadoEm);
}

internal sealed class RetencaoDoPlanoRow
{
    public Guid PlanoId { get; set; }

    public int QuenteMeses { get; set; }
}

/// <summary>The hot retention each plan overrides (migration 0530, <c>plataforma_planos_retencao</c>), on the transaction of the platform unit of work in progress.</summary>
internal sealed class PostgresRetencaoDosPlanos : IRetencaoDosPlanos
{
    public async Task<int?> QuenteAsync(Guid planoId, CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        var linhas = await context.Database.SqlQuery<int>($"SELECT quente_meses AS \"Value\" FROM plataforma_planos_retencao WHERE plano_id = {planoId} AND quente_meses IS NOT NULL").ToListAsync(cancellationToken);
        return linhas.Count == 0 ? null : linhas[0];
    }

    public async Task<IReadOnlyDictionary<Guid, int>> TodosAsync(CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        var linhas = await context.Database.SqlQuery<RetencaoDoPlanoRow>($"SELECT plano_id AS \"PlanoId\", quente_meses AS \"QuenteMeses\" FROM plataforma_planos_retencao WHERE quente_meses IS NOT NULL").ToListAsync(cancellationToken);
        return linhas.ToDictionary(l => l.PlanoId, l => l.QuenteMeses);
    }

    public async Task DefinirAsync(Guid planoId, int? quenteMeses, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO plataforma_planos_retencao (plano_id, quente_meses, atualizado_em) VALUES ({planoId}, {quenteMeses}, {agora})
            ON CONFLICT (plano_id) DO UPDATE SET quente_meses = EXCLUDED.quente_meses, atualizado_em = EXCLUDED.atualizado_em
            """,
            cancellationToken);
    }
}
