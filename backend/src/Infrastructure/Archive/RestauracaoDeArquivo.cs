using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Nodes;
using Flow4Tech.Infrastructure.ColdStorage;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Flow4Tech.Infrastructure.Archive;

[AuditCatalog]
public static class RestauracaoAuditActions
{
    public const string Pedida = "arquivamento:restauracao-pedida";

    public const string MesRestaurado = "arquivamento:mes-restaurado";

    public const string Falhou = "arquivamento:restauracao-falhou";
}

/// <summary>Where a restoration was asked: the owner in the app, or the support in the Control Tower.</summary>
public static class OrigemDaRestauracao
{
    public const string App = "app";

    public const string Suporte = "suporte";
}

public enum ResultadoDoPedido
{
    Pedida,
    JaPedida,
    JaRestaurada,
    NaoArquivado,
}

public enum SituacaoDoMes
{
    Arquivado,
    Pedida,
    Restaurada,
    Falhou,
}

/// <summary>An archived month as the owner sees it: what can be asked, what is waiting, what is back (until <paramref name="ExpiraEm"/>).</summary>
public sealed record MesArquivado(DateOnly Mes, SituacaoDoMes Situacao, DateTimeOffset? PedidaEm, DateTimeOffset? RestauradaEm, DateTimeOffset? ExpiraEm);

/// <summary>Port: tells the owner a month is back (a notice in the center). Adapted in the host over the notices module; joins the unit of work in progress.</summary>
public interface IAvisoDeRestauracao
{
    Task AvisarAsync(OrganizationContext organizacao, DateOnly mes, DateTimeOffset expiraEm, CancellationToken cancellationToken);
}

internal sealed class LinhaDoPedido
{
    public DateOnly Mes { get; set; }

    public string EstadoDoMes { get; set; } = "";

    public string? Estado { get; set; }

    public DateTimeOffset? PedidaEm { get; set; }

    public DateTimeOffset? RestauradaEm { get; set; }

    public DateTimeOffset? ExpiraEm { get; set; }
}

internal sealed class ResultadoDaRestauracao
{
    public long Inseridas { get; set; }

    public long Identicas { get; set; }

    public long Faltantes { get; set; }
}

internal sealed class LinhaDeMes
{
    public DateOnly Mes { get; set; }
}

/// <summary>
/// The REQUEST of a restoration (F4-0319): validates that the month is archived, records the request and audits it. It never touches the cold layer, so it exists without it. Every call joins the unit of work in
/// progress of <c>organizacao</c> (the app route and the Control Tower open it); the same request twice is one.
/// </summary>
public sealed class PedidosDeRestauracao(IAuditLog audit, IClock clock)
{
    public async Task<ResultadoDoPedido> PedirAsync(OrganizationContext organizacao, DateOnly mes, string origem, string solicitante, string? motivo, CancellationToken cancellationToken) =>
        (await PedirAsync(organizacao, [mes], origem, solicitante, motivo, cancellationToken))[0];

    /// <summary>
    /// Several months in one request; the answers come in the order of <paramref name="meses"/>. Every request row is written first, in the order of the months, and only then audited: the chain of the audit is a
    /// lock of the organization, and taking a row after it would deadlock with another request that holds that row and waits for the chain (ADR-003, "Lock order").
    /// </summary>
    public async Task<IReadOnlyList<ResultadoDoPedido>> PedirAsync(OrganizationContext organizacao, IReadOnlyList<DateOnly> meses, string origem, string solicitante, string? motivo, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organizacao);
        ArgumentNullException.ThrowIfNull(meses);
        var agora = clock.UtcNow;
        var atuais = (await ListarNaUnidadeAsync(organizacao, agora, cancellationToken)).ToDictionary(m => m.Mes, m => m.Situacao);
        var resultados = new SortedDictionary<DateOnly, ResultadoDoPedido>();
        await using var context = ArquivamentoMensal.Contexto(organizacao);
        foreach (var mes in meses.Select(Primeiro).Distinct().Order())
        {
            resultados[mes] = !atuais.TryGetValue(mes, out var situacao)
                ? ResultadoDoPedido.NaoArquivado
                : situacao switch
                {
                    SituacaoDoMes.Pedida => ResultadoDoPedido.JaPedida,
                    SituacaoDoMes.Restaurada => ResultadoDoPedido.JaRestaurada,
                    _ => await GravarAsync(context, organizacao, mes, origem, solicitante, agora, cancellationToken),
                };
        }

