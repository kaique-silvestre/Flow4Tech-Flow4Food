using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Notificacoes.Application;
using Flow4Tech.Notificacoes.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Notificacoes.Infrastructure;

internal sealed class NotificacoesDbContext(TenantTransaction transaction) : TenantDbContext(transaction);

internal sealed class LinhaDeAviso
{
    public Guid Id { get; set; }

    public Guid UsuarioId { get; set; }

    public Guid? UnidadeId { get; set; }

    public string Tipo { get; set; } = "";

    public string Area { get; set; } = "";

    public string Gravidade { get; set; } = "";

    public string Natureza { get; set; } = "";

    public string Chave { get; set; } = "";

    public string Titulo { get; set; } = "";

    public string Texto { get; set; } = "";

    public string? Link { get; set; }

    public DateTimeOffset CriadoEm { get; set; }

    public DateTimeOffset? LidaEm { get; set; }

    public DateTimeOffset? ResolvidaEm { get; set; }

    public DateOnly? Data { get; set; }
}

internal sealed class LinhaDeContadores
{
    public int Acoes { get; set; }

    public int Avisos { get; set; }
}

internal sealed class LinhaDeAjuste
{
    public Guid PerfilId { get; set; }

    public bool Recebe { get; set; }
}

/// <summary>The notices and the recipient adjustments (tables of migration 0430). Joins the caller's unit of work; RLS filters by organization, the code never does.</summary>
public sealed class PostgresAvisoStore : IAvisoStore
{
    public async Task<bool> InserirAsync(Guid organizationId, Aviso aviso, bool podeRepetir, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(aviso);
        await using var context = Contexto(organizationId);
        return await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO avisos (id, organizacao_id, usuario_id, unidade_id, tipo, area, gravidade, natureza, chave, titulo, texto, link, criado_em, data_marcador)
            VALUES ({aviso.Id}, {organizationId}, {aviso.UsuarioId}, {aviso.UnidadeId}, {aviso.Tipo}, {aviso.Area}, {aviso.Gravidade}, {aviso.Natureza}, {aviso.Chave}, {aviso.Titulo}, {aviso.Texto}, {aviso.Link}, {aviso.CriadoEm}, {aviso.Data})
            ON CONFLICT (organizacao_id, usuario_id, chave) DO UPDATE
              SET gravidade = EXCLUDED.gravidade, natureza = EXCLUDED.natureza, titulo = EXCLUDED.titulo, texto = EXCLUDED.texto, link = EXCLUDED.link, criado_em = EXCLUDED.criado_em, lida_em = NULL, resolvida_em = NULL
              WHERE {podeRepetir} AND avisos.resolvida_em IS NOT NULL
            """,
            cancellationToken) > 0;
    }

    public async Task<int> EncerrarAsync(Guid organizationId, string chave, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        return await context.Database.ExecuteSqlAsync($"UPDATE avisos SET resolvida_em = {now} WHERE chave = {chave} AND resolvida_em IS NULL", cancellationToken);
    }

    public async Task<int> AtualizarTextoAsync(Guid organizationId, string chave, string texto, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        return await context.Database.ExecuteSqlAsync($"UPDATE avisos SET texto = {texto} WHERE chave = {chave} AND resolvida_em IS NULL AND texto <> {texto}", cancellationToken);
    }

    public async Task<int> ResolverAsync(Guid organizationId, string fato, string? manterTipo, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        var prefixo = fato + "|";
        var mantida = manterTipo is null ? null : prefixo + manterTipo;
        return await context.Database.ExecuteSqlAsync(
            $"UPDATE avisos SET resolvida_em = {now} WHERE natureza = 'acao' AND resolvida_em IS NULL AND starts_with(chave, {prefixo}) AND ({mantida}::text IS NULL OR chave <> {mantida})",
            cancellationToken);
    }

    public async Task<int> ResolverAusentesAsync(Guid organizationId, Guid unidadeId, string tipo, IReadOnlyCollection<string> chavesDePe, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        var chaves = chavesDePe.ToArray();
        return await context.Database.ExecuteSqlAsync(
            $"UPDATE avisos SET resolvida_em = {now} WHERE natureza = 'acao' AND resolvida_em IS NULL AND tipo = {tipo} AND unidade_id = {unidadeId} AND chave <> ALL({chaves})",
            cancellationToken);
    }

    public async Task<IReadOnlyList<Aviso>> ListarAsync(Guid organizationId, Guid usuarioId, string? natureza, int limite, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        var linhas = await context.Database.SqlQuery<LinhaDeAviso>(
            $"""
            SELECT id AS "Id", usuario_id AS "UsuarioId", unidade_id AS "UnidadeId", tipo AS "Tipo", area AS "Area", gravidade AS "Gravidade", natureza AS "Natureza", chave AS "Chave",
                   titulo AS "Titulo", texto AS "Texto", link AS "Link", criado_em AS "CriadoEm", lida_em AS "LidaEm", resolvida_em AS "ResolvidaEm", data_marcador AS "Data"
              FROM avisos
             WHERE usuario_id = {usuarioId} AND ({natureza}::text IS NULL OR natureza = {natureza}) AND (natureza = 'acao' OR resolvida_em IS NULL)
             ORDER BY (resolvida_em IS NOT NULL), criado_em DESC, id DESC
             LIMIT {limite}
            """).ToListAsync(cancellationToken);
        return [.. linhas.Select(l => new Aviso(l.Id, l.UsuarioId, l.UnidadeId, l.Tipo, l.Area, l.Gravidade, l.Natureza, l.Chave, l.Titulo, l.Texto, l.Link, l.CriadoEm, l.LidaEm, l.ResolvidaEm, l.Data))];
    }

    public async Task<IReadOnlyList<Aviso>> MarcadoresAsync(Guid organizationId, Guid usuarioId, DateOnly de, DateOnly ate, IReadOnlyCollection<string> tipos, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(tipos);
        var lista = tipos.ToArray();
        await using var context = Contexto(organizationId);
        var linhas = await context.Database.SqlQuery<LinhaDeAviso>(
            $"""
            SELECT id AS "Id", usuario_id AS "UsuarioId", unidade_id AS "UnidadeId", tipo AS "Tipo", area AS "Area", gravidade AS "Gravidade", natureza AS "Natureza", chave AS "Chave",
                   titulo AS "Titulo", texto AS "Texto", link AS "Link", criado_em AS "CriadoEm", lida_em AS "LidaEm", resolvida_em AS "ResolvidaEm", data_marcador AS "Data"
              FROM avisos
             WHERE usuario_id = {usuarioId} AND data_marcador BETWEEN {de} AND {ate} AND tipo = ANY({lista}) AND resolvida_em IS NULL
             ORDER BY data_marcador, criado_em, id
            """).ToListAsync(cancellationToken);
        return [.. linhas.Select(l => new Aviso(l.Id, l.UsuarioId, l.UnidadeId, l.Tipo, l.Area, l.Gravidade, l.Natureza, l.Chave, l.Titulo, l.Texto, l.Link, l.CriadoEm, l.LidaEm, l.ResolvidaEm, l.Data))];
    }

    public async Task<ContadoresDeAvisos> ContarAsync(Guid organizationId, Guid usuarioId, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        var linha = (await context.Database.SqlQuery<LinhaDeContadores>(
            $"""
            SELECT count(*) FILTER (WHERE natureza = 'acao' AND resolvida_em IS NULL)::int AS "Acoes",
                   count(*) FILTER (WHERE natureza = 'aviso' AND lida_em IS NULL AND resolvida_em IS NULL)::int AS "Avisos"
              FROM avisos WHERE usuario_id = {usuarioId}
            """).ToListAsync(cancellationToken)).Single();
        return new ContadoresDeAvisos(linha.Acoes, linha.Avisos);
    }

    public async Task<int> MarcarLidosAsync(Guid organizationId, Guid usuarioId, IReadOnlyCollection<Guid>? ids, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        if (ids is null)
        {
            return await context.Database.ExecuteSqlAsync($"UPDATE avisos SET lida_em = {now} WHERE usuario_id = {usuarioId} AND lida_em IS NULL", cancellationToken);
        }

        var lista = ids.ToArray();
        return await context.Database.ExecuteSqlAsync($"UPDATE avisos SET lida_em = {now} WHERE usuario_id = {usuarioId} AND lida_em IS NULL AND id = ANY({lista})", cancellationToken);
    }

    public async Task<IReadOnlyList<AjusteDeDestinatario>> AjustesAsync(Guid organizationId, string tipo, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        var linhas = await context.Database.SqlQuery<LinhaDeAjuste>($"""SELECT perfil_id AS "PerfilId", recebe AS "Recebe" FROM aviso_destinatarios WHERE tipo = {tipo} ORDER BY perfil_id""").ToListAsync(cancellationToken);
        return [.. linhas.Select(l => new AjusteDeDestinatario(l.PerfilId, l.Recebe))];
    }

    public async Task<bool> PerfisExistemAsync(Guid organizationId, IReadOnlyCollection<Guid> perfis, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(perfis);
        var ids = perfis.ToArray();
        await using var context = Contexto(organizationId);
        var n = (await context.Database.SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM perfis WHERE id = ANY({ids})").ToListAsync(cancellationToken)).Single();
        return n == ids.Length;
    }

    public async Task SubstituirAjustesAsync(Guid organizationId, string tipo, IReadOnlyList<AjusteDeDestinatario> ajustes, Guid por, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ajustes);
        await using var context = Contexto(organizationId);
        _ = await context.Database.ExecuteSqlAsync($"DELETE FROM aviso_destinatarios WHERE tipo = {tipo}", cancellationToken);
        foreach (var a in ajustes)
        {
            _ = await context.Database.ExecuteSqlAsync(
                $"INSERT INTO aviso_destinatarios (organizacao_id, tipo, perfil_id, recebe, atualizado_por, atualizado_em) VALUES ({organizationId}, {tipo}, {a.PerfilId}, {a.Recebe}, {por}, {now})",
                cancellationToken);
        }
    }

    private static NotificacoesDbContext Contexto(Guid organizationId) => new(TenantUnitOfWork.Require(organizationId));
}

public static class NotificacoesServiceCollectionExtensions
{
    public static IServiceCollection AddNotificacoes(this IServiceCollection services)
    {
        services.AddSingleton<IAvisoStore, PostgresAvisoStore>();
        services.AddSingleton<CentralDeAvisos>();
        services.AddSingleton<IAvisos>(provider => provider.GetRequiredService<CentralDeAvisos>());
        return services;
    }
}
