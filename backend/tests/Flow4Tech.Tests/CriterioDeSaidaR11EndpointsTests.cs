using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Flow4Tech.Api;
using Flow4Tech.Assistente.Infrastructure;
using Flow4Tech.Identidade.Application;
using Flow4Tech.Infrastructure.Archive;
using Flow4Tech.Infrastructure.ColdStorage;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Notificacoes.Application;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0380, exit criterion of phase 8 (R11): what only shows when the tickets of the slice run together. The house lives November of 2026 on a clock of its own, through the real routes: an order to the supplier every
/// Monday (the third and the fourth dearer), a common night every Tuesday, a show every Friday with a fee that becomes a bill, a budget and a question to the assistant every week. What the system says at the end is
/// checked against a notebook kept apart, which does its own sums.
/// </summary>
public sealed partial class InsumosEndpointsTests
{
    private const long R11Pizza = 3_000;
    private const long R11Couvert = 1_000;
    private const long R11Cache = 30_000;
    private const long R11Aluguel = 250_000;
    private const long R11TetoDeTerceiros = 130_000;
    private const int R11GramasPorPizza = 200;
    private const int R11GramasPorPedido = 10_000;

    private static readonly DateOnly R11PrimeiraSegunda = new(2026, 11, 2);
    private static readonly DateOnly R11PrimeiroShow = new(2026, 11, 6);

    /// <summary>What each weekly order costs, for the same 10 kg: 4 cents a gram twice, then 6 (50% over the average) and 7.50. With 25 pizzas a week the average cost is a whole number of cents: 4, 4, 5 and 6 a gram.</summary>
    private static readonly long[] R11Pedidos = [40_000, 40_000, 60_000, 75_000];

    private static readonly string[] R11Novembro = ["2026-11"];

    private sealed record R11Id(Guid Id);

    private sealed record R11Custo(Guid Id, bool ContaGerada);

    private sealed record R11Dinheiro(List<R11Custo> Custos);

    private sealed record R11Vendas(long ConsumoCentavos, long CouvertCentavos, long CustoDoVendidoCentavos);

    private sealed record R11Resultado(string Estado, long? ResultadoCentavos, R11Vendas? Vendas);

    private sealed record R11Evento(DateOnly Dia, long VendasCentavos, long ResultadoCentavos);

    private sealed record R11Ranking(List<R11Evento> Eventos);

    private sealed record R11Consumo(int Mensagens, long Tokens, string Situacao);

    /// <summary>The time of the house: every step of the month sets it.</summary>
    private sealed class R11Relogio : IClock
    {
        public DateTimeOffset UtcNow { get; set; } = R11Hora(new DateOnly(2026, 11, 1), 9);
    }

    /// <summary>The same month in a notebook: the stock at its average cost, what each night sold and cost, and what was spent.</summary>
    private sealed class R11Caderno
    {
        private decimal _gramas;
        private decimal _valor;

        public long Receita { get; private set; }

        public long CustoDoVendido { get; private set; }

        public long Tokens { get; set; }

        public long CustoDaPizza => (long)(_valor / _gramas * R11GramasPorPizza);

        public Dictionary<DateOnly, (long Consumo, long Couvert, long Custo)> Shows { get; } = [];

        public void Comprar(long valor)
        {
            _gramas += R11GramasPorPedido;
            _valor += valor;
        }

        public (long Consumo, long Couvert, long Custo) Vender(int pizzas, int couverts)
        {
            var custo = pizzas * CustoDaPizza;
            _gramas -= pizzas * R11GramasPorPizza;
            _valor -= custo;
            Receita += (pizzas * R11Pizza) + (couverts * R11Couvert);
            CustoDoVendido += custo;
            return (pizzas * R11Pizza, couverts * R11Couvert, custo);
        }
    }

    private sealed record R11Mes(Guid Pizza, Guid Show, Guid Aluguel, Guid Terceiros, R11Caderno Caderno);

    /// <summary>An hour of the wall of the unit (America/Sao_Paulo, UTC-3).</summary>
    private static DateTimeOffset R11Hora(DateOnly dia, int hora) => new DateTimeOffset(dia.ToDateTime(new TimeOnly(hora, 0)), TimeSpan.FromHours(-3)).ToUniversalTime();

