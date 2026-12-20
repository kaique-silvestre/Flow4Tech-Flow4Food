using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Kernel;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Tests;

/// <summary>Runs only with MEDIR_IMPORTACAO=1: it measures time, so it needs a machine that is doing nothing else.</summary>
public sealed class MedirImportacaoFactAttribute : FactAttribute
{
    public MedirImportacaoFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("MEDIR_IMPORTACAO") != "1")
        {
            Skip = "set MEDIR_IMPORTACAO=1 to measure (see ImportacaoDeEstoqueEmLoteEndpointsTests)";
        }
    }
}

/// <summary>
/// F4-0268: a large stock sheet is written in sets and audited once, at the end. The suite guards it by the number of commands of the request; the time another audited write waits is measured on demand:
/// <c>MEDIR_IMPORTACAO=1 MEDIR_IMPORTACAO_OUT=/tmp/importacao.txt dotnet test backend/tests/Flow4Tech.Tests/Flow4Tech.Tests.csproj -c Release --filter "FullyQualifiedName~InsumosEndpointsTests.Medicao_da_importacao"</c>.
/// </summary>
public sealed partial class InsumosEndpointsTests
{
    [Fact]
    public async Task The_number_of_commands_of_an_import_does_not_grow_with_its_supplies_and_suppliers()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        _ = await ComandosDaImportacaoAsync(client, tokens.Dono, Planilha("Aquecimento", 2, 2, 2));

        var poucas = await ComandosDaImportacaoAsync(client, tokens.Dono, Planilha("Poucas", 3, 3, 0));
        var muitas = await ComandosDaImportacaoAsync(client, tokens.Dono, Planilha("Muitas", 60, 60, 0));
        Assert.Equal(poucas, muitas);

