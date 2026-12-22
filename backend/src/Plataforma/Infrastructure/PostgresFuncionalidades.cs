using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Plataforma;
using Flow4Tech.Plataforma.Application;
using Flow4Tech.Plataforma.Domain;
using Microsoft.EntityFrameworkCore;

namespace Flow4Tech.Plataforma.Infrastructure;

internal sealed class RegraRow
{
    public string Funcionalidade { get; set; } = "";

    public Guid? OrganizacaoId { get; set; }

    public Guid? UnidadeId { get; set; }

    public bool Ligada { get; set; }

    public string Motivo { get; set; } = "";

    public Guid AdministradorId { get; set; }

    public DateTimeOffset AlteradaEm { get; set; }

    public Guid? PlanoId { get; set; }
}

internal sealed class AutorRow
{
    public Guid Id { get; set; }

    public string Nome { get; set; } = "";
}

/// <summary>Feature rules on PostgreSQL (migration 0385), on the transaction of the platform unit of work in progress.</summary>
internal sealed class PostgresRegrasDeFuncionalidade : IRegrasDeFuncionalidade
{
    public async Task<IReadOnlyList<RegraDeFuncionalidade>> ListarAsync(CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        var linhas = await context.Database.SqlQuery<RegraRow>($"""
            SELECT funcionalidade AS "Funcionalidade", organizacao_id AS "OrganizacaoId", unidade_id AS "UnidadeId", ligada AS "Ligada", motivo AS "Motivo", administrador_id AS "AdministradorId", alterada_em AS "AlteradaEm",
                   plano_id AS "PlanoId"
              FROM plataforma_funcionalidades
            """).ToListAsync(cancellationToken);
        return [.. linhas.Select(l => new RegraDeFuncionalidade(l.Funcionalidade, l.OrganizacaoId, l.UnidadeId, l.Ligada, l.Motivo, l.AdministradorId, l.AlteradaEm, l.PlanoId))];
    }

    public async Task TravarAsync(CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        await context.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended('plataforma:funcionalidades', 0))", cancellationToken);
    }

    public async Task GravarAsync(RegraDeFuncionalidade regra, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(regra);
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO plataforma_funcionalidades (id, funcionalidade, organizacao_id, unidade_id, plano_id, ligada, motivo, administrador_id, alterada_em)
            VALUES ({EntityId.New().Value}, {regra.Funcionalidade}, {regra.OrganizacaoId}, {regra.UnidadeId}, {regra.PlanoId}, {regra.Ligada}, {regra.Motivo}, {regra.AdministradorId}, {regra.AlteradaEm})
            ON CONFLICT (funcionalidade, COALESCE(organizacao_id, '00000000-0000-0000-0000-000000000000'::uuid), COALESCE(unidade_id, '00000000-0000-0000-0000-000000000000'::uuid),
                         COALESCE(plano_id, '00000000-0000-0000-0000-000000000000'::uuid))
            DO UPDATE SET ligada = EXCLUDED.ligada, motivo = EXCLUDED.motivo, administrador_id = EXCLUDED.administrador_id, alterada_em = EXCLUDED.alterada_em
            """,
            cancellationToken);
    }

    public async Task RemoverAsync(string funcionalidade, Guid? organizacaoId, Guid? unidadeId, Guid? planoId, CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        await context.Database.ExecuteSqlAsync(
            $"DELETE FROM plataforma_funcionalidades WHERE funcionalidade = {funcionalidade} AND organizacao_id IS NOT DISTINCT FROM {organizacaoId} AND unidade_id IS NOT DISTINCT FROM {unidadeId} AND plano_id IS NOT DISTINCT FROM {planoId}",
            cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, string>> NomesDosAutoresAsync(CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        var linhas = await context.Database.SqlQuery<AutorRow>($"SELECT id AS \"Id\", nome AS \"Nome\" FROM plataforma_administradores").ToListAsync(cancellationToken);
        return linhas.ToDictionary(l => l.Id, l => l.Nome);
    }
}

/// <summary>
/// The port the app reads (<see cref="IFuncionalidades"/>), on the PLATFORM credential: the application credential has no privilege on the rule table. A host with no platform credential configured
/// keeps every area on (the same "original behavior" as the console's services); production always has it.
/// </summary>
internal sealed class FuncionalidadesParaOApp(PlatformDatabase platform, FuncionalidadesDaPlataforma funcionalidades) : IFuncionalidades
{
    public Task<IReadOnlySet<string>> LigadasAsync(Guid organizacaoId, Guid? unidadeId, CancellationToken cancellationToken = default) =>
        platform.Configured
            ? funcionalidades.LigadasAsync(organizacaoId, unidadeId, cancellationToken)
            : Task.FromResult<IReadOnlySet<string>>(CatalogoDeFuncionalidades.Todas.Select(f => f.Chave).ToHashSet(StringComparer.Ordinal));
}
