using System.Collections.Concurrent;
using Flow4Tech.Api;
using Flow4Tech.Infrastructure.Archive;
using Flow4Tech.Infrastructure.ColdStorage;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Flow4Tech.Tests;

/// <summary>
/// The round of the monthly archiving (F4-0318, F4-0348) as the host runs it: every organization that sold, one at a time; a failure of one is logged, does not stop the others and is resumed by the next round;
/// a month still in the hot period stays; nothing runs outside the window or when the routine is off.
/// </summary>
public sealed partial class ComandasEndpointsTests
{
    /// <summary>Fixed instant that counts its readings: each tick of the worker reads it once to check the window.</summary>
    private sealed class RelogioContado(DateTimeOffset agora) : IClock
    {
        private int _leituras;

        public int Leituras => Volatile.Read(ref _leituras);

        public DateTimeOffset UtcNow
        {
            get
            {
                _ = Interlocked.Increment(ref _leituras);
                return agora;
            }
        }
    }

    private sealed class LogGuardado : ITechnicalLog
    {
        public ConcurrentQueue<(string Evento, object? Organizacao, object? Erro)> Linhas { get; } = new();

        public void Write(LogSeverity severity, string eventName, IReadOnlyDictionary<string, object?>? fields = null) => Linhas.Enqueue((eventName, fields?["OrganizacaoId"], fields?["Erro"]));
    }

    /// <summary>Cold layer whose first write for one organization fails (the bucket is away for a moment).</summary>
    private sealed class CamadaQueFalhaUmaVez(IArmazenamentoFrio inner, Guid organizacao) : IArmazenamentoFrio
    {
        private int _falhou;

        public Task GravarAsync(string chave, byte[] conteudo, CancellationToken ct = default) =>
            chave.Contains(organizacao.ToString("N"), StringComparison.Ordinal) && Interlocked.Exchange(ref _falhou, 1) == 0
                ? throw new IOException("camada fria fora do ar")
                : inner.GravarAsync(chave, conteudo, ct);

        public Task<byte[]?> LerAsync(string chave, CancellationToken ct = default) => inner.LerAsync(chave, ct);

        public Task<IReadOnlyList<string>> ListarAsync(string prefixo, CancellationToken ct = default) => inner.ListarAsync(prefixo, ct);

        public Task ApagarAsync(string chave, CancellationToken ct = default) => inner.ApagarAsync(chave, ct);
    }

    private static ServiceProvider RotinaDeArquivamento(Api api, IArmazenamentoFrio armazenamento, IClock clock, ITechnicalLog log, ConfiguracaoDoArquivamento? configuracao) =>
        new ServiceCollection()
            .AddSingleton(api.Services.GetRequiredService<SalesUnitsDatabase>())
            .AddSingleton(api.Services.GetRequiredService<IUnitOfWork>())
            .AddSingleton(api.Services.GetRequiredService<IAuditLog>())
            .AddSingleton<IGarantidorDeAgregadosDoMes>(ActivatorUtilities.CreateInstance<GarantidorDeAgregadosDoMes>(api.Services))
            .AddSingleton(new CamadaFria(armazenamento, ChaveMestraDeTeste))
            .AddSingleton(clock)
            .AddSingleton(log)
            .AddSingleton<IPrazosQuentes>(new PrazosDaPlataforma(new PrazosQuentes(1, new Dictionary<Guid, int>())))
            .AddArquivamentoMensal(_ => true, _ => configuracao)
            .BuildServiceProvider();

    private static async Task AteAsync(Func<Task<bool>> condicao)
    {
        using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        while (!await condicao())
        {
            await Task.Delay(50, limite.Token);
        }
    }

    /// <summary>Organization B enters the list of units that ever sold the way every unit does: by its first row in the daily read model.</summary>
    private async Task VendaDeBNoRelatorioAsync()
    {
        await using var source = Npgsql.NpgsqlDataSource.Create(_appConnection);
        await using var tx = await new TenantDatabase(source).BeginAsync(new OrganizationContext(OrgB, UnitB));
        await Exec(tx, "INSERT INTO relatorio_vendas_dia (organizacao_id, unidade_id, dia, operador_id, metodo, pagamentos, aplicado_centavos, estornos, estornado_centavos) VALUES (@o, @u, '2026-01-10', @g, 'pix', 1, 100, 0, 0)", ("o", OrgB), ("u", UnitB), ("g", DonoB));
        await tx.CommitAsync();
    }