    private static string R11Financeiro(Guid show, string passo = "", DateOnly? data = null) => $"/calendario/itens/{show:D}/financeiro{passo}" + (data is { } d ? $"?data={d:yyyy-MM-dd}" : "");

    private Api R11Host(R11Relogio relogio, ProvedorSimulado provedor) => new(_appConnection, servicos: services =>
    {
        services.RemoveAll<IClock>();
        services.AddSingleton<IClock>(relogio);
        services.RemoveAll<TransporteDosProvedores>();
        services.AddSingleton(_ => new TransporteDosProvedores(new AssistenteEndpointsTests.Repasse(provedor)));
    });

    /// <summary>The owner comes in again: a session does not last from one day of the month to the other.</summary>
    private static async Task<string> R11EntrarAsync(Api api, R11Relogio relogio, DateOnly dia, int hora)
    {
        relogio.UtcNow = R11Hora(dia, hora);
        return (await api.Services.GetRequiredService<Sessoes>().IniciarAsync(DonoA, OrgA, 1, false, new ClienteDaSessao("127.0.0.1", "testes"))).AccessToken;
    }

    private static async Task R11EntregarAsync(Api api)
    {
        while (await EntregarEventosAsync(api) > 0)
        {
        }
    }

    private static async Task R11SemRespostaAsync(HttpClient client, HttpMethod metodo, string rota, string token, object corpo)
    {
        using var response = await SendAsync(client, metodo, rota, token, corpo);
        Assert.True(response.IsSuccessStatusCode, $"{rota}: {response.StatusCode} {await response.Content.ReadAsStringAsync()}");
    }

    private static async Task R11VenderAsync(HttpClient client, string token, string nome, params (Guid Produto, int Quantidade)[] itens)
    {
        var comanda = await AbrirAsync(client, token, nome);
        _ = await LancadaAsync(client, token, comanda, [.. itens.Select(i => (object)new { produtoId = i.Produto, quantidade = i.Quantidade })]);
        var conta = await ContaAsync(client, token, comanda);
        await OkAsync(client, $"/comandas/{comanda}/pagamentos", token, new { pagamentoId = Guid.NewGuid().ToString("D"), recebidoCentavos = conta.SaldoCentavos, versao = conta.Versao });
        await OkAsync(client, $"/comandas/{comanda}/fechar", token, new { versao = await VersaoAsync(client, token, comanda) });
    }

