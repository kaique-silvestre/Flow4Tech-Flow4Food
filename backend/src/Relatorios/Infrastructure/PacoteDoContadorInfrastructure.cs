using System.Text.Json;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Relatorios.Application;
using Microsoft.EntityFrameworkCore;

namespace Flow4Tech.Relatorios.Infrastructure;

internal sealed class LinhaDePacote
{
    public Guid Id { get; set; }

    public Guid UnidadeId { get; set; }

    public Guid UsuarioId { get; set; }

    public Guid SessaoId { get; set; }

    public DateOnly Mes { get; set; }

    public string Unidades { get; set; } = "[]";

    public string Estado { get; set; } = "";

    public DateTimeOffset CriadoEm { get; set; }

    public DateTimeOffset? ProntoEm { get; set; }

    public DateTimeOffset? ExpiraEm { get; set; }

    public string? ChaveFria { get; set; }

    public long? TamanhoBytes { get; set; }

    public string? Sha256 { get; set; }

    public int? Arquivos { get; set; }
}

/// <summary>The requests of the accountant package on PostgreSQL (migration 0650). Joins the caller's unit of work; RLS filters by organization, nothing here names it.</summary>
public sealed class PostgresPacotesStore : IPacotesStore
{
    public async Task InserirAsync(Guid organizationId, PacoteDoContador pacote, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pacote);
        await using var context = Contexto(organizationId);
        var unidades = JsonSerializer.Serialize(pacote.Unidades);
        _ = await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO pacotes_contador (organizacao_id, id, unidade_id, usuario_id, sessao_id, mes, unidades, estado, criado_em)
            VALUES ({organizationId}, {pacote.Id}, {pacote.UnidadeId}, {pacote.UsuarioId}, {pacote.SessaoId}, {pacote.Mes}, {unidades}::jsonb, {EstadosDoPacote.Pendente}, {pacote.CriadoEm})
            """,
            cancellationToken);
    }

    public async Task<PacoteDoContador?> ObterAsync(Guid organizationId, Guid id, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        var linhas = await context.Database.SqlQuery<LinhaDePacote>($"SELECT id AS \"Id\", unidade_id AS \"UnidadeId\", usuario_id AS \"UsuarioId\", sessao_id AS \"SessaoId\", mes AS \"Mes\", unidades::text AS \"Unidades\", estado AS \"Estado\", criado_em AS \"CriadoEm\", pronto_em AS \"ProntoEm\", expira_em AS \"ExpiraEm\", chave_fria AS \"ChaveFria\", tamanho_bytes AS \"TamanhoBytes\", sha256 AS \"Sha256\", arquivos AS \"Arquivos\" FROM pacotes_contador WHERE id = {id}").ToListAsync(cancellationToken);
        return linhas.Select(Mapa).SingleOrDefault();
    }

    public async Task<PacoteDoContador?> AcharIgualAsync(Guid organizationId, Guid usuarioId, DateOnly mes, IReadOnlyList<Guid> unidades, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(unidades);
        await using var context = Contexto(organizationId);
        var json = JsonSerializer.Serialize(unidades);
        var linhas = await context.Database.SqlQuery<LinhaDePacote>($"SELECT id AS \"Id\", unidade_id AS \"UnidadeId\", usuario_id AS \"UsuarioId\", sessao_id AS \"SessaoId\", mes AS \"Mes\", unidades::text AS \"Unidades\", estado AS \"Estado\", criado_em AS \"CriadoEm\", pronto_em AS \"ProntoEm\", expira_em AS \"ExpiraEm\", chave_fria AS \"ChaveFria\", tamanho_bytes AS \"TamanhoBytes\", sha256 AS \"Sha256\", arquivos AS \"Arquivos\" FROM pacotes_contador WHERE usuario_id = {usuarioId} AND mes = {mes} AND unidades = {json}::jsonb AND estado IN ('pendente', 'pronto') AND (expira_em IS NULL OR expira_em > {agora}) ORDER BY criado_em DESC LIMIT 1").ToListAsync(cancellationToken);
        return linhas.Select(Mapa).SingleOrDefault();
    }

    public async Task<IReadOnlyList<PacoteDoContador>> ListarDoUsuarioAsync(Guid organizationId, Guid usuarioId, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        return [.. (await context.Database.SqlQuery<LinhaDePacote>($"SELECT id AS \"Id\", unidade_id AS \"UnidadeId\", usuario_id AS \"UsuarioId\", sessao_id AS \"SessaoId\", mes AS \"Mes\", unidades::text AS \"Unidades\", estado AS \"Estado\", criado_em AS \"CriadoEm\", pronto_em AS \"ProntoEm\", expira_em AS \"ExpiraEm\", chave_fria AS \"ChaveFria\", tamanho_bytes AS \"TamanhoBytes\", sha256 AS \"Sha256\", arquivos AS \"Arquivos\" FROM pacotes_contador WHERE usuario_id = {usuarioId} ORDER BY criado_em DESC, id DESC LIMIT 50").ToListAsync(cancellationToken)).Select(Mapa)];
    }

    public async Task<IReadOnlyList<PacoteDoContador>> PendentesAsync(Guid organizationId, Guid unitId, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        return [.. (await context.Database.SqlQuery<LinhaDePacote>($"SELECT id AS \"Id\", unidade_id AS \"UnidadeId\", usuario_id AS \"UsuarioId\", sessao_id AS \"SessaoId\", mes AS \"Mes\", unidades::text AS \"Unidades\", estado AS \"Estado\", criado_em AS \"CriadoEm\", pronto_em AS \"ProntoEm\", expira_em AS \"ExpiraEm\", chave_fria AS \"ChaveFria\", tamanho_bytes AS \"TamanhoBytes\", sha256 AS \"Sha256\", arquivos AS \"Arquivos\" FROM pacotes_contador WHERE unidade_id = {unitId} AND estado = 'pendente' ORDER BY criado_em, id").ToListAsync(cancellationToken)).Select(Mapa)];
    }

    public async Task<IReadOnlyList<PacoteDoContador>> VencidosAsync(Guid organizationId, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        return [.. (await context.Database.SqlQuery<LinhaDePacote>($"SELECT id AS \"Id\", unidade_id AS \"UnidadeId\", usuario_id AS \"UsuarioId\", sessao_id AS \"SessaoId\", mes AS \"Mes\", unidades::text AS \"Unidades\", estado AS \"Estado\", criado_em AS \"CriadoEm\", pronto_em AS \"ProntoEm\", expira_em AS \"ExpiraEm\", chave_fria AS \"ChaveFria\", tamanho_bytes AS \"TamanhoBytes\", sha256 AS \"Sha256\", arquivos AS \"Arquivos\" FROM pacotes_contador WHERE estado = 'pronto' AND expira_em <= {agora} ORDER BY expira_em, id").ToListAsync(cancellationToken)).Select(Mapa)];
    }

    public async Task ConcluirAsync(Guid organizationId, Guid id, string chaveFria, long tamanhoBytes, string sha256, int arquivos, DateTimeOffset prontoEm, DateTimeOffset expiraEm, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        _ = await context.Database.ExecuteSqlAsync(
            $"UPDATE pacotes_contador SET estado = 'pronto', chave_fria = {chaveFria}, tamanho_bytes = {tamanhoBytes}, sha256 = {sha256}, arquivos = {arquivos}, pronto_em = {prontoEm}, expira_em = {expiraEm} WHERE id = {id} AND estado = 'pendente'",
            cancellationToken);
    }

    public async Task FalharAsync(Guid organizationId, Guid id, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        _ = await context.Database.ExecuteSqlAsync($"UPDATE pacotes_contador SET estado = 'falhou' WHERE id = {id} AND estado = 'pendente'", cancellationToken);
    }

    public async Task ExpirarAsync(Guid organizationId, Guid id, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        _ = await context.Database.ExecuteSqlAsync($"UPDATE pacotes_contador SET estado = 'expirado' WHERE id = {id} AND estado = 'pronto'", cancellationToken);
    }

    private static PacoteDoContador Mapa(LinhaDePacote l) =>
        new(l.Id, l.UnidadeId, l.UsuarioId, l.SessaoId, l.Mes, JsonSerializer.Deserialize<List<Guid>>(l.Unidades) ?? [], l.Estado, l.CriadoEm, l.ProntoEm, l.ExpiraEm, l.ChaveFria, l.TamanhoBytes, l.Sha256, l.Arquivos);

    private static RelatoriosDbContext Contexto(Guid organizationId) => new(TenantUnitOfWork.Require(organizationId));
}