        foreach (var (mes, _) in resultados.Where(r => r.Value == ResultadoDoPedido.Pedida))
        {
            var depois = new JsonObject { ["mes"] = $"{mes:yyyy-MM}", ["origem"] = origem, ["solicitante"] = solicitante };
            if (!string.IsNullOrWhiteSpace(motivo))
            {
                depois["motivo"] = motivo.Trim();
            }

            await audit.RecordAsync(organizacao, new AuditEntry { Action = RestauracaoAuditActions.Pedida, ObjectType = "arquivamento", ObjectId = $"{ArquivamentoMensal.Categoria}:{mes:yyyy-MM}", After = depois }, cancellationToken);
        }

        return [.. meses.Select(m => resultados[Primeiro(m)])];
    }

    private static DateOnly Primeiro(DateOnly mes) => new(mes.Year, mes.Month, 1);

    /// <summary>A request that another one wrote first (both read the month as free) is left as it is.</summary>
    private static async Task<ResultadoDoPedido> GravarAsync(ArquivoDbContext context, OrganizationContext organizacao, DateOnly mes, string origem, string solicitante, DateTimeOffset agora, CancellationToken cancellationToken) =>
        await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO restauracoes_arquivo AS r (organizacao_id, categoria, mes, estado, origem, solicitante, pedida_em)
            VALUES ({organizacao.OrganizationId}, {ArquivamentoMensal.Categoria}, {mes}, 'pedida', {origem}, {solicitante}, {agora})
            ON CONFLICT (organizacao_id, categoria, mes) DO UPDATE SET estado = 'pedida', origem = EXCLUDED.origem, solicitante = EXCLUDED.solicitante, pedida_em = EXCLUDED.pedida_em, restaurada_em = NULL, expira_em = NULL
            WHERE r.estado = 'falhou' OR (r.estado = 'restaurada' AND r.expira_em <= {agora})
            """,
            cancellationToken) == 1
            ? ResultadoDoPedido.Pedida
            : ResultadoDoPedido.JaPedida;

    /// <summary>The archived months of the organization (newest first) and where each restoration stands. Months still in the database (never deleted) are not listed: nothing to restore. A month past its deadline is listed again at once: the archiving may already have taken part of it back.</summary>
    public Task<IReadOnlyList<MesArquivado>> ListarNaUnidadeAsync(OrganizationContext organizacao, CancellationToken cancellationToken) => ListarNaUnidadeAsync(organizacao, clock.UtcNow, cancellationToken);

    private static async Task<IReadOnlyList<MesArquivado>> ListarNaUnidadeAsync(OrganizationContext organizacao, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        await using var context = ArquivamentoMensal.Contexto(organizacao);
        var linhas = await context.Database.SqlQuery<LinhaDoPedido>(
            $"""
            SELECT a.mes AS "Mes", a.estado AS "EstadoDoMes", r.estado AS "Estado", r.pedida_em AS "PedidaEm", r.restaurada_em AS "RestauradaEm", r.expira_em AS "ExpiraEm"
            FROM arquivamentos a LEFT JOIN restauracoes_arquivo r ON r.categoria = a.categoria AND r.mes = a.mes
            WHERE a.categoria = {ArquivamentoMensal.Categoria} ORDER BY a.mes DESC
            """).ToListAsync(cancellationToken);
        var saida = new List<MesArquivado>();
        foreach (var l in linhas)
        {
            var situacao = (l.Estado, l.EstadoDoMes) switch
            {
                ("pedida", _) => SituacaoDoMes.Pedida,
                ("restaurada", "exportado") when l.ExpiraEm > agora => SituacaoDoMes.Restaurada,
                ("falhou", _) => SituacaoDoMes.Falhou,
                (_, "apagado") or ("restaurada", _) => SituacaoDoMes.Arquivado,
                _ => (SituacaoDoMes?)null,
            };
            if (situacao is { } s)
            {
                saida.Add(new MesArquivado(l.Mes, s, l.PedidaEm, l.RestauradaEm, l.ExpiraEm));
            }
        }

        return saida;
    }
}

/// <summary>
/// Restores the months that were asked (F4-0319, ADR-036), one organization at a time: (1) the cold files of the month are READ and checked against the register (count and hash, authenticated envelope): a file that
/// does not match refuses the whole month; (2) in ONE unit of work the lines go back with their own ids, parents before children, under the RLS of the organization, and every inserted row must read back IDENTICAL
/// to the file; the register of the month goes back to `exportado` (its rows are in the database again), the request becomes `restaurada` with a deadline and the owner is told. Either all of it happens or
/// NOTHING is inserted. The routine of the archiving leaves the month alone until the deadline and then deletes the same lines again, from the same files (no new file when nothing changed). Idempotent: a row
/// that is already there is left alone.
/// </summary>
public sealed class RestauracaoDeArquivo(IUnitOfWork unitOfWork, CamadaFria camada, IAuditLog audit, IAvisoDeRestauracao aviso, IClock clock, TimeSpan prazo)
{
    private const int Lote = 500;

    private static readonly System.Text.Json.JsonSerializerOptions Json = new(System.Text.Json.JsonSerializerDefaults.Web);

    public static readonly TimeSpan PrazoPadrao = TimeSpan.FromDays(30);

    /// <summary>
    /// Restores every month asked and not done yet. What trying again cannot fix (a file that does not match, a line the database refuses) marks the request `falhou`, audited, and the next months go on; anything else
    /// (cold layer or database away) leaves the request waiting for the next round.
    /// </summary>
    public async Task ProcessarAsync(OrganizationContext organizacao, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(organizacao);
        var pedidas = await unitOfWork.ExecuteAsync(
            organizacao,
            async ct =>
            {
                await using var context = ArquivamentoMensal.Contexto(organizacao);
                return await context.Database.SqlQuery<LinhaDeMes>($"""SELECT mes AS "Mes" FROM restauracoes_arquivo WHERE categoria = {ArquivamentoMensal.Categoria} AND estado = 'pedida' ORDER BY mes""").ToListAsync(ct);
            },
            cancellationToken);
        foreach (var pedida in pedidas)
        {
            try
            {
                await RestaurarAsync(organizacao, pedida.Mes, cancellationToken);
            }
            catch (ArquivoFrioInvalidoException)
            {
                await unitOfWork.ExecuteAsync(organizacao, ct => FalharAsync(organizacao, pedida.Mes, "arquivo-nao-confere", ct), cancellationToken);
            }
            catch (Exception ex) when (RecusaDoBanco(ex) is not null)
            {
                await unitOfWork.ExecuteAsync(organizacao, ct => FalharAsync(organizacao, pedida.Mes, $"banco-recusou:{RecusaDoBanco(ex)}", ct), cancellationToken);
            }
        }
    }

    /// <summary>The SQLSTATE of a refusal that repeating cannot fix: data (22), constraint (23), schema or privilege (42) or a raise of a function (P0). Null for the rest (connection, deadlock, resources...).</summary>
    private static string? RecusaDoBanco(Exception? ex)
    {
        for (; ex is not null; ex = ex.InnerException)
        {
            if (ex is DbException { SqlState: { Length: 5 } estado })
            {
                return estado[..2] is "22" or "23" or "42" or "P0" ? estado : null;
            }
        }

        return null;
    }

    private async Task RestaurarAsync(OrganizationContext organizacao, DateOnly mes, CancellationToken cancellationToken)
    {
        var registro = await unitOfWork.ExecuteAsync(organizacao, ct => ArquivamentoMensal.LerRegistroAsync(organizacao, mes, clock.UtcNow, ct), cancellationToken)
            ?? throw new ArquivoFrioInvalidoException("The month has no register of the archiving.");

        // A month past its deadline may be only partly gone (`exportado`): the same files put back what is missing.
        var arquivos = System.Text.Json.JsonSerializer.Deserialize<List<ArquivoDaTabela>>(registro.Arquivos, Json)!;
        var lidos = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (var arquivo in arquivos)
        {
            lidos[arquivo.Tabela] = await ArquivamentoMensal.LerConferidoAsync(camada, organizacao.OrganizationId, arquivo, cancellationToken);
        }

        await unitOfWork.ExecuteAsync(
            organizacao,
            async ct =>
            {
                await ArquivamentoMensal.TravarRegistroAsync(organizacao, mes, ct);
                var agora = clock.UtcNow;
                if (!await ConcluirPedidoAsync(organizacao, mes, agora, ct))
                {
                    return false; // Another instance answered the request meanwhile.
                }

                foreach (var tabela in ArquivamentoMensal.OrdemDeApagar.Reverse().Where(lidos.ContainsKey))
                {
                    foreach (var lote in lidos[tabela].Chunk(Lote))
                    {
                        await InserirLoteAsync(organizacao, tabela, lote, ct);
                    }
                }

                await AvisarEAuditarAsync(organizacao, mes, agora + prazo, arquivos, ct);
                return true;
            },
            cancellationToken);
    }

    private static async Task InserirLoteAsync(OrganizationContext organizacao, string tabela, string[] lote, CancellationToken ct)
    {
        await using var context = ArquivamentoMensal.Contexto(organizacao);
        var primeiras = lote.Select(l => ArquivamentoMensal.Primeira(tabela, l)).Distinct().ToArray();
        var r = (await context.Database.SqlQuery<ResultadoDaRestauracao>($"""SELECT inseridas AS "Inseridas", identicas AS "Identicas", faltantes AS "Faltantes" FROM arquivamento_restaurar({tabela}, {primeiras}, {lote})""").ToListAsync(ct)).Single();
        if (r.Identicas != r.Inseridas || r.Faltantes != 0)
        {
            throw new ArquivoFrioInvalidoException($"Restoring {tabela}: {r.Inseridas} rows inserted, {r.Identicas} identical to the file, {r.Faltantes} missing; nothing was restored.");
        }
    }

    /// <summary>Takes the request from `pedida` to `restaurada` and the register back to `exportado`. False = the request is no longer waiting: nothing was written.</summary>
    private async Task<bool> ConcluirPedidoAsync(OrganizationContext organizacao, DateOnly mes, DateTimeOffset agora, CancellationToken ct)
    {
        await using var context = ArquivamentoMensal.Contexto(organizacao);
        if (await context.Database.ExecuteSqlAsync(
            $"UPDATE restauracoes_arquivo SET estado = 'restaurada', restaurada_em = {agora}, expira_em = {agora + prazo} WHERE categoria = {ArquivamentoMensal.Categoria} AND mes = {mes} AND estado = 'pedida'",
            ct) == 0)
        {
            return false;
        }

        _ = await context.Database.ExecuteSqlAsync($"UPDATE arquivamentos SET estado = 'exportado', apagado_em = NULL WHERE categoria = {ArquivamentoMensal.Categoria} AND mes = {mes}", ct);
        return true;
    }

    /// <summary>The notice before the audit: no row is locked after the chain (ADR-003, "Lock order").</summary>
    private async Task AvisarEAuditarAsync(OrganizationContext organizacao, DateOnly mes, DateTimeOffset expira, IReadOnlyList<ArquivoDaTabela> arquivos, CancellationToken ct)
    {
        await aviso.AvisarAsync(organizacao, mes, expira, ct);
        await audit.RecordAsync(
            organizacao,
            new AuditEntry
            {
                Action = RestauracaoAuditActions.MesRestaurado,
                ObjectType = "arquivamento",
                ObjectId = $"{ArquivamentoMensal.Categoria}:{mes:yyyy-MM}",
                After = new JsonObject
                {
                    ["mes"] = $"{mes:yyyy-MM}",
                    ["expiraEm"] = expira.ToString("O", System.Globalization.CultureInfo.InvariantCulture),
                    ["tabelas"] = new JsonObject(arquivos.Select(a => KeyValuePair.Create(a.Tabela, (JsonNode?)JsonValue.Create(a.Contagem)))),
                },
            },
            ct);
    }

    private async Task<bool> FalharAsync(OrganizationContext organizacao, DateOnly mes, string motivo, CancellationToken ct)
    {
        await using var context = ArquivamentoMensal.Contexto(organizacao);
        if (await context.Database.ExecuteSqlAsync($"UPDATE restauracoes_arquivo SET estado = 'falhou' WHERE categoria = {ArquivamentoMensal.Categoria} AND mes = {mes} AND estado = 'pedida'", ct) == 0)
        {
            return false; // Another instance answered the request meanwhile.
        }

        await audit.RecordAsync(
            organizacao,
            new AuditEntry { Action = RestauracaoAuditActions.Falhou, ObjectType = "arquivamento", ObjectId = $"{ArquivamentoMensal.Categoria}:{mes:yyyy-MM}", After = new JsonObject { ["mes"] = $"{mes:yyyy-MM}", ["motivo"] = motivo } },
            ct);
        return true;
    }
}

/// <summary>One round of restorations: every organization that ever sold, one at a time; a failure stops THAT organization (logged) and the next one goes on. Not even failing to list them throws: an exception out of the worker would stop the host.</summary>
public sealed class RodadaDeRestauracao(RestauracaoDeArquivo restauracao, SalesUnitsDatabase unidades, ITechnicalLog log)
{
    public async Task RodarAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<OrganizationContext> lista = [];
        await TentarAsync(async () => lista = await unidades.ListAsync(cancellationToken), null, cancellationToken);
        foreach (var organizacao in lista.DistinctBy(u => u.OrganizationId))
        {
            await TentarAsync(() => restauracao.ProcessarAsync(organizacao, cancellationToken), organizacao.OrganizationId, cancellationToken);
        }
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "One organization failing (cold layer away), or the database away while listing them, is logged and must not stop the others nor the host; the next round tries again.")]
    private async Task TentarAsync(Func<Task> passo, Guid? organizacaoId, CancellationToken cancellationToken)
    {
        try
        {
            await passo();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            log.Write(LogSeverity.Error, "arquivamento.restauracao-falhou", new Dictionary<string, object?>(StringComparer.Ordinal) { ["OrganizacaoId"] = organizacaoId, ["Erro"] = ex.GetType().Name });
        }
    }
}

internal sealed class RestauracaoWorker(IServiceProvider services, Func<IServiceProvider, TimeSpan?> intervalo) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (intervalo(services) is not { } cada)
        {
            return;
        }

        using var timer = new PeriodicTimer(cada);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                if (services.EmRepouso())
                {
                    continue;
                }

                await services.GetRequiredService<RodadaDeRestauracao>().RodarAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The host is stopping.
        }
    }
}

public static class RestauracaoServices
{
    /// <summary>The request side (always available: it never reads the cold layer). Needs <c>AddAuditoria</c> and an <see cref="IClock"/>.</summary>
    public static IServiceCollection AddPedidosDeRestauracao(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton<PedidosDeRestauracao>();
        return services;
    }

    /// <summary>The restoring side, with the cold layer (<c>AddArmazenamentoFrio</c>) and an <see cref="IAvisoDeRestauracao"/>. <paramref name="intervalo"/> null = the worker is off.</summary>
    public static IServiceCollection AddRestauracaoDeArquivo(this IServiceCollection services, Func<IServiceProvider, TimeSpan> prazo, Func<IServiceProvider, TimeSpan?> intervalo)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(prazo);
        ArgumentNullException.ThrowIfNull(intervalo);
        services.TryAddSingleton<SalesUnitsDatabase>();
        services.AddSingleton(provider => ActivatorUtilities.CreateInstance<RestauracaoDeArquivo>(provider, prazo(provider)));
        services.AddSingleton<RodadaDeRestauracao>();
        services.AddHostedService(provider => new RestauracaoWorker(provider, intervalo));
        return services;
    }
}