        // F4-0272: the stock events of the opening balances go in one command too.
        var comSaldo = await ComandosDaImportacaoAsync(client, tokens.Dono, Planilha("Saldos um", 3, 3, 3));
        var comSaldos = await ComandosDaImportacaoAsync(client, tokens.Dono, Planilha("Saldos dois", 60, 60, 60));
        Assert.Equal(comSaldo, comSaldos);
    }

    /// <summary>
    /// F4-0272: a sale of a supply of the sheet. While the import is still planning or waiting for the catalogue it holds no balance, so the sale goes through. From the lock of the balances on the sale waits,
    /// and what is left of the import then is a fixed number of commands, whatever the number of rows.
    /// </summary>
    [Fact]
    public async Task A_sale_of_an_imported_supply_waits_only_for_the_short_end_of_the_import()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var org = new OrganizationContext(OrgA, UnitA);
        var unidades = api.Services.GetRequiredService<IUnitOfWork>();
        var (pizza, agua, _) = await CardapioAsync(client, tokens.Dono);
        foreach (var (prefixo, quantos) in new[] { ("Antes", 60), ("Poucos", 3), ("Muitos", 60) })
        {
            Assert.Equal((HttpStatusCode.OK, null), await ImportarAsync(client, tokens.Dono, Planilha(prefixo, quantos, 0, 0)));
        }

        var insumos = (await ListAsync(client, tokens.Dono)).ToDictionary(i => i.Nome, i => i.Id);
        await GravarFichaAsync(client, HttpMethod.Put, $"{Fichas}/produtos/{pizza}", tokens.Dono, new { rendimento = 1m, versao = 0, itens = new[] { new { insumoId = insumos["Antes 1"], quantidade = 1m } } });
        await GravarFichaAsync(client, HttpMethod.Put, $"{Fichas}/produtos/{agua}", tokens.Dono, new { rendimento = 1m, versao = 0, itens = new[] { new { insumoId = insumos["Muitos 1"], quantidade = 1m } } });
        var comanda = await AbrirAsync(client, tokens.Dono, "Mesa 1");

        // Before the balances are locked: the import waits for another supply of the sheet, and the sale does not wait for the import.
        Task<List<string>>? importacao = null;
        await unidades.ExecuteAsync(org, async ct =>
        {
            Assert.Equal(1, await IntercalacaoDeTravas.ExecutarAsync(TenantUnitOfWork.Require(OrgA), "SELECT 1 FROM insumos WHERE nome = 'Antes 0' FOR UPDATE"));
            using (ExecutionContext.SuppressFlow())
            {
                importacao = Task.Run(() => ImportarContandoAsync(client, tokens.Dono, Planilha("Antes", 0, 0, 60)), ct);
            }

            await IntercalacaoDeTravas.EsperarBloqueadosAsync(_appConnection, 1);
            Task venda;
            using (ExecutionContext.SuppressFlow())
            {
                venda = Task.Run(() => LancadaAsync(client, tokens.Dono, comanda, new { produtoId = pizza, quantidade = 1 }), ct);
            }

            await venda.WaitAsync(TimeSpan.FromSeconds(20), ct);
            Assert.False(importacao.IsCompleted);
        });
        _ = await importacao!;
        Assert.Equal((5m, 1m, 4m), await SaldoAsync(client, tokens.Dono, insumos["Antes 1"]));

        // At its last step, the audit record, the import holds the balances: the sale waits, and both finish as soon as the import goes on.
        Task<RodadaLancada>? espera = null;
        await unidades.ExecuteAsync(org, async ct =>
        {
            Assert.Equal(1, await IntercalacaoDeTravas.ExecutarAsync(TenantUnitOfWork.Require(OrgA), $"SELECT pg_advisory_xact_lock(hashtextextended('auditoria:' || '{OrgA:D}', 0))"));
            using (ExecutionContext.SuppressFlow())
            {
                importacao = Task.Run(() => ImportarContandoAsync(client, tokens.Dono, Planilha("Muitos", 0, 0, 60)), ct);
            }

            await IntercalacaoDeTravas.EsperarBloqueadosAsync(_appConnection, 1);
            using (ExecutionContext.SuppressFlow())
            {
                espera = Task.Run(() => LancadaAsync(client, tokens.Dono, comanda, new { produtoId = agua, quantidade = 1 }), ct);
            }

            await IntercalacaoDeTravas.EsperarBloqueadosAsync(_appConnection, 2);
        });
        var muitos = DepoisDaTravaDosSaldos(await importacao!);
        _ = await espera!;
        Assert.Equal((5m, 1m, 4m), await SaldoAsync(client, tokens.Dono, insumos["Muitos 1"]));

        var poucos = DepoisDaTravaDosSaldos(await ImportarContandoAsync(client, tokens.Dono, Planilha("Poucos", 0, 0, 3)));
        Assert.Equal(poucos, muitos);
        Assert.InRange(muitos, 1, 15);

        static int DepoisDaTravaDosSaldos(List<string> comandos)
        {
            var trava = comandos.FindIndex(c => c.Contains("FOR UPDATE OF s", StringComparison.Ordinal));
            Assert.True(trava >= 0, "the import never locked the balances");
            return comandos.Count - trava;
        }
    }

    [Fact]
    public async Task The_audit_of_an_import_says_exactly_what_it_created()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);

        using var resposta = await SendAsync(client, HttpMethod.Post, ImportacaoRota, tokens.Dono, Arquivo(PlanilhaDeEstoque));
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);

        var texto = Assert.Single(await QueryAsync("SELECT depois::text FROM auditoria_registros WHERE acao = 'estoque:importar'", r => r.GetString(0)));
        using var auditoria = JsonDocument.Parse(texto);
        var insumos = auditoria.RootElement.GetProperty("insumos").EnumerateArray().Select(i => (i.GetProperty("id").GetGuid(), i.GetProperty("nome").GetString()!, i.GetProperty("categoria").GetString()!, i.GetProperty("unidadeBase").GetString()!)).ToHashSet();
        Assert.Equal((await QueryAsync("SELECT id, nome, categoria, unidade_base FROM insumos", r => (r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetString(3)))).ToHashSet(), insumos);
        var fornecedor = Assert.Single(auditoria.RootElement.GetProperty("fornecedores").EnumerateArray());
        Assert.Equal((await QueryAsync("SELECT id FROM fornecedores", r => r.GetGuid(0))).Single(), fornecedor.GetProperty("id").GetGuid());
        Assert.Equal(("Boa Safra", "11222333000181", true), (fornecedor.GetProperty("nome").GetString(), fornecedor.GetProperty("cnpj").GetString(), fornecedor.GetProperty("temContato").GetBoolean()));
        // The contact of a person never goes to the trail.
        Assert.DoesNotContain("Rui", texto, StringComparison.Ordinal);
    }

    [MedirImportacaoFact]
    public async Task Medicao_da_importacao()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        _ = await ComandosDaImportacaoAsync(client, tokens.Dono, Planilha("Aquecimento", 2, 2, 2));
        var relatorio = new StringBuilder();

        var soInsumos = await MedirAsync("2000 new supplies", Planilha("Grande", 2000, 0, 0));
        _ = await MedirAsync("1000 new supplies with their opening balance", Planilha("Com saldo", 1000, 0, 1000));
        _ = await MedirAsync("opening balance of 2000 existing supplies", CabecalhoDoEstoque + "\r\n" + string.Concat(Enumerable.Range(0, 2000).Select(i => $"saldo;Grande {i};;;;;;;;5;;10,00\r\n")));

        // F4-0272: the sale of one supply of the sheet, over and over, while the opening balances of all of them are imported.
        Assert.Equal((HttpStatusCode.OK, null), await ImportarAsync(client, tokens.Dono, Planilha("Vendido", 2000, 0, 0)));
        var (pizza, _, _) = await CardapioAsync(client, tokens.Dono);
        var vendido = (await ListAsync(client, tokens.Dono)).Single(i => i.Nome == "Vendido 1000").Id;
        await GravarFichaAsync(client, HttpMethod.Put, $"{Fichas}/produtos/{pizza}", tokens.Dono, new { rendimento = 1m, versao = 0, itens = new[] { new { insumoId = vendido, quantidade = 1m } } });
        var venda = await MedirAsync("opening balance of 2000 existing supplies, against a sale of one of them", Planilha("Vendido", 0, 0, 2000), VenderAsync);

        if (Environment.GetEnvironmentVariable("MEDIR_IMPORTACAO_OUT") is { Length: > 0 } saida)
        {
            await File.AppendAllTextAsync(saida, relatorio.ToString());
        }

        Console.WriteLine(relatorio);
        Assert.True(soInsumos < TimeSpan.FromSeconds(1) && venda < TimeSpan.FromSeconds(1), relatorio.ToString());

        async Task<TimeSpan> CriarInsumoAsync()
        {
            var inicio = Stopwatch.GetTimestamp();
            _ = await CreateAsync(client, tokens.Estoquista, Novo($"Outro {Guid.NewGuid():N}"));
            return Stopwatch.GetElapsedTime(inicio);
        }

        async Task<TimeSpan> VenderAsync()
        {
            var comanda = await AbrirAsync(client, tokens.Dono, $"Mesa {Guid.NewGuid():N}"[..20]);
            var versao = await VersaoAsync(client, tokens.Dono, comanda);
            var inicio = Stopwatch.GetTimestamp();
            using var resposta = await RodadaAsync(client, tokens.Dono, comanda, versao, new { produtoId = pizza, quantidade = 1 });
            Assert.Equal(HttpStatusCode.Created, resposta.StatusCode);
            return Stopwatch.GetElapsedTime(inicio);
        }

        // Another person keeps writing (by default creating supplies, each one audited) while the sheet is imported; the answer is the longest wait.
        async Task<TimeSpan> MedirAsync(string nome, string planilha, Func<Task<TimeSpan>>? escrever = null)
        {
            using var fim = new CancellationTokenSource();
            var esperas = new List<TimeSpan>();
            var outro = Task.Run(async () =>
            {
                while (!fim.IsCancellationRequested)
                {
                    esperas.Add(await (escrever ?? CriarInsumoAsync)());
                }
            });
            await Task.Delay(500);
            var antes = Stopwatch.GetTimestamp();
            Assert.Equal((HttpStatusCode.OK, null), await ImportarAsync(client, tokens.Dono, planilha));
            var total = Stopwatch.GetElapsedTime(antes);
            await fim.CancelAsync();
            await outro;
            relatorio.AppendLine(CultureInfo.InvariantCulture, $"{nome}: import {total.TotalMilliseconds:F0} ms; other writes {esperas.Count}, median {esperas.Order().ElementAt(esperas.Count / 2).TotalMilliseconds:F0} ms, longest {esperas.Max().TotalMilliseconds:F0} ms");
            return esperas.Max();
        }
    }

    private static string Planilha(string prefixo, int insumos, int fornecedores, int saldos) =>
        CabecalhoDoEstoque + "\r\n"
        + string.Concat(Enumerable.Range(0, insumos).Select(i => $"insumo;{prefixo} {i};Mercearia;un;;;;;;;;\r\n"))
        + string.Concat(Enumerable.Range(0, fornecedores).Select(i => $"fornecedor;{prefixo} {i};;;;;Rui;;;;;\r\n"))
        + string.Concat(Enumerable.Range(0, saldos).Select(i => $"saldo;{prefixo} {i};;;;;;;;5;;10,00\r\n"));

    /// <summary>Imports and returns how many database commands the request ran, told apart from everything else in the process by its trace id.</summary>
    private static async Task<int> ComandosDaImportacaoAsync(HttpClient client, string token, string planilha) => (await ImportarContandoAsync(client, token, planilha)).Count;

    private static async Task<List<string>> ImportarContandoAsync(HttpClient client, string token, string planilha)
    {
        var trace = ActivityTraceId.CreateRandom();
        using var contador = new ContadorDeComandos(trace);
        using var pedido = new HttpRequestMessage(HttpMethod.Post, new Uri(ImportacaoRota, UriKind.Relative)) { Content = JsonContent.Create(Arquivo(planilha)) };
        pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        pedido.Headers.Add("traceparent", $"00-{trace}-{ActivitySpanId.CreateRandom()}-01");
        using var resposta = await client.SendAsync(pedido);
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        var comandos = contador.Comandos.ToList();
        Assert.True(comandos.Count > 0, "no command was seen: the trace id did not reach the request");
        return comandos;
    }

    private sealed class ContadorDeComandos : IObserver<DiagnosticListener>, IObserver<KeyValuePair<string, object?>>, IDisposable
    {
        private readonly ActivityTraceId _trace;
        private readonly ConcurrentBag<IDisposable> _assinaturas = [];

        public ContadorDeComandos(ActivityTraceId trace)
        {
            _trace = trace;
            _assinaturas.Add(DiagnosticListener.AllListeners.Subscribe(this));
        }

        public ConcurrentQueue<string> Comandos { get; } = [];

        public void OnNext(DiagnosticListener value)
        {
            if (value.Name == "Microsoft.EntityFrameworkCore")
            {
                _assinaturas.Add(value.Subscribe(this));
            }
        }

        public void OnNext(KeyValuePair<string, object?> value)
        {
            if (value.Value is CommandExecutedEventData executado && Activity.Current?.TraceId == _trace)
            {
                Comandos.Enqueue(executado.Command.CommandText);
            }
        }

        public void OnCompleted()
        {
        }

        public void OnError(Exception error)
        {
        }

        public void Dispose()
        {
            foreach (var assinatura in _assinaturas)
            {
                assinatura.Dispose();
            }
        }
    }
}
