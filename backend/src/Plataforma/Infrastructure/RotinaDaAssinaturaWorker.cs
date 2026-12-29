using System.Diagnostics.CodeAnalysis;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Infrastructure.Outbox;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Plataforma.Application;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Flow4Tech.Plataforma.Infrastructure;

/// <summary>
/// The routines of the subscription as a background job behind <see cref="IBackgroundJobs"/> (F4-0286): the timer only enqueues <see cref="TipoDoJob"/>; the handler runs <see cref="RotinaDaAssinatura"/> at the instant of
/// the clock. The job belongs to the PLATFORM (it visits every organization by itself), so it carries no organization: the context is empty on purpose. At least once and idempotent: a job taken twice, or two
/// instances of the host, change nothing the second time (the write checks the state it expects, a schedule closes once).
/// </summary>
public static class RotinaDaAssinaturaJobs
{
    /// <summary>Job type name. Stable: never rename once published.</summary>
    public const string TipoDoJob = "assinatura.rotina";

    public static Job Rotina() => new(new OrganizationContext(Guid.Empty, Guid.Empty), TipoDoJob, "{}");

    public static JobHandler Handler(RotinaDaAssinatura rotina, IClock clock)
    {
        ArgumentNullException.ThrowIfNull(rotina);
        ArgumentNullException.ThrowIfNull(clock);
        return async (job, cancellationToken) =>
        {
            if (string.Equals(job.Type, TipoDoJob, StringComparison.Ordinal))
            {
                await rotina.ExecutarAsync(clock.UtcNow, cancellationToken);
            }
        };
    }
}

public static class RotinaDaAssinaturaServices
{
    /// <summary>
    /// Runs the routines every <paramref name="intervalo"/> (read when the host starts; null leaves the worker off). Needs <c>AddPlataforma</c> and an <see cref="IClock"/>. Several hosts may run it: the routines are idempotent.
    /// </summary>
    public static IServiceCollection AddRotinaDaAssinatura(this IServiceCollection services, Func<IServiceProvider, TimeSpan?> intervalo)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(intervalo);
        services.AddHostedService(provider => new RotinaDaAssinaturaWorker(provider, intervalo));
        return services;
    }
}

internal sealed class RotinaDaAssinaturaWorker(IServiceProvider services, Func<IServiceProvider, TimeSpan?> intervalo) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (intervalo(services) is not { } cada)
        {
            return;
        }

        var jobs = new InProcessBackgroundJobs();
        var rotina = services.GetRequiredService<RotinaDaAssinatura>();
        var log = services.GetRequiredService<ITechnicalLog>();
        var handler = RotinaDaAssinaturaJobs.Handler(rotina, services.GetRequiredService<IClock>());
        await jobs.StartAsync((job, ct) => ExecutarAsync(handler, job, log, ct), stoppingToken);
        using var timer = new PeriodicTimer(cada);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                if (services.EmRepouso())
                {
                    continue;
                }

                await jobs.EnqueueAsync(RotinaDaAssinaturaJobs.Rotina(), stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The host is stopping.
        }
        finally
        {
            await jobs.StopAsync(CancellationToken.None);
        }
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A failed round (database away) is logged and the next tick tries again.")]
    private static async Task ExecutarAsync(JobHandler handler, Job job, ITechnicalLog log, CancellationToken cancellationToken)
    {
        try
        {
            await handler(job, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Stopping: nothing is half done that the next round does not finish.
        }
        catch (Exception ex)
        {
            log.Write(LogSeverity.Error, "assinatura.rotina-falhou", new Dictionary<string, object?> { ["erro"] = ex.GetType().Name });
        }
    }
}