    private async Task<List<(string Mes, string Estado)>> ArquivadosAsync(Guid org, Guid unit) =>
        await QueryAsync(org, unit, "SELECT to_char(mes, 'YYYY-MM'), estado FROM arquivamentos ORDER BY mes", r => (r.GetString(0), r.GetString(1)));

    [Fact]
    public async Task The_archiving_round_goes_on_when_one_organization_fails_resumes_it_next_time_and_respects_window_and_switch()
    {
        var pasta = Path.Combine(Path.GetTempPath(), "arquivo-" + Guid.NewGuid().ToString("N"));
        try
        {
            await using var api = new Api(_appConnection);
            using var client = api.CreateClient();
            var t = await SeedAsync(api);
            var produto = (await CreateProductAsync(client, t.Dono, "ARQ", "Chope", 100)).Id;
            var (_, c4, c5) = await MontarJaneiroAsync(produto);

            await VendaDeBNoRelatorioAsync();

            var disco = new ArmazenamentoFrioEmDisco(pasta);
            var log = new LogGuardado();
            var tick = TimeSpan.FromMilliseconds(20);

            // 12:00 UTC with a window of 06..09: the worker ticks (the clock is read) and does nothing.
            var meioDia = new RelogioContado(new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero));
            await using (var fora = RotinaDeArquivamento(api, disco, meioDia, log, new ConfiguracaoDoArquivamento(tick, 6, 9)))
            {
                var worker = fora.GetRequiredService<IHostedService>();
                await worker.StartAsync(CancellationToken.None);
                await AteAsync(() => Task.FromResult(meioDia.Leituras >= 3));
                await worker.StopAsync(CancellationToken.None);
            }

            // Off (the default of every environment): the worker ends by itself.
            await using (var desligada = RotinaDeArquivamento(api, disco, meioDia, log, null))
            {
                var worker = Assert.IsAssignableFrom<BackgroundService>(desligada.GetRequiredService<IHostedService>());
                await worker.StartAsync(CancellationToken.None);
                await worker.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(30));
            }

            Assert.Empty(await ArquivadosAsync(OrgA, UnitA));
            Assert.Empty(await ArquivadosAsync(OrgB, UnitB));

            // Inside the window, hot period of one month, on 15 March: January is due and February is not. The first write of organization A fails: B is archived anyway, and a later round archives A.
            var sete = new RelogioContado(new DateTimeOffset(2026, 3, 15, 7, 0, 0, TimeSpan.Zero));
            await using (var ligada = RotinaDeArquivamento(api, new CamadaQueFalhaUmaVez(disco, OrgA), sete, log, new ConfiguracaoDoArquivamento(tick, 6, 9)))
            {
                var worker = ligada.GetRequiredService<IHostedService>();
                await worker.StartAsync(CancellationToken.None);
                await AteAsync(async () => (await ArquivadosAsync(OrgA, UnitA)).Contains(("2026-01", "apagado")) && (await ArquivadosAsync(OrgB, UnitB)).Contains(("2026-01", "apagado")));
                await worker.StopAsync(CancellationToken.None);
            }

            Assert.Equal([("arquivamento.organizacao-falhou", OrgA, nameof(IOException))], log.Linhas.Select(l => (l.Evento, (Guid)l.Organizacao!, (string)l.Erro!)));
            Assert.Equal([("2026-01", "apagado")], await ArquivadosAsync(OrgA, UnitA));
            Assert.Equal([("2026-01", "apagado")], await ArquivadosAsync(OrgB, UnitB));
            Assert.Equal(new List<Guid> { c4, c5 }.Order().ToList(), (await QueryAsync(OrgA, UnitA, "SELECT id FROM comandas", r => r.GetGuid(0))).Order().ToList());
            Assert.Equal(0L, (await QueryAsync(OrgB, UnitB, "SELECT count(*) FROM comandas", r => r.GetInt64(0))).Single());
        }
        finally
        {
            if (Directory.Exists(pasta))
            {
                Directory.Delete(pasta, true);
            }
        }
    }
}
