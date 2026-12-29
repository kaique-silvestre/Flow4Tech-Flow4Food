using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Relatorios.Application;
using Flow4Tech.Relatorios.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;

namespace Flow4Tech.Relatorios.Infrastructure;

internal sealed class LinhaDeResumo
{
    public string Conteudo { get; set; } = "";
}

internal sealed class LinhaDeDiaDoResumo
{
    public DateOnly Dia { get; set; }
}

internal sealed class LinhaDeDestinatario
{
    public Guid ContaId { get; set; }

    public string Secoes { get; set; } = "";

    public bool PorEmail { get; set; }

    public DateTimeOffset AtualizadoEm { get; set; }
}

internal sealed class LinhaDeEnvio
{
    public Guid UnidadeId { get; set; }

    public DateOnly Dia { get; set; }

    public Guid ContaId { get; set; }
}

/// <summary>
/// The daily summaries, their recipients and the e-mails still to send (tables of migration 0260). Joins the caller's unit of work; RLS filters by organization. The summary is stored whole as JSON
/// (the cost included): what a reader gets is cut by the permission of the reader in Application, never here.
/// </summary>
public sealed class PostgresResumoDoDiaStore : IResumoDoDiaStore
{
    public async Task<bool> ExisteAsync(Guid organizationId, Guid unitId, DateOnly dia, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        return (await context.Database.SqlQuery<LinhaDeDiaDoResumo>($"""SELECT dia AS "Dia" FROM resumos_do_dia WHERE unidade_id = {unitId} AND dia = {dia}""").ToListAsync(cancellationToken)).Count > 0;
    }

