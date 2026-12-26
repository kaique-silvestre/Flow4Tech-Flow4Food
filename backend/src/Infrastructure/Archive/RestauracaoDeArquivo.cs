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

    public long Presentes { get; set; }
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
    public async Task<ResultadoDoPedido> PedirAsync(OrganizationContext organizacao, DateOnly mes, string origem, string solicitante, string? motivo, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organizacao);
        mes = new DateOnly(mes.Year, mes.Month, 1);
        var agora = clock.UtcNow;
        var atual = (await ListarNaUnidadeAsync(organizacao, agora, cancellationToken)).SingleOrDefault(m => m.Mes == mes);
        switch (atual?.Situacao)
        {
            case null:
                return ResultadoDoPedido.NaoArquivado;
            case SituacaoDoMes.Pedida:
                return ResultadoDoPedido.JaPedida;
            case SituacaoDoMes.Restaurada:
                return ResultadoDoPedido.JaRestaurada;
        }

        await using var context = ArquivamentoMensal.Contexto(organizacao);
        _ = await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO restauracoes_arquivo (organizacao_id, categoria, mes, estado, origem, solicitante, pedida_em)
            VALUES ({organizacao.OrganizationId}, {ArquivamentoMensal.Categoria}, {mes}, 'pedida', {origem}, {solicitante}, {agora})
            ON CONFLICT (organizacao_id, categoria, mes) DO UPDATE SET estado = 'pedida', origem = EXCLUDED.origem, solicitante = EXCLUDED.solicitante, pedida_em = EXCLUDED.pedida_em, restaurada_em = NULL, expira_em = NULL
            """,
            cancellationToken);
        var depois = new JsonObject { ["mes"] = $"{mes:yyyy-MM}", ["origem"] = origem, ["solicitante"] = solicitante };
        if (!string.IsNullOrWhiteSpace(motivo))
        {
            depois["motivo"] = motivo.Trim();
        }

        await audit.RecordAsync(organizacao, new AuditEntry { Action = RestauracaoAuditActions.Pedida, ObjectType = "arquivamento", ObjectId = $"{ArquivamentoMensal.Categoria}:{mes:yyyy-MM}", After = depois }, cancellationToken);
        return ResultadoDoPedido.Pedida;
    }

    /// <summary>The archived months of the organization (newest first) and where each restoration stands. Months still in the database (not yet deleted) are not listed: nothing to restore.</summary>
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
                ("falhou", "apagado") => SituacaoDoMes.Falhou,
                (_, "apagado") => SituacaoDoMes.Arquivado,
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
/// does not match refuses the whole month and NOTHING is inserted; (2) the lines go back with their own ids, parents before children, in batches under the RLS of the organization, and each batch must find
/// every line present IDENTICAL to the file or it rolls back; (3) the register of the month goes back to `exportado` (its rows are in the database again), the request becomes `restaurada` with a deadline and the
/// owner is told. The routine of the archiving leaves the month alone until the deadline and then deletes the same lines again, from the same files (no new file when nothing changed). Idempotent: a line that
/// is already there is left alone, so a run that died in the middle simply finishes.
/// </summary>
public sealed class RestauracaoDeArquivo(IUnitOfWork unitOfWork, CamadaFria camada, IAuditLog audit, IAvisoDeRestauracao aviso, IClock clock, TimeSpan prazo)
{
    private const int Lote = 500;

    private static readonly System.Text.Json.JsonSerializerOptions Json = new(System.Text.Json.JsonSerializerDefaults.Web);

    public static readonly TimeSpan PrazoPadrao = TimeSpan.FromDays(30);

    /// <summary>Restores every month asked and not done yet. A file that does not match marks the request `falhou` (nothing was inserted) and the others go on.</summary>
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
                await unitOfWork.ExecuteAsync(organizacao, ct => FalharAsync(organizacao, pedida.Mes, ct), cancellationToken);
            }
        }
    }

    private async Task RestaurarAsync(OrganizationContext organizacao, DateOnly mes, CancellationToken cancellationToken)
    {
        var registro = await unitOfWork.ExecuteAsync(organizacao, ct => ArquivamentoMensal.LerRegistroAsync(organizacao, mes, clock.UtcNow, ct), cancellationToken);
        if (registro is not { Estado: "apagado" })
        {
            // Nothing left the database (or it is already back): the request is moot; mark it done without touching anything.
            await unitOfWork.ExecuteAsync(organizacao, ct => ConcluirAsync(organizacao, mes, [], registro is not null, ct), cancellationToken);
            return;
        }

        var arquivos = System.Text.Json.JsonSerializer.Deserialize<List<ArquivoDaTabela>>(registro.Arquivos, Json)!;
        var lidos = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (var arquivo in arquivos)
        {
            lidos[arquivo.Tabela] = await ArquivamentoMensal.LerConferidoAsync(camada, organizacao.OrganizationId, arquivo, cancellationToken);
        }

        foreach (var tabela in ArquivamentoMensal.OrdemDeApagar.Reverse().Where(lidos.ContainsKey))
        {
            foreach (var lote in lidos[tabela].Chunk(Lote))
            {
                await unitOfWork.ExecuteAsync(organizacao, ct => InserirLoteAsync(organizacao, tabela, lote, ct), cancellationToken);
            }
        }

        await unitOfWork.ExecuteAsync(organizacao, ct => ConcluirAsync(organizacao, mes, arquivos, true, ct), cancellationToken);
    }

    private static async Task<bool> InserirLoteAsync(OrganizationContext organizacao, string tabela, string[] lote, CancellationToken ct)
    {
        await using var context = ArquivamentoMensal.Contexto(organizacao);
        var primeiras = lote.Select(l => ArquivamentoMensal.Primeira(tabela, l)).Distinct().ToArray();
        var distintas = lote.Distinct(StringComparer.Ordinal).Count();
        var r = (await context.Database.SqlQuery<ResultadoDaRestauracao>($"""SELECT inseridas AS "Inseridas", presentes AS "Presentes" FROM arquivamento_restaurar({tabela}, {primeiras}, {lote})""").ToListAsync(ct)).Single();
        return r.Presentes == distintas
            ? true
            : throw new InvalidOperationException($"Restoring {tabela}: only {r.Presentes} of {distintas} lines are in the database identical to the file; the batch was rolled back.");
    }

    private async Task<bool> ConcluirAsync(OrganizationContext organizacao, DateOnly mes, IReadOnlyList<ArquivoDaTabela> arquivos, bool voltou, CancellationToken ct)
    {
        await using var context = ArquivamentoMensal.Contexto(organizacao);
        var agora = clock.UtcNow;
        var expira = agora + prazo;
        if (!voltou)
        {
            _ = await context.Database.ExecuteSqlAsync($"UPDATE restauracoes_arquivo SET estado = 'falhou' WHERE categoria = {ArquivamentoMensal.Categoria} AND mes = {mes}", ct);
            return true;
        }

        _ = await context.Database.ExecuteSqlAsync($"UPDATE arquivamentos SET estado = 'exportado', apagado_em = NULL WHERE categoria = {ArquivamentoMensal.Categoria} AND mes = {mes}", ct);
        _ = await context.Database.ExecuteSqlAsync(
            $"UPDATE restauracoes_arquivo SET estado = 'restaurada', restaurada_em = {agora}, expira_em = {expira} WHERE categoria = {ArquivamentoMensal.Categoria} AND mes = {mes}",
            ct);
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
        await aviso.AvisarAsync(organizacao, mes, expira, ct);
        return true;
    }

    private async Task<bool> FalharAsync(OrganizationContext organizacao, DateOnly mes, CancellationToken ct)
    {
        await using var context = ArquivamentoMensal.Contexto(organizacao);
        _ = await context.Database.ExecuteSqlAsync($"UPDATE restauracoes_arquivo SET estado = 'falhou' WHERE categoria = {ArquivamentoMensal.Categoria} AND mes = {mes}", ct);
        await audit.RecordAsync(
            organizacao,
            new AuditEntry { Action = RestauracaoAuditActions.Falhou, ObjectType = "arquivamento", ObjectId = $"{ArquivamentoMensal.Categoria}:{mes:yyyy-MM}", After = new JsonObject { ["mes"] = $"{mes:yyyy-MM}" } },
            ct);
        return true;
    }
}

/// <summary>One round of restorations: every organization that ever sold, one at a time; a failure stops THAT organization (logged) and the next one goes on.</summary>
public sealed class RodadaDeRestauracao(RestauracaoDeArquivo restauracao, SalesUnitsDatabase unidades, ITechnicalLog log)
{
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "One organization failing (cold layer away) is logged and must not stop the others; the next round tries again.")]
    public async Task RodarAsync(CancellationToken cancellationToken)
    {
        foreach (var organizacao in (await unidades.ListAsync(cancellationToken)).GroupBy(u => u.OrganizationId).Select(g => g.First()))
        {
            try
            {
                await restauracao.ProcessarAsync(organizacao, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                log.Write(LogSeverity.Error, "arquivamento.restauracao-falhou", new Dictionary<string, object?>(StringComparer.Ordinal) { ["OrganizacaoId"] = organizacao.OrganizationId, ["Erro"] = ex.GetType().Name });
            }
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
