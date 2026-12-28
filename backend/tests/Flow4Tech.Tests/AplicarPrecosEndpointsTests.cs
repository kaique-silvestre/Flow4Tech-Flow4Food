using System.Net;
using System.Net.Http.Json;
using Flow4Tech.Identidade.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Authorization;
using Flow4Tech.Permissoes.Application;
using Flow4Tech.Permissoes.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Tests;

/// <summary>F4-0359: putting the simulated prices in force through the real route (real PostgreSQL, RLS, the one engine): all or nothing, with the limit of each person.</summary>
public sealed partial class InsumosEndpointsTests
{
    private const string AplicarPrecos = "/cardapio/margem/precos";

    private sealed record AplSimulado(Guid ProdutoId, long PrecoAntesCentavos, long PrecoDepoisCentavos, int Versao, bool PrecoDaUnidade);

    private sealed record AplSimulacao(List<AplSimulado> Produtos);

    private sealed record AplAplicados(int Alterados);

    private sealed record AplRecusado(Guid ProdutoId, string Motivo);

    private sealed record AplRecusa(string Codigo, List<AplRecusado> Recusados);

    private sealed record AplMudanca(string Tipo, long? DeCentavos, long? ParaCentavos, string Origem);

    private static object AplPreco(AplSimulado p, long preco) => new { produtoId = p.ProdutoId, versao = p.Versao, precoAtualCentavos = p.PrecoAntesCentavos, precoCentavos = preco };

    private static async Task<List<AplSimulado>> AplSimularAsync(HttpClient client, string token, object corpo)
    {
        using var r = await SendAsync(client, HttpMethod.Post, Simulacao, token, corpo);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return (await r.Content.ReadFromJsonAsync<AplSimulacao>())!.Produtos;
    }

    private static async Task<int> AplicarAsync(HttpClient client, string token, params object[] precos)
    {
        using var r = await SendAsync(client, HttpMethod.Post, AplicarPrecos, token, new { precos });
        Assert.True(r.StatusCode == HttpStatusCode.OK, $"{r.StatusCode}: {await r.Content.ReadAsStringAsync()}");
        return (await r.Content.ReadFromJsonAsync<AplAplicados>())!.Alterados;
    }

    private static async Task AplRecusadoAsync(HttpClient client, string token, HttpStatusCode status, string codigo, object[] precos, params AplRecusado[] recusados)
    {
        using var r = await SendAsync(client, HttpMethod.Post, AplicarPrecos, token, new { precos });
        Assert.True(r.StatusCode == status, $"{r.StatusCode}: {await r.Content.ReadAsStringAsync()}");
        var recusa = (await r.Content.ReadFromJsonAsync<AplRecusa>())!;
        Assert.Equal(codigo, recusa.Codigo);
        Assert.Equal(recusados.OrderBy(x => x.ProdutoId), recusa.Recusados.OrderBy(x => x.ProdutoId));
    }

    private static async Task<AplMudanca[]> AplHistoricoAsync(HttpClient client, string token, Guid produto)
    {
        using var r = await SendAsync(client, HttpMethod.Get, $"/cardapio/produtos/{produto}/historico-de-precos", token);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return (await r.Content.ReadFromJsonAsync<AplMudanca[]>())!;
    }

    private static async Task AplPrecoDaUnidadeAsync(HttpClient client, string token, Guid produto, long preco)
    {
        using var r = await SendAsync(client, HttpMethod.Put, $"/cardapio/produtos/{produto}/preco-unidade", token, new { precoCentavos = preco });
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
    }

    /// <summary>Everything a price change writes: if nothing was applied, none of it moved.</summary>
    private async Task<(long Produtos, long Unidade, long Historico, long Auditoria, long Eventos)> AplEstadoAsync()
    {
        async Task<long> UmAsync(string sql) => (await QueryAsync(sql, r => r.GetInt64(0))).Single();
        return (
            await UmAsync("SELECT sum(preco_centavos + versao)::bigint FROM produtos"),
            await UmAsync("SELECT coalesce(sum(preco_centavos), 0)::bigint FROM produtos_preco_unidade"),
            await UmAsync("SELECT count(*) FROM produtos_historico_precos"),
            await UmAsync("SELECT count(*) FROM auditoria_registros WHERE acao IN ('produto:alterar', 'produto:preco-unidade-definir')"),
            await UmAsync("SELECT count(*) FROM outbox_eventos WHERE tipo LIKE 'cardapio.%'"));
    }

