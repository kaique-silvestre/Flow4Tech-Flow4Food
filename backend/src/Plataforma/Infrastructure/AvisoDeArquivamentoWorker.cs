using System.Diagnostics.CodeAnalysis;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Plataforma.Application;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Flow4Tech.Plataforma.Infrastructure;

/// <summary>The units that ever sold (registry of migration 0260): the round visits one per organization under its own context.</summary>
internal sealed class UnidadesDoAvisoDeArquivamento(SalesUnitsDatabase unidades) : IUnidadesDoAvisoDeArquivamento
{
    public Task<IReadOnlyList<OrganizationContext>> ListarAsync(CancellationToken cancellationToken) => unidades.ListAsync(cancellationToken);
}

/// <summary>Runs the archiving notice every <c>intervalo</c>; null leaves it off. A round never overlaps the previous one, and a failed one is logged and tried again (the notice is idempotent).</summary>
internal sealed class AvisoDeArquivamentoWorker(IServiceProvider services, Func<IServiceProvider, TimeSpan?> intervalo) : BackgroundService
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

                await RodarAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The host is stopping.
        }
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A failed round (database away, no platform credential) is logged and the next one tries again.")]
    private async Task RodarAsync(CancellationToken cancellationToken)
    {
        try
        {
            await services.GetRequiredService<AvisoDeArquivamento>().RodarAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            services.GetRequiredService<ITechnicalLog>().Write(LogSeverity.Error, "plataforma.arquivamento-aviso.rodada-falhou", new Dictionary<string, object?>(StringComparer.Ordinal) { ["Erro"] = ex.GetType().Name });
        }
    }
}

public static class AvisoDeArquivamentoServices
{
    /// <summary>The notice of the archiving (F4-0317). Needs <c>AddPlataforma</c>, <c>AddNotificacoes</c> and an <see cref="IClock"/>. <paramref name="intervalo"/> null = off.</summary>
    public static IServiceCollection AddAvisoDeArquivamento(this IServiceCollection services, Func<IServiceProvider, TimeSpan?> intervalo)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(intervalo);
        services.TryAddSingleton<SalesUnitsDatabase>();
        services.AddSingleton<IUnidadesDoAvisoDeArquivamento, UnidadesDoAvisoDeArquivamento>();
        services.AddSingleton<AvisoDeArquivamento>();
        services.AddHostedService(provider => new AvisoDeArquivamentoWorker(provider, intervalo));
        return services;
    }
}
