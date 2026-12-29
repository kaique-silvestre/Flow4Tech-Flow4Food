using System.Diagnostics.CodeAnalysis;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Flow4Tech.Infrastructure.Archive;

/// <summary>How the routine runs. <see cref="Apagar"/> false = export and check only. The window is in UTC hours (start inclusive, end exclusive; start &gt; end wraps midnight). The hot period is not here: see <see cref="IPrazosQuentes"/>.</summary>
public sealed record ConfiguracaoDoArquivamento(TimeSpan Intervalo, int JanelaInicioUtc, int JanelaFimUtc);

/// <summary>The hot period in force, in months: the organization's own when its plan has one, else the global one.</summary>
public sealed record PrazosQuentes(int Global, IReadOnlyDictionary<Guid, int> PorOrganizacao)
{
    public int De(Guid organizacaoId) => PorOrganizacao.TryGetValue(organizacaoId, out var meses) ? meses : Global;
}

/// <summary>Reads the hot periods the Control Tower defines (F4-0317), the same ones the notice to the owner uses. Read again at every round, so a change takes effect without a restart.</summary>
public interface IPrazosQuentes
{
    Task<PrazosQuentes> LerAsync(CancellationToken cancellationToken);
}

/// <summary>One round: for each organization, one at a time, every month older than the hot period that is not archived yet, oldest first. A failure stops THAT organization (logged) and the next one goes on. Not even failing to list them or to read the hot periods throws (without the periods nothing is archived): an exception out of the worker would stop the host (F4-0347).</summary>
public sealed class RodadaDeArquivamento(ArquivamentoMensal arquivamento, SalesUnitsDatabase unidades, IPrazosQuentes prazos, ITechnicalLog log, IClock clock)
{
    public static bool NaJanela(int hora, int inicio, int fim) => inicio <= fim ? hora >= inicio && hora < fim : hora >= inicio || hora < fim;

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "One organization failing (cold layer away, a file that does not match) is logged and must not stop the others; the next round resumes it.")]
    public async Task RodarAsync(CancellationToken cancellationToken)
    {
        var hoje = clock.UtcNow;
        foreach (var (organizacao, quenteMeses) in await ListarAsync(cancellationToken))
        {
            var limite = new DateOnly(hoje.Year, hoje.Month, 1).AddMonths(-(quenteMeses + 1));
            try
            {
                if (await arquivamento.PrimeiroMesAsync(organizacao, cancellationToken) is not { } primeiro)
                {
                    continue;
                }

                for (var mes = primeiro; mes <= limite; mes = mes.AddMonths(1))
                {
                    if (await arquivamento.ArquivarMesAsync(organizacao, mes, cancellationToken) == ResultadoDoArquivamento.EsquemaMudou)
                    {
                        log.Write(LogSeverity.Warning, "arquivamento.esquema-mudou", new Dictionary<string, object?>(StringComparer.Ordinal) { ["OrganizacaoId"] = organizacao.OrganizationId, ["Mes"] = $"{mes:yyyy-MM}" });
                    }
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                log.Write(LogSeverity.Error, "arquivamento.organizacao-falhou", new Dictionary<string, object?>(StringComparer.Ordinal) { ["OrganizacaoId"] = organizacao.OrganizationId, ["Erro"] = ex.GetType().Name });
            }
        }
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The database away while listing the organizations and their hot periods is logged and must not stop the host; the next round tries again.")]
    private async Task<IReadOnlyList<(OrganizationContext Organizacao, int QuenteMeses)>> ListarAsync(CancellationToken cancellationToken)
    {
        try
        {
            var organizacoes = (await unidades.ListAsync(cancellationToken)).DistinctBy(u => u.OrganizationId).ToList();
            var quentes = await prazos.LerAsync(cancellationToken);
            return [.. organizacoes.Select(o => (o, quentes.De(o.OrganizationId)))];
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            log.Write(LogSeverity.Error, "arquivamento.rodada-falhou", new Dictionary<string, object?>(StringComparer.Ordinal) { ["Erro"] = ex.GetType().Name });
            return [];
        }
    }
}

internal sealed class ArquivamentoWorker(IServiceProvider services, Func<IServiceProvider, ConfiguracaoDoArquivamento?> configuracao) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (configuracao(services) is not { } config)
        {
            return;
        }

        using var timer = new PeriodicTimer(config.Intervalo);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                if (!services.EmRepouso() && RodadaDeArquivamento.NaJanela(services.GetRequiredService<IClock>().UtcNow.Hour, config.JanelaInicioUtc, config.JanelaFimUtc))
                {
                    await services.GetRequiredService<RodadaDeArquivamento>().RodarAsync(stoppingToken);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The host is stopping.
        }
    }
}

public static class ArquivamentoServices
{
    /// <summary>
    /// The monthly archiving (F4-0318). Needs <c>AddTenantData</c>, <c>AddAuditoria</c>, <c>AddArmazenamentoFrio</c>, an <see cref="IClock"/>, an <see cref="IGarantidorDeAgregadosDoMes"/> and an <see cref="IPrazosQuentes"/>.
    /// <paramref name="configuracao"/> null leaves the round OFF (the default in every environment); <paramref name="apagar"/> false makes it export and check without deleting.
    /// </summary>
    public static IServiceCollection AddArquivamentoMensal(this IServiceCollection services, Func<IServiceProvider, bool> apagar, Func<IServiceProvider, ConfiguracaoDoArquivamento?> configuracao)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(apagar);
        ArgumentNullException.ThrowIfNull(configuracao);
        services.TryAddSingleton<SalesUnitsDatabase>();
        services.AddSingleton(provider => ActivatorUtilities.CreateInstance<ArquivamentoMensal>(provider, apagar(provider)));
        services.AddSingleton<RodadaDeArquivamento>();
        services.AddHostedService(provider => new ArquivamentoWorker(provider, configuracao));
        return services;
    }
}
