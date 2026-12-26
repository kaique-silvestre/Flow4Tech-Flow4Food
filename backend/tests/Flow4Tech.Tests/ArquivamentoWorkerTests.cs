using System.Collections.Concurrent;
using Flow4Tech.Infrastructure.Archive;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Flow4Tech.Tests;

/// <summary>F4-0347: the real worker of the monthly archiving in a real host whose database is away. No Docker: nothing listens on the port.</summary>
public sealed class ArquivamentoWorkerTests
{
    private sealed class RelogioDoSistema : IClock
    {
        public DateTimeOffset UtcNow => TimeProvider.System.GetUtcNow();
    }

    /// <summary>Completes when the second failed round is logged: the worker outlived the first one.</summary>
    private sealed class LogDasVoltas : ITechnicalLog
    {
        private readonly TaskCompletionSource _segunda = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public ConcurrentQueue<string> Eventos { get; } = new();

        public Task SegundaVolta => _segunda.Task;

        public void Write(LogSeverity severity, string eventName, IReadOnlyDictionary<string, object?>? fields = null)
        {
            Eventos.Enqueue(eventName);
            if (Eventos.Count >= 2)
            {
                _ = _segunda.TrySetResult();
            }
        }
    }

    private sealed class PrazoFixo : IPrazosQuentes
    {
        public Task<PrazosQuentes> LerAsync(CancellationToken cancellationToken) => Task.FromResult(new PrazosQuentes(24, new Dictionary<Guid, int>()));
    }

    [Fact]
    public async Task With_the_database_away_the_host_stays_up_the_failure_is_logged_and_the_next_round_runs()
    {
        await using var semBanco = Npgsql.NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Username=x;Password=x;Database=x;Timeout=2");
        var log = new LogDasVoltas();
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddSingleton<IClock>(new RelogioDoSistema());
        builder.Services.AddSingleton<ITechnicalLog>(log);
        builder.Services.AddSingleton(new SalesUnitsDatabase(semBanco));
        builder.Services.AddArquivamentoMensal(_ => false, _ => new ConfiguracaoDoArquivamento(TimeSpan.FromMilliseconds(20), 0, 24));

        builder.Services.AddSingleton<IPrazosQuentes>(new PrazoFixo());

        // The round fails before it reaches any month, so the archiving itself needs no dependency here.
        builder.Services.AddSingleton(new ArquivamentoMensal(null!, null!, null!, null!, null!, false));
        using var host = builder.Build();
        var parando = host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping;
        var parou = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var registro = parando.Register(() => parou.TrySetResult());

        await host.StartAsync();
        var primeiro = await Task.WhenAny(log.SegundaVolta, parou.Task).WaitAsync(TimeSpan.FromSeconds(30));

        Assert.False(parando.IsCancellationRequested, "the worker stopped the host");
        Assert.Same(log.SegundaVolta, primeiro);
        Assert.All(log.Eventos, e => Assert.Equal("arquivamento.rodada-falhou", e));

        // Stopping the host still ends the routine, without an error of its own.
        await host.StopAsync();
        Assert.True(host.Services.GetServices<IHostedService>().OfType<BackgroundService>().Single().ExecuteTask!.IsCompletedSuccessfully);
    }
}