    public async Task<bool> InserirAsync(Guid organizationId, ResumoDoDia resumo, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(resumo);
        await using var context = Contexto(organizationId);
        var json = JsonSerializer.Serialize(resumo, JsonSerializerOptions.Web);
        return await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO resumos_do_dia (organizacao_id, unidade_id, dia, gerado_em, conteudo)
            VALUES ({organizationId}, {resumo.UnidadeId}, {resumo.Dia}, {resumo.GeradoEm}, {json}::jsonb)
            ON CONFLICT (organizacao_id, unidade_id, dia) DO NOTHING
            """,
            cancellationToken) > 0;
    }

    public async Task<ResumoDoDia?> ObterAsync(Guid organizationId, Guid unitId, DateOnly dia, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        var linha = (await context.Database.SqlQuery<LinhaDeResumo>($"""SELECT conteudo::text AS "Conteudo" FROM resumos_do_dia WHERE unidade_id = {unitId} AND dia = {dia}""").ToListAsync(cancellationToken)).SingleOrDefault();
        return linha is null ? null : JsonSerializer.Deserialize<ResumoDoDia>(linha.Conteudo, JsonSerializerOptions.Web);
    }

    public async Task<IReadOnlyList<DateOnly>> DiasAsync(Guid organizationId, Guid unitId, int limite, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        return [.. (await context.Database.SqlQuery<LinhaDeDiaDoResumo>($"""SELECT dia AS "Dia" FROM resumos_do_dia WHERE unidade_id = {unitId} ORDER BY dia DESC LIMIT {limite}""").ToListAsync(cancellationToken)).Select(l => l.Dia)];
    }

    public async Task<IReadOnlyList<DestinatarioDoResumo>> DestinatariosAsync(Guid organizationId, Guid unitId, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        var linhas = await context.Database.SqlQuery<LinhaDeDestinatario>(
            $"""SELECT conta_id AS "ContaId", secoes AS "Secoes", por_email AS "PorEmail", atualizado_em AS "AtualizadoEm" FROM resumo_do_dia_destinatarios WHERE unidade_id = {unitId} ORDER BY atualizado_em, conta_id""").ToListAsync(cancellationToken);
        return [.. linhas.Select(Mapa)];
    }

    public async Task<DestinatarioDoResumo?> DestinatarioAsync(Guid organizationId, Guid unitId, Guid contaId, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        var linhas = await context.Database.SqlQuery<LinhaDeDestinatario>(
            $"""SELECT conta_id AS "ContaId", secoes AS "Secoes", por_email AS "PorEmail", atualizado_em AS "AtualizadoEm" FROM resumo_do_dia_destinatarios WHERE unidade_id = {unitId} AND conta_id = {contaId}""").ToListAsync(cancellationToken);
        return linhas.Select(Mapa).SingleOrDefault();
    }

    public async Task DefinirDestinatarioAsync(Guid organizationId, Guid unitId, DestinatarioDoResumo destinatario, Guid porUsuario, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destinatario);
        await using var context = Contexto(organizationId);
        var secoes = string.Join(',', destinatario.Secoes);
        _ = await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO resumo_do_dia_destinatarios (organizacao_id, unidade_id, conta_id, secoes, por_email, atualizado_por, atualizado_em)
            VALUES ({organizationId}, {unitId}, {destinatario.ContaId}, {secoes}, {destinatario.PorEmail}, {porUsuario}, {destinatario.AtualizadoEm})
            ON CONFLICT (organizacao_id, unidade_id, conta_id) DO UPDATE SET secoes = EXCLUDED.secoes, por_email = EXCLUDED.por_email, atualizado_por = EXCLUDED.atualizado_por, atualizado_em = EXCLUDED.atualizado_em
            """,
            cancellationToken);
    }

    public async Task<bool> RemoverDestinatarioAsync(Guid organizationId, Guid unitId, Guid contaId, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        return await context.Database.ExecuteSqlAsync($"DELETE FROM resumo_do_dia_destinatarios WHERE unidade_id = {unitId} AND conta_id = {contaId}", cancellationToken) > 0;
    }

    public async Task AgendarEnviosAsync(Guid organizationId, Guid unitId, DateOnly dia, IReadOnlyCollection<Guid> contas, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(contas);
        if (contas.Count == 0)
        {
            return;
        }

        var ids = contas.ToArray();
        await using var context = Contexto(organizationId);
        _ = await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO resumo_do_dia_envios (organizacao_id, unidade_id, dia, conta_id)
            SELECT {organizationId}, {unitId}, {dia}, c FROM unnest({ids}) AS c
            ON CONFLICT DO NOTHING
            """,
            cancellationToken);
    }

    public async Task<IReadOnlyList<EnvioDoResumo>> EnviosPendentesAsync(Guid organizationId, Guid unitId, int limite, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        var linhas = await context.Database.SqlQuery<LinhaDeEnvio>(
            $"""SELECT unidade_id AS "UnidadeId", dia AS "Dia", conta_id AS "ContaId" FROM resumo_do_dia_envios WHERE unidade_id = {unitId} AND enviado_em IS NULL ORDER BY dia, conta_id LIMIT {limite}""").ToListAsync(cancellationToken);
        return [.. linhas.Select(l => new EnvioDoResumo(l.UnidadeId, l.Dia, l.ContaId))];
    }

    public async Task<bool> ReivindicarEnvioAsync(Guid organizationId, EnvioDoResumo envio, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(envio);
        await using var context = Contexto(organizationId);
        return (await context.Database.SqlQuery<LinhaDeEnvio>(
            $"SELECT unidade_id AS \"UnidadeId\", dia AS \"Dia\", conta_id AS \"ContaId\" FROM resumo_do_dia_envios WHERE unidade_id = {envio.UnidadeId} AND dia = {envio.Dia} AND conta_id = {envio.ContaId} AND enviado_em IS NULL FOR UPDATE SKIP LOCKED").ToListAsync(cancellationToken)).Count > 0;
    }

    public async Task MarcarEnviadoAsync(Guid organizationId, EnvioDoResumo envio, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(envio);
        await using var context = Contexto(organizationId);
        _ = await context.Database.ExecuteSqlAsync(
            $"UPDATE resumo_do_dia_envios SET enviado_em = {agora} WHERE unidade_id = {envio.UnidadeId} AND dia = {envio.Dia} AND conta_id = {envio.ContaId} AND enviado_em IS NULL",
            cancellationToken);
    }

    private static RelatoriosDbContext Contexto(Guid organizationId) => new(TenantUnitOfWork.Require(organizationId));

    private static DestinatarioDoResumo Mapa(LinhaDeDestinatario l) => new(l.ContaId, l.Secoes.Length == 0 ? [] : l.Secoes.Split(','), l.PorEmail, l.AtualizadoEm);
}

/// <summary>The units the job visits: the ones that ever sold (registry of migration 0260), found without an organization context by <see cref="SalesUnitsDatabase"/>.</summary>
public sealed class UnidadesDoResumoDoDia(SalesUnitsDatabase unidades) : IUnidadesDoResumo
{
    public Task<IReadOnlyList<OrganizationContext>> ListarAsync(CancellationToken cancellationToken) => unidades.ListAsync(cancellationToken);
}

/// <summary>Runs a round (the daily summary, the monthly aggregates) inside the host every <c>intervalo</c>; null leaves it off. A round never overlaps the previous one, and stopping with no round running completes at once.</summary>
internal sealed class RodadaEmSegundoPlano(Func<Func<CancellationToken, Task>> rodada, string nome, ITechnicalLog log, Func<TimeSpan?> intervalo, Func<bool> emRepouso) : IHostedService, IDisposable
{
    private readonly CancellationTokenSource _parando = new();
    private Timer? _relogio;
    private Task _rodada = Task.CompletedTask;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (intervalo() is { } cada)
        {
            _relogio = new Timer(_ => Rodar(), null, cada, cada);
        }

        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_relogio is not null)
        {
            await _relogio.DisposeAsync();
        }

        if (!_rodada.IsCompleted)
        {
            await _parando.CancelAsync();
            await _rodada;
        }
    }

    public void Dispose()
    {
        _relogio?.Dispose();
        _parando.Dispose();
    }

    private void Rodar()
    {
        if (_rodada.IsCompleted && !_parando.IsCancellationRequested && !emRepouso())
        {
            _rodada = RodarAsync(_parando.Token);
        }
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A failed round (database away) is logged and the next one tries again.")]
    private async Task RodarAsync(CancellationToken cancellationToken)
    {
        try
        {
            await rodada()(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The host is stopping: the round in flight rolled back.
        }
        catch (Exception ex)
        {
            log.Write(LogSeverity.Error, $"relatorios.{nome}.rodada-falhou", new Dictionary<string, object?> { ["erro"] = ex.GetType().Name });
        }
    }
}
