using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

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

        // An opening balance costs one command: its stock event.
        var comSaldo = await ComandosDaImportacaoAsync(client, tokens.Dono, Planilha("Saldos um", 3, 3, 3));
        var comSaldos = await ComandosDaImportacaoAsync(client, tokens.Dono, Planilha("Saldos dois", 60, 60, 60));
        Assert.Equal(57, comSaldos - comSaldo);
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

        if (Environment.GetEnvironmentVariable("MEDIR_IMPORTACAO_OUT") is { Length: > 0 } saida)
        {
            await File.AppendAllTextAsync(saida, relatorio.ToString());
        }

        Console.WriteLine(relatorio);
        Assert.True(soInsumos < TimeSpan.FromSeconds(1), relatorio.ToString());

        // Another person keeps creating supplies, each one audited, while the sheet is imported; the answer is the longest of them.
        async Task<TimeSpan> MedirAsync(string nome, string planilha)
        {
            using var fim = new CancellationTokenSource();
            var esperas = new List<TimeSpan>();
            var outro = Task.Run(async () =>
            {
                while (!fim.IsCancellationRequested)
                {
                    var inicio = Stopwatch.GetTimestamp();
                    _ = await CreateAsync(client, tokens.Estoquista, Novo($"Outro {Guid.NewGuid():N}"));
                    esperas.Add(Stopwatch.GetElapsedTime(inicio));
                }
            });
            await Task.Delay(500);
            var antes = Stopwatch.GetTimestamp();
            Assert.Equal((HttpStatusCode.OK, null), await ImportarAsync(client, tokens.Dono, planilha));
            var total = Stopwatch.GetElapsedTime(antes);
            await fim.CancelAsync();
            await outro;
            relatorio.AppendLine(CultureInfo.InvariantCulture, $"{nome}: import {total.TotalMilliseconds:F0} ms; other audited writes {esperas.Count}, median {esperas.Order().ElementAt(esperas.Count / 2).TotalMilliseconds:F0} ms, longest {esperas.Max().TotalMilliseconds:F0} ms");
            return esperas.Max();
        }
    }

    private static string Planilha(string prefixo, int insumos, int fornecedores, int saldos) =>
        CabecalhoDoEstoque + "\r\n"
        + string.Concat(Enumerable.Range(0, insumos).Select(i => $"insumo;{prefixo} {i};Mercearia;un;;;;;;;;\r\n"))
        + string.Concat(Enumerable.Range(0, fornecedores).Select(i => $"fornecedor;{prefixo} {i};;;;;Rui;;;;;\r\n"))
        + string.Concat(Enumerable.Range(0, saldos).Select(i => $"saldo;{prefixo} {i};;;;;;;;5;;10,00\r\n"));

    /// <summary>Imports and returns how many database commands the request ran, told apart from everything else in the process by its trace id.</summary>
    private static async Task<int> ComandosDaImportacaoAsync(HttpClient client, string token, string planilha)
    {
        var trace = ActivityTraceId.CreateRandom();
        using var contador = new ContadorDeComandos(trace);
        using var pedido = new HttpRequestMessage(HttpMethod.Post, new Uri(ImportacaoRota, UriKind.Relative)) { Content = JsonContent.Create(Arquivo(planilha)) };
        pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        pedido.Headers.Add("traceparent", $"00-{trace}-{ActivitySpanId.CreateRandom()}-01");
        using var resposta = await client.SendAsync(pedido);
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        Assert.True(contador.Total > 0, "no command was seen: the trace id did not reach the request");
        return contador.Total;
    }

    private sealed class ContadorDeComandos : IObserver<DiagnosticListener>, IObserver<KeyValuePair<string, object?>>, IDisposable
    {
        private readonly ActivityTraceId _trace;
        private readonly ConcurrentBag<IDisposable> _assinaturas = [];
        private int _total;

        public ContadorDeComandos(ActivityTraceId trace)
        {
            _trace = trace;
            _assinaturas.Add(DiagnosticListener.AllListeners.Subscribe(this));
        }

        public int Total => _total;

        public void OnNext(DiagnosticListener value)
        {
            if (value.Name == "Microsoft.EntityFrameworkCore")
            {
                _assinaturas.Add(value.Subscribe(this));
            }
        }

        public void OnNext(KeyValuePair<string, object?> value)
        {
            if (value.Key == "Microsoft.EntityFrameworkCore.Database.Command.CommandExecuted" && Activity.Current?.TraceId == _trace)
            {
                Interlocked.Increment(ref _total);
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
