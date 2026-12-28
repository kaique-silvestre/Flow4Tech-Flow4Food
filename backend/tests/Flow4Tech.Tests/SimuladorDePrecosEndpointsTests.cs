using System.Net;
using System.Net.Http.Json;
using Flow4Tech.Identidade.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Authorization;
using Flow4Tech.Permissoes.Application;
using Flow4Tech.Permissoes.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Tests;

/// <summary>F4-0358: the price simulator through the real route, with sales that came from the events (real PostgreSQL, RLS, outbox worker).</summary>
public sealed partial class InsumosEndpointsTests
{
    private const string Simulacao = "/cardapio/margem/simulacao";

    private sealed record SimResultado(long ReceitaCentavos, long CustoCentavos, long LucroCentavos, long? CmvPontosBase);

    private sealed record SimEfeito(long Quantidade, SimResultado Antes, SimResultado Depois, decimal? QuedaMaximaPercentual);

    private sealed record SimProduto(Guid ProdutoId, string Nome, int AlvoPercentual, long PrecoAntesCentavos, long PrecoDepoisCentavos, long? CustoCentavos, decimal? MargemAntesPercentual, decimal? MargemDepoisPercentual, long Quantidade, SimEfeito? Efeito);

    private sealed record SimLida(DateOnly De, DateOnly Ate, string Terminacao, string TerminacaoDaCasa, List<SimProduto> Produtos, SimEfeito? Total);

    private static async Task<SimLida> SimularAsync(HttpClient client, string token, object corpo)
    {
        using var r = await SendAsync(client, HttpMethod.Post, Simulacao, token, corpo);
        Assert.True(r.StatusCode == HttpStatusCode.OK, $"{r.StatusCode}: {await r.Content.ReadAsStringAsync()}");
        return (await r.Content.ReadFromJsonAsync<SimLida>())!;
    }