    private async Task<string> AplPessoaAsync(Api api, params RegraDeAcesso[] regras)
    {
        var perfis = api.Services.GetRequiredService<GestaoDePerfis>();
        var dono = new FakeRequest(DonoA, new OrganizationContext(OrgA, UnitA));
        var perfil = await perfis.CriarAsync(dono, "Aplica precos", [new(RuleEffect.Allow, "margem:simular"), new(RuleEffect.Allow, "produto:gerenciar"), .. regras]);
        Assert.Equal(ResultadoGestao.Ok, perfil.Resultado);
        Assert.Equal(ResultadoGestao.Ok, await perfis.AtribuirAsync(dono, SemCusto, perfil.Id!.Value));
        var versao = (await QueryAsync($"SELECT versao_credencial FROM contas WHERE id = '{SemCusto:D}'", r => r.GetInt32(0))).Single();
        return (await api.Services.GetRequiredService<Sessoes>().IniciarAsync(SemCusto, OrgA, versao, false, new ClienteDaSessao("127.0.0.1", "testes"))).AccessToken;
    }

    [Fact]
    public async Task Applying_the_simulation_changes_the_price_in_force_here_and_says_it_came_from_the_simulator()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var (pizza, agua, pratos, _, _) = await PizzaAsync(client, t.Dono);
        await AplPrecoDaUnidadeAsync(client, t.Dono, agua, 600);
        await DefinirAlvoAsync(client, t.Dono, $"produtos/{pizza}", 60);
        Assert.Equal("abaixo", (await MargensAsync(client, t.Dono)).Produtos.Single(p => p.ProdutoId == pizza).Situacao);

        var simulados = await AplSimularAsync(client, t.Dono, new { categoriaId = pratos, modo = "percentual", percentual = 30 });
        var (daPizza, daAgua) = (simulados.Single(p => p.ProdutoId == pizza), simulados.Single(p => p.ProdutoId == agua));
        Assert.Equal((3000L, 3990L, false), (daPizza.PrecoAntesCentavos, daPizza.PrecoDepoisCentavos, daPizza.PrecoDaUnidade));
        Assert.Equal((600L, 790L, true), (daAgua.PrecoAntesCentavos, daAgua.PrecoDepoisCentavos, daAgua.PrecoDaUnidade));

        Assert.Equal(2, await AplicarAsync(client, t.Dono, AplPreco(daPizza, 3990), AplPreco(daAgua, 790)));

        // The pizza left the list; the water changed only here, its base price stays.
        var painel = await MargensAsync(client, t.Dono);
        Assert.Equal(("no-alvo", 3990L), (painel.Produtos.Single(p => p.ProdutoId == pizza).Situacao, painel.Produtos.Single(p => p.ProdutoId == pizza).PrecoCentavos));
        Assert.Equal(790, painel.Produtos.Single(p => p.ProdutoId == agua).PrecoCentavos);
        Assert.Equal(500L, (await QueryAsync($"SELECT preco_centavos FROM produtos WHERE id = '{agua:D}'", r => r.GetInt64(0))).Single());
        Assert.Equal([new AplMudanca("normal", 3000, 3990, "simulador")], await AplHistoricoAsync(client, t.Dono, pizza));
        Assert.Equal([new AplMudanca("unidade", 600, 790, "simulador"), new AplMudanca("unidade", null, 600, "cadastro")], await AplHistoricoAsync(client, t.Dono, agua));
        Assert.Equal(
            [("produto:alterar", pizza.ToString("D")), ("produto:preco-unidade-definir", agua.ToString("D"))],
            (await QueryAsync("SELECT acao, objeto_id FROM auditoria_registros WHERE depois->>'origem' = 'simulador' ORDER BY acao", r => (r.GetString(0), r.GetString(1)))).ToArray());