    private static async Task R11PerguntarAsync(HttpClient client, string token, string texto)
    {
        using var response = await SendAsync(client, HttpMethod.Post, "/assistente/conversas", token, new { texto });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("event: fim", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    private static async Task<R11Mes> R11ViverOMesAsync(Api api, HttpClient client, R11Relogio relogio, ProvedorSimulado provedor)
    {
        var token = await R11EntrarAsync(api, relogio, new DateOnly(2026, 11, 1), 9);
        var categoria = await GravarFichaAsync(client, HttpMethod.Post, "/cardapio/categorias", token, new { nome = "Pratos" });
        var pizza = await GravarFichaAsync(client, HttpMethod.Post, "/cardapio/produtos", token, new { codigo = "10", nome = "Pizza", precoCentavos = R11Pizza, categoriaId = categoria });
        var couvert = await GravarFichaAsync(client, HttpMethod.Post, "/cardapio/produtos", token, new { codigo = "90", nome = "Couvert", precoCentavos = R11Couvert, categoriaId = categoria });
        var queijo = await CreateAsync(client, token, new { nome = "Queijo", categoria = "X", unidadeBase = "g" });
        _ = await GravarFichaAsync(client, HttpMethod.Put, $"{Fichas}/produtos/{pizza}", token, new { rendimento = 1m, versao = 0, itens = new[] { new { insumoId = queijo.Id, quantidade = (decimal)R11GramasPorPizza } } });
        await DefinirAlvoAsync(client, token, $"produtos/{pizza}", 65);
        var laticinio = await FornecedorAsync(client, token, new { nome = "Laticínio da Serra", insumoIds = new[] { queijo.Id } });
        await OkAsync(client, "/caixa/turnos", token, new { fundoCentavos = 0 });

        // The month as the owner plans it: the ceilings, the rent and a show every Friday with the fee of the band.
        var (aluguel, terceiros) = (await CategoriaAsync(client, token, "Aluguel"), await CategoriaAsync(client, token, "Terceiros"));
        Assert.Equal(HttpStatusCode.NoContent, await DefinirOrcamentoAsync(client, token, "2026-11-01", (aluguel, R11Aluguel * 2), (terceiros, R11TetoDeTerceiros)));
        _ = await CriarContaAsync(client, token, new { descricao = "Aluguel de novembro", categoriaId = aluguel, valorCentavos = R11Aluguel, venceEm = "2026-11-10" });
        Guid show;
        using (var criado = await SendAsync(client, HttpMethod.Post, "/calendario/itens", token, new { tipo = "evento", titulo = "Pagode", data = R11PrimeiroShow, horaInicio = "20:00", horaFim = "02:00", recorrencia = new { frequencia = "semanal", intervalo = 1 } }))
        {
            Assert.Equal(HttpStatusCode.Created, criado.StatusCode);
            show = (await criado.Content.ReadFromJsonAsync<R11Id>())!.Id;
        }

        await R11SemRespostaAsync(client, HttpMethod.Put, R11Financeiro(show), token, new { tipo = "Pagode", produtoId = couvert, custos = new[] { new { descricao = "Cachê", previstoCentavos = R11Cache } } });
        var cache = Assert.Single((await LerAsync<R11Dinheiro>(client, R11Financeiro(show, data: R11PrimeiroShow), token)).Custos).Id;
        await R11SemRespostaAsync(client, HttpMethod.Put, "/assistente/chave", token, new { camada = "organizacao", provedor = "anthropic", chave = "chave-de-mentira-para-teste-AbCdEf-1234", modelo = ProvedorSimulado.Haiku, avisoVersao = Flow4Tech.Assistente.Domain.AvisoDeEnvio.Versao });

        var caderno = new R11Caderno();
        for (var semana = 0; semana < R11Pedidos.Length; semana++)
        {
            // Monday: the order goes to the supplier and arrives in the afternoon.
            var segunda = R11PrimeiraSegunda.AddDays(7 * semana);
            token = await R11EntrarAsync(api, relogio, segunda, 10);
            var pedido = await EnviarAsync(client, token, await PedirAsync(client, token, new { fornecedorId = laticinio.Id, chave = Guid.NewGuid(), itens = new[] { ItemPedido(queijo.Id, R11GramasPorPedido, null, R11Pedidos[semana]) } }));
            token = await R11EntrarAsync(api, relogio, segunda, 16);
            Assert.Equal("recebida", (await AcaoAsync(client, token, Recebimentos(pedido.Id), new { chave = Guid.NewGuid(), versao = pedido.Versao, itens = new[] { new { linha = 1, quantidade = (decimal)R11GramasPorPedido } } })).Situacao);
            caderno.Comprar(R11Pedidos[semana]);
            await R11EntregarAsync(api);

            token = await R11EntrarAsync(api, relogio, segunda.AddDays(1), 21);
            await R11VenderAsync(client, token, "Mesa da terça", (pizza, 5));
            _ = caderno.Vender(5, 0);
            await R11EntregarAsync(api);

            // Friday: the show, its bill, and a comanda from before it, which is of the house and not of the event.
            var sexta = segunda.AddDays(4);
            token = await R11EntrarAsync(api, relogio, sexta, 18);
            await R11SemRespostaAsync(client, HttpMethod.Post, R11Financeiro(show, "/contas"), token, new { data = sexta, custoId = cache, valorCentavos = R11Cache, venceEm = sexta, categoriaId = terceiros });
            await R11VenderAsync(client, token, "Antes do show", (pizza, 2));
            _ = caderno.Vender(2, 0);
            token = await R11EntrarAsync(api, relogio, sexta, 22);
            await R11VenderAsync(client, token, "Mesa do show", (pizza, 12), (couvert, 15 + semana));
            await R11VenderAsync(client, token, "Balcão do show", (pizza, 6), (couvert, 5));
            caderno.Shows[sexta] = caderno.Vender(18, 20 + semana);
            await R11EntregarAsync(api);

            // Saturday: the owner asks the assistant how it went.
            token = await R11EntrarAsync(api, relogio, sexta.AddDays(1), 11);
            var (entrada, saida) = (10_000L + semana, 200L * (semana + 1));
            provedor.Roteiro = r => Task.FromResult<HttpResponseMessage?>(r.Method == HttpMethod.Post ? AssistenteEndpointsTests.Sse(AssistenteEndpointsTests.ComUso(entrada, saida)) : null);
            await R11PerguntarAsync(client, token, "como foi a semana?");
            caderno.Tokens += entrada + saida;
        }

        return new R11Mes(pizza, show, aluguel, terceiros, caderno);
    }

    [Fact]
    public async Task R11_One_month_of_purchases_shows_budget_and_assistant_closes_with_the_figures_of_a_notebook_kept_apart()
    {
        var relogio = new R11Relogio();
        using var provedor = new ProvedorSimulado();
        await using var api = R11Host(relogio, provedor);
        using var client = api.CreateClient();
        _ = await SeedAsync(api);
        var mes = await R11ViverOMesAsync(api, client, relogio, provedor);
        var caderno = mes.Caderno;
        var token = await R11EntrarAsync(api, relogio, new DateOnly(2026, 11, 30), 12);
        const string Novembro = "de=2026-11-01&ate=2026-11-30";

        // The purchases: what rose is the last order over the average of the three before it (60 cents a gram over 46.67).
        var aumento = Assert.Single((await PrecoLidoAsync<AumentosNaTela>(client, Aumentos, token)).Itens);
        Assert.Equal(("Queijo", "Laticínio da Serra", 60.7m), (aumento.Insumo, aumento.Fornecedor, aumento.VariacaoPercentual));

        // The margin of today, with the average cost of the notebook, and the notice that it fell under the target.
        var pizza = (await MargensAsync(client, token)).Produtos.Single(p => p.ProdutoId == mes.Pizza);
        Assert.Equal((1_200L, (long?)caderno.CustoDaPizza, "abaixo"), (caderno.CustoDaPizza, pizza.CustoCentavos, pizza.Situacao));
        Assert.Equal(Math.Round((R11Pizza - caderno.CustoDaPizza) * 100m / R11Pizza, 1), pizza.MargemPercentual);
        Assert.Contains("Pizza", Assert.Single(await AvisosDeLucroAsync(client, token)).Texto, StringComparison.Ordinal);

        // Each show: what was sold in its hours, less what that cost and the fee. The comanda of 18:00 is not in it.
        foreach (var (dia, s) in caderno.Shows)
        {
            var lido = await LerAsync<R11Resultado>(client, R11Financeiro(mes.Show, "/resultado", dia), token);
            Assert.Equal(("fechado", s.Consumo + s.Couvert - s.Custo - R11Cache), (lido.Estado, lido.ResultadoCentavos!.Value));
            Assert.Equal(new R11Vendas(s.Consumo, s.Couvert, s.Custo), lido.Vendas);
        }

        var ranking = await LerAsync<R11Ranking>(client, $"/relatorios/eventos?{Novembro}", token);
        Assert.Equal(
            caderno.Shows.Select(s => new R11Evento(s.Key, s.Value.Consumo + s.Value.Couvert, s.Value.Consumo + s.Value.Couvert - s.Value.Custo - R11Cache)),
            ranking.Eventos.OrderBy(e => e.Dia));

        // The month: the income statement, the cost report and the budget say the same. The gross revenue of the statement carries the 10% of service; the report of what was sold does not.
        var dre = (await RcmAsync<DreCompleto>(client, token, $"{Dre}?{Novembro}&regime=competencia")).Atual.Plano;
        var cmv = await RcmAsync<PcCmv>(client, token, $"/relatorios/cmv-por-produto?{Novembro}");
        var gasto = R11Aluguel + (R11Cache * R11Pedidos.Length);
        Assert.Equal((caderno.Receita * 11 / 10, (long?)caderno.CustoDoVendido, gasto), (dre.ReceitaBrutaCentavos, dre.CmvCentavos, dre.DespesasCentavos));
        Assert.Equal((caderno.Receita, (long?)caderno.CustoDoVendido), (cmv.ReceitaCentavos, cmv.CustoCentavos));
        var orcamento = await OrcamentoAsync(client, token, "2026-11-01");
        Assert.Equal((gasto, R11Aluguel, R11Cache * 4, 92), (orcamento.GastoCentavos, orcamento.De(mes.Aluguel).GastoCentavos, orcamento.De(mes.Terceiros).GastoCentavos, orcamento.De(mes.Terceiros).Percentual!.Value));
        Assert.Equal(PertoDoLimite, Assert.Single(await AvisosDoOrcamentoAsync(client, token)).Tipo);

        // The assistant: one question a week, and the tokens the provider said it used.
        Assert.Equal(new R11Consumo(4, caderno.Tokens, "livre"), await LerAsync<R11Consumo>(client, "/assistente/consumo", token));
    }

    [Fact]
    public async Task R11_The_month_of_the_shows_is_archived_and_restored_and_its_results_never_change()
    {
        var pasta = Path.Combine(Path.GetTempPath(), "r11-" + Guid.NewGuid().ToString("N"));
        var relogio = new R11Relogio();
        using var provedor = new ProvedorSimulado();
        try
        {
            await using var api = R11Host(relogio, provedor);
            using var client = api.CreateClient();
            _ = await SeedAsync(api);
            var mes = await R11ViverOMesAsync(api, client, relogio, provedor);
            var depois = new DateOnly(2027, 12, 1);
            var token = await R11EntrarAsync(api, relogio, depois, 12);

            // Nobody opened a result before the month goes.
            Assert.Equal(0, await ContarLinhasAsync("relatorio_vendas_janela"));
            var comandas = await R11ComandasAsync();
            Assert.Equal(16, comandas.Count);
            var camada = new CamadaFria(new ArmazenamentoFrioEmDisco(pasta), [.. Enumerable.Range(1, 32).Select(i => (byte)i)]);
            var (trabalho, trilha) = (api.Services.GetRequiredService<IUnitOfWork>(), api.Services.GetRequiredService<IAuditLog>());
            var arquivador = new ArquivamentoMensal(trabalho, camada, ActivatorUtilities.CreateInstance<GarantidorDeAgregadosDoMes>(api.Services), trilha, relogio, true);
            Assert.Equal(ResultadoDoArquivamento.Apagado, await arquivador.ArquivarMesAsync(UnidadeA, new DateOnly(2026, 11, 1)));
            Assert.Empty(await R11ComandasAsync());
            await ConferirAsync();

            await R11SemRespostaAsync(client, HttpMethod.Post, "/dados/arquivos/restauracoes", token, new { meses = R11Novembro });
            await new RestauracaoDeArquivo(trabalho, camada, trilha, new AvisoDeRestauracaoNoCentro(api.Services.GetRequiredService<IAvisos>()), relogio, RestauracaoDeArquivo.PrazoPadrao).ProcessarAsync(UnidadeA);
            Assert.Equal(comandas, await R11ComandasAsync());
            await ConferirAsync();

            async Task ConferirAsync()
            {
                foreach (var (dia, s) in mes.Caderno.Shows)
                {
                    var lido = await LerAsync<R11Resultado>(client, R11Financeiro(mes.Show, "/resultado", dia), token);
                    Assert.Equal(("fechado", s.Consumo + s.Couvert - s.Custo - R11Cache), (lido.Estado, lido.ResultadoCentavos!.Value));
                }

                var orcamento = await OrcamentoAsync(client, token, "2026-11-01");
                Assert.Equal(R11Cache * 4, orcamento.De(mes.Terceiros).GastoCentavos);
                var cmv = await RcmAsync<PcCmv>(client, token, "/relatorios/cmv-por-produto?de=2026-11-01&ate=2026-11-30");
                Assert.Equal((mes.Caderno.Receita, (long?)mes.Caderno.CustoDoVendido), (cmv.ReceitaCentavos, cmv.CustoCentavos));
            }
        }
        finally
        {
            if (Directory.Exists(pasta))
            {
                Directory.Delete(pasta, true);
            }
        }
    }

    /// <summary>Every row of the comandas of the month and of their items, as the database writes it.</summary>
    private async Task<List<string>> R11ComandasAsync() =>
        [.. await QueryAsync("SELECT to_jsonb(c)::text || coalesce((SELECT jsonb_agg(to_jsonb(i) ORDER BY i.id)::text FROM itens_comanda i WHERE i.comanda_id = c.id), '') FROM comandas c ORDER BY c.id", r => r.GetString(0))];
}