    [Fact]
    public async Task The_simulator_reaches_the_target_with_the_ending_and_measures_it_on_what_was_sold_at_its_price()
    {
        await using var api = new Api(_appConnection, "1");
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        // Pizza: 30,00, costs 15,00. Water: 5,00, without a recipe.
        var (pizza, agua, pratos, _, queijo) = await PizzaAsync(client, t.Dono);
        // Enough of both items for every pizza below, at the same average cost.
        var massa = (await QueryAsync("SELECT id FROM insumos WHERE nome = 'Massa'", r => r.GetGuid(0))).Single();
        await EntrarAsync(client, t.Dono, massa, new { quantidade = 9000m, valorTotalCentavos = 9000, motivo = "Doação", chave = Guid.NewGuid() });
        await EntrarAsync(client, t.Dono, queijo, new { quantidade = 9000m, valorTotalCentavos = 45_000, motivo = "Doação", chave = Guid.NewGuid() });
        await DefinirAlvoAsync(client, t.Dono, $"produtos/{pizza}", 60);
        var alvo = new { produtoIds = new[] { pizza }, modo = "alvo" };

        // Nothing sold yet: price and margin only.
        var semVenda = await SimularAsync(client, t.Dono, alvo);
        Assert.Equal(new SimProduto(pizza, "Pizza", 60, 3000, 3790, 1500, 50.0m, 60.4m, 0, null), Assert.Single(semVenda.Produtos));
        Assert.Equal(("90", "90", (SimEfeito?)null, 29), (semVenda.Terminacao, semVenda.TerminacaoDaCasa, semVenda.Total, semVenda.Ate.DayNumber - semVenda.De.DayNumber));

        // Two pizzas and a water charged; one pizza as a courtesy and, on another comanda, one as a gift.
        await OkAsync(client, "/caixa/turnos", t.Dono, new { fundoCentavos = 0 });
        foreach (var (mesa, tipo) in new[] { ("Mesa 1", "cortesia"), ("Mesa 2", "brinde") })
        {
            var (comanda, _, dada) = await RcmComandaAsync(client, t.Dono, pizza, agua, mesa);
            await OkAsync(client, $"/comandas/{comanda}/itens/{dada}/{tipo}", t.Dono, new { versao = await VersaoAsync(client, t.Dono, comanda), motivo = "aniversario" });
            await OkAsync(client, $"/comandas/{comanda}/pagamentos", t.Dono, new { pagamentoId = Guid.NewGuid().ToString("D"), recebidoCentavos = 7150, versao = await VersaoAsync(client, t.Dono, comanda) });
            await OkAsync(client, $"/comandas/{comanda}/fechar", t.Dono, new { versao = await VersaoAsync(client, t.Dono, comanda) });
        }

        await AguardarAsync(async () => (await RcmAsync<RcmCmvLido>(client, t.Dono, RcmCmv)).Produtos.SingleOrDefault(p => p.ProdutoNome == "Pizza")?.Quantidade == 4);

        // The whole category, subcategory included, losing 10% of the sales: 4 x 37,90 x 0.9. The water keeps its price, says how much sold and shows no profit.
        var lida = await SimularAsync(client, t.Dono, new { categoriaId = pratos, modo = "alvo", quedaPercentual = 10, dias = 92 });
        var efeito = new SimEfeito(4, new SimResultado(12_000, 6000, 6000, 5000), new SimResultado(13_644, 5400, 8244, 3958), 34.4m);
        Assert.Equal(efeito, lida.Produtos.Single(p => p.ProdutoId == pizza).Efeito);
        Assert.Equal(new SimProduto(agua, "Água", 30, 500, 500, null, null, null, 2, null), lida.Produtos.Single(p => p.ProdutoId == agua));
        Assert.Equal((efeito, 91), (lida.Total, lida.Ate.DayNumber - lida.De.DayNumber));

        // "What if I raise 5%?", in the ending asked for this time, and a typed price, which is taken as typed.
        var cinco = await SimularAsync(client, t.Dono, new { categoriaId = pratos, modo = "percentual", percentual = 5, terminacao = "50" });
        Assert.Equal([("Pizza", 3150L), ("Água", 550L)], cinco.Produtos.Select(p => (p.Nome, p.PrecoDepoisCentavos)).OrderByDescending(p => p.Item2));
        Assert.Equal(("50", "90"), (cinco.Terminacao, cinco.TerminacaoDaCasa));
        var digitado = Assert.Single((await SimularAsync(client, t.Dono, new { produtoIds = new[] { pizza }, modo = "preco", precoCentavos = 2875 })).Produtos);
        Assert.Equal((2875L, (decimal?)47.8m, (decimal?)null), (digitado.PrecoDepoisCentavos, digitado.MargemDepoisPercentual, digitado.Efeito!.QuedaMaximaPercentual));

        // Who already reaches the target keeps the price; nothing was written.
        await DefinirAlvoAsync(client, t.Dono, $"produtos/{pizza}", 50);
        Assert.Equal(3000, Assert.Single((await SimularAsync(client, t.Dono, alvo)).Produtos).PrecoDepoisCentavos);
        Assert.Equal(3000, (await MargensAsync(client, t.Dono)).Produtos.Single(p => p.ProdutoId == pizza).PrecoCentavos);
    }

    [Fact]
    public async Task The_simulator_uses_the_ending_of_the_house_and_refuses_what_it_does_not_understand()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var (pizza, _, pratos, _, _) = await PizzaAsync(client, t.Dono);
        Guid[] uma = [pizza];
        using (var definir = await SendAsync(client, HttpMethod.Put, "/configuracoes/margem.terminacao-do-preco", t.Dono, new { camada = "organizacao", valor = "00", travado = false }))
        {
            Assert.True(definir.IsSuccessStatusCode, await definir.Content.ReadAsStringAsync());
        }

