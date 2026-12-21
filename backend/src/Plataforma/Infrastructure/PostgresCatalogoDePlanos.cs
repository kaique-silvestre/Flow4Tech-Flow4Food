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

    public async Task AtualizarAsync(PlanoDaPlataforma plano, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plano);
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        var preco = plano.PrecoMensal?.Cents;
        await context.Database.ExecuteSqlAsync(
            $"""
            UPDATE plataforma_planos
               SET nome = {plano.Nome}, preco_mensal_centavos = {preco}, moeda = {plano.PrecoMensal?.Currency ?? "BRL"}, limite_usuarios = {plano.LimiteUsuarios},
                   limite_unidades = {plano.LimiteUnidades}, ativo = {plano.Ativo}, atualizado_em = {plano.AtualizadoEm}
             WHERE id = {plano.Id}
            """,
            cancellationToken);
    }

    private static PlanoDaPlataforma Mapear(PlanoDoCatalogoRow l) =>
        new(l.Id, l.Nome, l.PrecoCentavos is { } centavos ? new Money(centavos, l.Moeda) : null, l.LimiteUsuarios, l.LimiteUnidades, l.Ativo, l.CriadoEm, l.AtualizadoEm);
}