        // A price that is already the one asked for writes nothing.
        var antes = await AplEstadoAsync();
        var agora = (await AplSimularAsync(client, t.Dono, new { produtoIds = new[] { pizza }, modo = "alvo" })).Single();
        Assert.Equal(0, await AplicarAsync(client, t.Dono, AplPreco(agora, 3990)));
        Assert.Equal(antes, await AplEstadoAsync());
    }

    [Fact]
    public async Task One_refused_price_applies_none_and_the_answer_says_which()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var (pizza, agua, pratos, pizzas, _) = await PizzaAsync(client, t.Dono);
        var gerente = await AplPessoaAsync(api, new RegraDeAcesso(RuleEffect.Allow, "cardapio:preco-alterar", MaxPercent: 10m));
        async Task<(AplSimulado Pizza, AplSimulado Agua)> LerAsync()
        {
            var lidos = await AplSimularAsync(client, t.Dono, new { categoriaId = pratos, modo = "alvo" });
            return (lidos.Single(p => p.ProdutoId == pizza), lidos.Single(p => p.ProdutoId == agua));
        }

        var (p, a) = await LerAsync();
        var antes = await AplEstadoAsync();

        // The limit counts for each product: 5% passes, 20% does not, and then neither changes.
        await AplRecusadoAsync(client, gerente, HttpStatusCode.Forbidden, "limite", [AplPreco(p, 3150), AplPreco(a, 600)], new AplRecusado(agua, "limite"));
        await AplRecusadoAsync(client, gerente, HttpStatusCode.Forbidden, "limite", [AplPreco(p, 4000), AplPreco(a, 600)], new(agua, "limite"), new(pizza, "limite"));

        // Someone else's version, a price that is not the one seen, a product that is not there: said together, the first to look at names the answer.
        await AplRecusadoAsync(client, gerente, HttpStatusCode.Conflict, "mudou", [AplPreco(p with { Versao = p.Versao - 1 }, 3150), AplPreco(a, 600)], new(pizza, "mudou"), new(agua, "limite"));
        await AplRecusadoAsync(client, t.Dono, HttpStatusCode.Conflict, "mudou", [AplPreco(p, 3150), AplPreco(a with { PrecoAntesCentavos = 400 }, 600)], new AplRecusado(agua, "mudou"));
        var sumiu = Guid.CreateVersion7();
        await AplRecusadoAsync(client, t.Dono, HttpStatusCode.NotFound, "nao-encontrado", [AplPreco(p, 3150), AplPreco(a with { ProdutoId = sumiu }, 600)], new AplRecusado(sumiu, "nao-encontrado"));
        Assert.Equal(antes, await AplEstadoAsync());

        // A price of the unit has no version: it is the price seen that catches the change.
        await AplPrecoDaUnidadeAsync(client, t.Dono, agua, 550);
        await AplRecusadoAsync(client, t.Dono, HttpStatusCode.Conflict, "mudou", [AplPreco(p, 3150), AplPreco(a, 600)], new AplRecusado(agua, "mudou"));

        // A promotion must stay below the price.
        using (var promo = await SendAsync(client, HttpMethod.Put, $"/cardapio/produtos/{pizza}", t.Dono, new { codigo = "10", nome = "Pizza", precoCentavos = 3000, categoriaId = pizzas, ativo = true, versao = p.Versao, promocao = new { precoCentavos = 2500, inicio = DateTimeOffset.UtcNow.AddDays(1), fim = DateTimeOffset.UtcNow.AddDays(2) } }))
        {
            Assert.True(promo.IsSuccessStatusCode, await promo.Content.ReadAsStringAsync());
        }

        (p, a) = await LerAsync();
        await AplRecusadoAsync(client, t.Dono, HttpStatusCode.BadRequest, "promocao", [AplPreco(p, 2400), AplPreco(a, 600)], new AplRecusado(pizza, "promocao"));

        // Within the limit, the manager applies both.
        Assert.Equal(2, await AplicarAsync(client, gerente, AplPreco(p, 3150), AplPreco(a, 600)));
    }

    [Fact]
    public async Task Two_people_applying_to_the_same_products_at_once_never_mix_their_prices()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var (pizza, agua, pratos, _, _) = await PizzaAsync(client, t.Dono);
        var lidos = await AplSimularAsync(client, t.Dono, new { categoriaId = pratos, modo = "alvo" });
        var (p, a) = (lidos.Single(x => x.ProdutoId == pizza), lidos.Single(x => x.ProdutoId == agua));

        // Each one sends the two products in the opposite order of the next.
        var respostas = await Task.WhenAll(Enumerable.Range(1, 6).Select(n =>
        {
            object[] precos = [AplPreco(p, 3000 + n), AplPreco(a, 500 + n)];
            return SendAsync(client, HttpMethod.Post, AplicarPrecos, t.Dono, new { precos = n % 2 == 0 ? precos : [.. precos.Reverse()] });
        }));

        var status = respostas.Select(r => r.StatusCode).ToList();
        foreach (var r in respostas)
        {
            r.Dispose();
        }

        Assert.Equal((1, 5), (status.Count(s => s == HttpStatusCode.OK), status.Count(s => s == HttpStatusCode.Conflict)));
        var painel = await MargensAsync(client, t.Dono);
        Assert.Equal(painel.Produtos.Single(x => x.ProdutoId == pizza).PrecoCentavos - 3000, painel.Produtos.Single(x => x.ProdutoId == agua).PrecoCentavos - 500);
        Assert.Single(await AplHistoricoAsync(client, t.Dono, pizza));
        Assert.Single(await AplHistoricoAsync(client, t.Dono, agua));
    }

    [Fact]
    public async Task Applying_takes_the_right_to_change_prices_and_a_request_that_makes_sense()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var (pizza, _, _, _, _) = await PizzaAsync(client, t.Dono);
        var p = (await AplSimularAsync(client, t.Dono, new { produtoIds = new[] { pizza }, modo = "alvo" })).Single();
        var antes = await AplEstadoAsync();

        // Who only simulates is stopped at the door; who manages the menu without the right to change prices is stopped at the first product.
        var contador = await SoSimulaAsync(api);
        foreach (var (token, esperado) in new[] { (null, HttpStatusCode.Unauthorized), (t.Garcom, HttpStatusCode.Forbidden), (contador, HttpStatusCode.Forbidden) })
        {
            using var r = await SendAsync(client, HttpMethod.Post, AplicarPrecos, token, new { precos = new[] { AplPreco(p, 3150) } });
            Assert.Equal((esperado, string.Empty), (r.StatusCode, await r.Content.ReadAsStringAsync()));
        }

        await AplRecusadoAsync(client, await AplPessoaAsync(api), HttpStatusCode.Forbidden, "limite", [AplPreco(p, 3150)], new AplRecusado(pizza, "limite"));
        await AplRecusadoAsync(client, t.DonoB, HttpStatusCode.NotFound, "nao-encontrado", [AplPreco(p, 3150)], new AplRecusado(pizza, "nao-encontrado"));

        var muitos = Enumerable.Range(0, 101).Select(_ => AplPreco(p with { ProdutoId = Guid.CreateVersion7() }, 3150)).ToArray();
        foreach (var precos in new object[][] { [], [AplPreco(p, 3150), AplPreco(p, 3200)], [AplPreco(p, -1)], [AplPreco(p, 100_000_001)], muitos })
        {
            await AplRecusadoAsync(client, t.Dono, HttpStatusCode.BadRequest, "invalido", precos);
        }

        await AssertErrorAsync(client, HttpMethod.Post, AplicarPrecos, t.Dono, new { }, HttpStatusCode.BadRequest, "invalido");
        Assert.Equal(antes, await AplEstadoAsync());
    }
}