        var lida = await SimularAsync(client, t.Dono, new { produtoIds = uma, modo = "percentual", percentual = 5 });
        Assert.Equal(("00", "00", 3200L), (lida.Terminacao, lida.TerminacaoDaCasa, lida.Produtos[0].PrecoDepoisCentavos));

        foreach (var corpo in new object[]
        {
            new { modo = "alvo" },
            new { produtoIds = Array.Empty<Guid>(), modo = "alvo" },
            new { produtoIds = uma, categoriaId = pratos, modo = "alvo" },
            new { produtoIds = uma, modo = "dobro" },
            new { produtoIds = uma, modo = "percentual" },
            new { produtoIds = uma, modo = "percentual", percentual = 0 },
            new { produtoIds = uma, modo = "preco" },
            new { produtoIds = uma, modo = "preco", precoCentavos = 0 },
            new { produtoIds = uma, modo = "alvo", terminacao = "10" },
            new { produtoIds = uma, modo = "alvo", quedaPercentual = 101 },
            new { produtoIds = uma, modo = "alvo", dias = 0 },
            new { produtoIds = uma, modo = "alvo", dias = 93 },
        })
        {
            await AssertErrorAsync(client, HttpMethod.Post, Simulacao, t.Dono, corpo, HttpStatusCode.BadRequest, "invalido");
        }
    }

    [Fact]
    public async Task Simulating_needs_its_own_permission_which_does_not_change_prices_and_another_organization_finds_nothing()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var (pizza, _, pratos, _, _) = await PizzaAsync(client, t.Dono);
        var corpo = new { produtoIds = new[] { pizza }, modo = "alvo" };

        using (var anonimo = await SendAsync(client, HttpMethod.Post, Simulacao, null, corpo))
        using (var garcom = await SendAsync(client, HttpMethod.Post, Simulacao, t.Garcom, corpo))
        {
            Assert.Equal((HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden), (anonimo.StatusCode, garcom.StatusCode));
        }

        var contador = await SoSimulaAsync(api);
        Assert.Single((await SimularAsync(client, contador, corpo)).Produtos);
        using (var mudar = await SendAsync(client, HttpMethod.Put, $"/cardapio/produtos/{pizza}/preco-unidade", contador, new { precoCentavos = 2000 }))
        using (var alvo = await SendAsync(client, HttpMethod.Put, $"{Margem}/alvos/produtos/{pizza}", contador, new { percentual = 10 }))
        {
            Assert.Equal((HttpStatusCode.Forbidden, HttpStatusCode.Forbidden), (mudar.StatusCode, alvo.StatusCode));
        }

        await AssertErrorAsync(client, HttpMethod.Post, Simulacao, t.DonoB, corpo, HttpStatusCode.NotFound, "nao-encontrado");
        await AssertErrorAsync(client, HttpMethod.Post, Simulacao, t.DonoB, new { categoriaId = pratos, modo = "alvo" }, HttpStatusCode.NotFound, "nao-encontrado");
    }

    private async Task<string> SoSimulaAsync(Api api)
    {
        var perfis = api.Services.GetRequiredService<GestaoDePerfis>();
        var dono = new FakeRequest(DonoA, new OrganizationContext(OrgA, UnitA));
        var perfil = await perfis.CriarAsync(dono, "Contador", [new(RuleEffect.Allow, "margem:ver"), new(RuleEffect.Allow, "margem:simular")]);
        Assert.Equal(ResultadoGestao.Ok, perfil.Resultado);
        Assert.Equal(ResultadoGestao.Ok, await perfis.AtribuirAsync(dono, SemCusto, perfil.Id!.Value));
        var versao = (await QueryAsync($"SELECT versao_credencial FROM contas WHERE id = '{SemCusto:D}'", r => r.GetInt32(0))).Single();
        return (await api.Services.GetRequiredService<Sessoes>().IniciarAsync(SemCusto, OrgA, versao, false, new ClienteDaSessao("127.0.0.1", "testes"))).AccessToken;
    }
}
