using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Plataforma.Application;
using Microsoft.EntityFrameworkCore;

namespace Flow4Tech.Plataforma.Infrastructure;

internal sealed class ComunicadoRow
{
    public Guid Id { get; set; }

    public string Titulo { get; set; } = "";

    public string Corpo { get; set; } = "";

    public string Tipo { get; set; } = "";

    public bool ParaTodas { get; set; }

    public DateTimeOffset PublicadoEm { get; set; }

    public DateTimeOffset ExpiraEm { get; set; }

    public Guid AdministradorId { get; set; }

    public string AdministradorNome { get; set; } = "";
}

internal sealed class AlvoRow
{
    public Guid ComunicadoId { get; set; }

    public Guid OrganizacaoId { get; set; }
}

internal sealed class LidoRow
{
    public Guid ComunicadoId { get; set; }
}

/// <summary>Announcements on the platform tables (migration 0385), inside the platform unit of work. Insert-only: the platform role cannot change a published announcement.</summary>
internal sealed class PostgresComunicados : IComunicados
{
    public async Task InserirAsync(ComunicadoPublicado comunicado, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(comunicado);
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO plataforma_comunicados (id, titulo, corpo, tipo, para_todas, publicado_em, expira_em, administrador_id)
            VALUES ({comunicado.Id}, {comunicado.Titulo}, {comunicado.Corpo}, {comunicado.Tipo}, {comunicado.ParaTodas}, {comunicado.PublicadoEm}, {comunicado.ExpiraEm}, {comunicado.AdministradorId})
            """,
            cancellationToken);
        foreach (var alvo in comunicado.Alvos)
        {
            await context.Database.ExecuteSqlAsync($"INSERT INTO plataforma_comunicado_alvos (comunicado_id, organizacao_id) VALUES ({comunicado.Id}, {alvo})", cancellationToken);
        }
    }

    public async Task<IReadOnlyList<ComunicadoPublicado>> ListarAsync(CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        var linhas = await Consulta(context).ToListAsync(cancellationToken);
        var alvos = await context.Database.SqlQuery<AlvoRow>($"SELECT comunicado_id AS \"ComunicadoId\", organizacao_id AS \"OrganizacaoId\" FROM plataforma_comunicado_alvos").ToListAsync(cancellationToken);
        return [.. linhas.Select(l => Mapear(l, alvos))];
    }

    public async Task<IReadOnlyList<ComunicadoPublicado>> VigentesParaAsync(Guid organizacaoId, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        var linhas = await context.Database.SqlQuery<ComunicadoRow>($"""
            SELECT c.id AS "Id", c.titulo AS "Titulo", c.corpo AS "Corpo", c.tipo AS "Tipo", c.para_todas AS "ParaTodas", c.publicado_em AS "PublicadoEm", c.expira_em AS "ExpiraEm", c.administrador_id AS "AdministradorId", a.nome AS "AdministradorNome"
              FROM plataforma_comunicados c JOIN plataforma_administradores a ON a.id = c.administrador_id
             WHERE c.publicado_em <= {agora} AND c.expira_em > {agora}
               AND (c.para_todas OR EXISTS (SELECT 1 FROM plataforma_comunicado_alvos t WHERE t.comunicado_id = c.id AND t.organizacao_id = {organizacaoId}))
            """).ToListAsync(cancellationToken);
        return [.. linhas.Select(l => Mapear(l, []))];
    }

    private static IQueryable<ComunicadoRow> Consulta(PlataformaDbContext context) =>
        context.Database.SqlQuery<ComunicadoRow>($"""
            SELECT c.id AS "Id", c.titulo AS "Titulo", c.corpo AS "Corpo", c.tipo AS "Tipo", c.para_todas AS "ParaTodas", c.publicado_em AS "PublicadoEm", c.expira_em AS "ExpiraEm", c.administrador_id AS "AdministradorId", a.nome AS "AdministradorNome"
              FROM plataforma_comunicados c JOIN plataforma_administradores a ON a.id = c.administrador_id
            """);

    private static ComunicadoPublicado Mapear(ComunicadoRow l, List<AlvoRow> alvos) =>
        new(l.Id, l.Titulo, l.Corpo, l.Tipo, l.ParaTodas, l.PublicadoEm, l.ExpiraEm, l.AdministradorId, l.AdministradorNome, [.. alvos.Where(a => a.ComunicadoId == l.Id).Select(a => a.OrganizacaoId)]);
}

/// <summary>The read receipts of every target organization, through the platform credential and the SECURITY DEFINER function of migration 0385.</summary>
internal sealed class LeiturasDosComunicados(CrossTenantDatabase database) : ILeiturasDosComunicados
{
    public async Task<IReadOnlyList<LeituraDeComunicado>> DoComunicadoAsync(Guid comunicadoId, IReadOnlyCollection<Guid> organizacoes, CancellationToken cancellationToken) =>
        [.. (await database.LeiturasDoComunicadoAsync(comunicadoId, organizacoes, cancellationToken)).Select(l => new LeituraDeComunicado(l.OrganizacaoId, l.UsuarioId, l.Nome, l.LidoEm))];
}

/// <summary>The organization's own read receipts (table <c>comunicados_lidos</c>, RLS), inside a tenant unit of work of the request.</summary>
internal sealed class RecibosDeLeitura : IRecibosDeLeitura
{
    public async Task<IReadOnlySet<Guid>> LidosPorAsync(Guid organizacaoId, Guid usuarioId, CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDoTenantDbContext(TenantUnitOfWork.Require(organizacaoId));
        var linhas = await context.Database.SqlQuery<LidoRow>($"SELECT comunicado_id AS \"ComunicadoId\" FROM comunicados_lidos WHERE usuario_id = {usuarioId}").ToListAsync(cancellationToken);
        return linhas.Select(l => l.ComunicadoId).ToHashSet();
    }

    public async Task<bool> RegistrarAsync(Guid organizacaoId, Guid usuarioId, Guid comunicadoId, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDoTenantDbContext(TenantUnitOfWork.Require(organizacaoId));
        var n = await context.Database.ExecuteSqlAsync(
            $"INSERT INTO comunicados_lidos (organizacao_id, usuario_id, comunicado_id, lido_em) VALUES ({organizacaoId}, {usuarioId}, {comunicadoId}, {agora}) ON CONFLICT DO NOTHING",
            cancellationToken);
        return n == 1;
    }
}

/// <summary>
/// The announcements the app reads (<see cref="Flow4Tech.Kernel.Plataforma.IComunicadosDoApp"/>), on the PLATFORM credential. A host with no platform credential configured shows none and marks none
/// (the same "original behavior" as <see cref="FuncionalidadesParaOApp"/>); production always has it.
/// </summary>
internal sealed class ComunicadosParaOApp(PlatformDatabase platform, ComunicadosDaPlataforma comunicados) : Flow4Tech.Kernel.Plataforma.IComunicadosDoApp
{
    public Task<IReadOnlyList<Flow4Tech.Kernel.Plataforma.ComunicadoDoApp>> PendentesAsync(Flow4Tech.Kernel.IRequestContext request, CancellationToken cancellationToken = default) =>
        platform.Configured ? comunicados.PendentesAsync(request, cancellationToken) : Task.FromResult<IReadOnlyList<Flow4Tech.Kernel.Plataforma.ComunicadoDoApp>>([]);

    public Task<bool> MarcarLidoAsync(Flow4Tech.Kernel.IRequestContext request, Guid comunicadoId, CancellationToken cancellationToken = default) =>
        platform.Configured ? comunicados.MarcarLidoAsync(request, comunicadoId, cancellationToken) : Task.FromResult(false);
}
