using System.Diagnostics.CodeAnalysis;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Kernel.Audit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Quartz;

namespace Flow4Tech.Infrastructure.Outbox;

public static class OutboxServices
{
    /// <summary>The worker retries once per sweep; at the 1 s default this parks a failing event after about 80 s (F4-0203, F4-0334).</summary>
    public const int MaxAttempts = 80;

    /// <summary>
    /// Registers the dispatcher, the sweeper and the worker that runs the sweep inside the host (ADR-003, F4-0216). Needs <c>AddTenantData</c> (application
    /// credential), <c>AddAuditoria</c> and an <c>IClock</c>; every registered <see cref="IOutboxConsumer"/> is delivered to. <paramref name="interval"/> is
    /// read when the host starts; null leaves the worker off.
    /// </summary>
    public static IServiceCollection AddOutboxWorker(this IServiceCollection services, Func<IServiceProvider, TimeSpan?> interval)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(interval);
        services.TryAddSingleton(provider => ActivatorUtilities.CreateInstance<OutboxDispatcher>(provider, new OutboxOptions { MaxAttempts = MaxAttempts }));
        services.TryAddSingleton<OutboxSweeper>();
        services.AddHostedService(provider => new OutboxWorker(provider, interval));
        return services;
    }
}

/// <summary>
/// The in-process worker: a Quartz scheduler (RAM store, ADR-003) whose one recurring job sweeps the outbox. The first sweep comes one interval after the
/// start, a sweep never overlaps the previous one, and several instances may run it (rows are taken with SKIP LOCKED). Nothing durable lives here: an
/// interrupted delivery rolls back and the next sweep takes it again.
/// </summary>
internal sealed class OutboxWorker(IServiceProvider services, Func<IServiceProvider, TimeSpan?> interval) : IHostedService, IDisposable
{
    private readonly CancellationTokenSource _stopping = new();
    private IScheduler? _scheduler;
    private volatile bool _disposed;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (interval(services) is not { } every)
        {
            return;
        }

        // The scheduler repository of Quartz is process-wide and keyed by name: a unique name keeps hosts of one process (tests) apart.
        var name = new Dictionary<string, string?>(StringComparer.Ordinal) { ["quartz.scheduler.instanceName"] = $"outbox-{Guid.NewGuid():N}" };
        _scheduler = await QuartzSchedulerBuilder.Create(_ => { }).UseProperties(name).BuildScheduler(cancellationToken);
        var data = new JobDataMap { [SweepJob.Key] = new Func<Task>(SweepAsync) };
        await _scheduler.ScheduleJob(
            JobBuilder.Create<SweepJob>().UsingJobData(data).Build(),
            TriggerBuilder.Create().StartAt(DateTimeOffset.UtcNow + every).WithSimpleSchedule(s => s.WithInterval(every).RepeatForever()).Build(),
            cancellationToken: cancellationToken);
        await _scheduler.Start(cancellationToken);
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        // The host may dispose its services before it stops them (a test factory does); the token source is gone then and nothing is left to cancel.
        if (!_disposed)
        {
            await _stopping.CancelAsync();
        }

        if (_scheduler is not null)
        {
            await _scheduler.Shutdown(waitForJobsToComplete: true, cancellationToken);
        }
    }

    public void Dispose()
    {
        _disposed = true;
        _stopping.Dispose();
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A failed sweep (database away) is logged and the next one tries again.")]
    private async Task SweepAsync()
    {
        if (services.EmRepouso())
        {
            return;
        }

        try
        {
            await services.GetRequiredService<OutboxSweeper>().SweepAsync(cancellationToken: _stopping.Token);
        }
        catch (OperationCanceledException) when (_stopping.IsCancellationRequested)
        {
            // The host is stopping: the delivery in flight rolled back and stays pending.
        }
        catch (Exception ex)
        {
            services.GetRequiredService<ITechnicalLog>().Write(
                LogSeverity.Error,
                "outbox.sweep-failed",
                new Dictionary<string, object?>(StringComparer.Ordinal) { ["Erro"] = ex.GetType().Name });
        }
    }

    [DisallowConcurrentExecution]
    [SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Quartz creates it by type.")]
    private sealed class SweepJob : IJob
    {
        public const string Key = "sweep";

        public async ValueTask Execute(IJobExecutionContext context, CancellationToken cancellationToken) =>
            await ((Func<Task>)context.MergedJobDataMap[Key]!)();
    }
}
