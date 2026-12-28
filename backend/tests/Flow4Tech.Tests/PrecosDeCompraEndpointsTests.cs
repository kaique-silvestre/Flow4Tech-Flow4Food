using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Flow4Tech.Compras.Application;
using Flow4Tech.Kernel;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Tests;

/// <summary>F4-0365: what rose, the ranking of suppliers and the notice of a dearer purchase, through the real routes, the real outbox and the real center (same fixture as the stock items).</summary>
public sealed partial class InsumosEndpointsTests
{
    private const string Aumentos = $"{Precos}/aumentos";
    private const string Ranking = $"{Precos}/ranking";
    private const string AvisosDePreco = "avisos WHERE tipo = 'compra.preco-subiu'";

    private sealed record AumentoNaTela(string Insumo, string Fornecedor, long MediaCentavos, long UltimoCentavos, string Por, decimal VariacaoPercentual, long Numero);

    private sealed record AumentosNaTela(int LimitePercentual, List<AumentoNaTela> Itens);

    private sealed record RankingNaTela(string Fornecedor, long UltimoCentavos, long MenorCentavos, string Por, decimal? VariacaoPercentual, int Compras, bool MelhorPreco);

    private static async Task<T> PrecoLidoAsync<T>(HttpClient client, string url, string token)
    {
        using var response = await SendAsync(client, HttpMethod.Get, url, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    private static object CompraDeUm(Guid fornecedor, Guid insumo, decimal quantidade, string? medida, long valor) =>
        new { fornecedorId = fornecedor, chave = Guid.NewGuid(), itens = new[] { new { insumoId = insumo, quantidade, medida, valorTotalCentavos = valor } } };

    /// <summary>Moves a purchase to the past: the routes always write the present.</summary>
    private Task AtrasarAsync(Guid compra, int dias) =>
        AsOwnerAsync(OrgA, UnitA, tx => Exec(tx, "UPDATE compras SET recebida_em = recebida_em - make_interval(days => @d) WHERE id = @i", ("d", dias), ("i", compra)));

    private static Task<Item> FarinhaAsync(HttpClient client, string token) =>
        CreateAsync(client, token, new { nome = "Farinha", categoria = "Mercearia", unidadeBase = "g", embalagens = new object[] { new { nome = "Saco", quantidade = 25m, medida = "kg" }, new { nome = "Pacote", quantidade = 1m, medida = "kg" } } });

    [Fact]
    public async Task What_rose_beyond_the_limit_is_compared_in_the_base_unit_with_the_same_supplier()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var farinha = await FarinhaAsync(client, tokens.Estoquista);
        var oleo = await CreateAsync(client, tokens.Estoquista, new { nome = "Óleo", categoria = "Mercearia", unidadeBase = "ml" });
        var alvorada = await FornecedorAsync(client, tokens.Estoquista, new { nome = "Alvorada" });
        var sul = await FornecedorAsync(client, tokens.Estoquista, new { nome = "Sul" });
        var token = tokens.Estoquista;
        // R$ 4,00/kg by the bag, then R$ 6,00/kg by the packet.
        await ComprarAsync(client, token, CompraDeUm(alvorada.Id, farinha.Id, 1m, "Saco", 10_000));
        await ComprarAsync(client, token, CompraDeUm(alvorada.Id, farinha.Id, 2m, "Pacote", 1_200));
        // Another supplier is dearer, but it did not rise; oil rises exactly 10%, which is not beyond the limit.
        await ComprarAsync(client, token, CompraDeUm(sul.Id, farinha.Id, 1m, "kg", 900));
        await ComprarAsync(client, token, CompraDeUm(sul.Id, oleo.Id, 1m, "L", 1_000));
        await ComprarAsync(client, token, CompraDeUm(sul.Id, oleo.Id, 1m, "L", 1_100));

        // 50% over the only earlier one; the next is judged against the average of the two, R$ 5,00/kg.
        var antes = await PrecoLidoAsync<AumentosNaTela>(client, Aumentos, token);
        Assert.Equal(10, antes.LimitePercentual);
        Assert.Equal(new AumentoNaTela("Farinha", "Alvorada", 400, 600, "kg", 50m, 2), Assert.Single(antes.Itens));

        var cara = await ComprarAsync(client, token, CompraDeUm(alvorada.Id, farinha.Id, 2m, "Saco", 31_250));
        Assert.Equal(new AumentoNaTela("Farinha", "Alvorada", 500, 625, "kg", 25m, cara.Numero), Assert.Single((await PrecoLidoAsync<AumentosNaTela>(client, Aumentos, token)).Itens));

        // The unit chooses its own limit.
        using (var limite = await SendAsync(client, HttpMethod.Put, "/configuracoes/compras.aumento-percentual", tokens.Dono, new { camada = "unidade", valor = "30" }))
        {
            Assert.True(limite.IsSuccessStatusCode);
        }

        var frouxo = await PrecoLidoAsync<AumentosNaTela>(client, Aumentos, token);
        Assert.Equal((30, 0), (frouxo.LimitePercentual, frouxo.Itens.Count));

        // Reversed, the dear purchase does not count: the one before it is the last again.
        await AcaoAsync(client, tokens.Dono, EstornoDaCompra(cara.Id), new { motivo = "Nota errada" });
        Assert.Equal(50m, Assert.Single((await PrecoLidoAsync<AumentosNaTela>(client, Aumentos, token)).Itens).VariacaoPercentual);
    }

    [Fact]
    public async Task Purchases_out_of_the_180_days_do_not_make_a_rise()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var (fornecedor, insumo) = await FornecedorEInsumoAsync(client, tokens.Estoquista);
        var velha = await ComprarAsync(client, tokens.Estoquista, CompraDeUm(fornecedor, insumo, 1m, null, 100));
        await AtrasarAsync(velha.Id, 181);
        var nova = await ComprarAsync(client, tokens.Estoquista, CompraDeUm(fornecedor, insumo, 1m, null, 200));
        await EntregarEventosAsync(api);

        Assert.Empty((await PrecoLidoAsync<AumentosNaTela>(client, Aumentos, tokens.Estoquista)).Itens);
        Assert.Equal(0L, await ContarAsync(AvisosDePreco));

        await AtrasarAsync(velha.Id, -2);
        Assert.Single((await PrecoLidoAsync<AumentosNaTela>(client, Aumentos, tokens.Estoquista)).Itens);

        // A rise nobody bought again for half a year is no longer news.
        await AtrasarAsync(velha.Id, 181);
        await AtrasarAsync(nova.Id, 181);
        Assert.Empty((await PrecoLidoAsync<AumentosNaTela>(client, Aumentos, tokens.Estoquista)).Itens);
    }

    [Fact]
    public async Task The_ranking_puts_the_cheapest_active_supplier_first_with_the_seal()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var token = tokens.Estoquista;
        var farinha = await FarinhaAsync(client, token);
        var alvorada = await FornecedorAsync(client, token, new { nome = "Alvorada" });
        await ComprarAsync(client, token, CompraDeUm(alvorada.Id, farinha.Id, 1m, "Saco", 10_000));
        var url = $"{Ranking}?insumoId={farinha.Id}";

        // Alone, there is nobody to be better than.
        Assert.Equal(new RankingNaTela("Alvorada", 400, 400, "kg", null, 1, false), Assert.Single(await PrecoLidoAsync<List<RankingNaTela>>(client, url, token)));

        await ComprarAsync(client, token, CompraDeUm(alvorada.Id, farinha.Id, 1m, "kg", 500));
        var sul = await FornecedorAsync(client, token, new { nome = "Sul" });
        await ComprarAsync(client, token, CompraDeUm(sul.Id, farinha.Id, 3m, "Pacote", 1_350));
        var parado = await FornecedorAsync(client, token, new { nome = "Parado" });
        await ComprarAsync(client, token, CompraDeUm(parado.Id, farinha.Id, 1m, "kg", 1));
        using var parou = await SendAsync(client, HttpMethod.Put, $"{Fornecedores}/{parado.Id}", token, new { nome = "Parado", ativo = false, versao = 1 });
        Assert.Equal(HttpStatusCode.OK, parou.StatusCode);

        Assert.Equal(
            [new RankingNaTela("Sul", 450, 450, "kg", null, 1, true), new RankingNaTela("Alvorada", 500, 400, "kg", 25m, 2, false)],
            await PrecoLidoAsync<List<RankingNaTela>>(client, url, token));
    }

    [Fact]
    public async Task A_dearer_purchase_tells_once_who_sees_prices_also_when_the_event_comes_again()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var token = tokens.Estoquista;
        var farinha = await FarinhaAsync(client, token);
        var sal = await CreateAsync(client, token, Novo("Sal"));
        var gelo = await CreateAsync(client, token, Novo("Gelo"));
        var alvorada = await FornecedorAsync(client, token, new { nome = "Alvorada" });
        object Tres(long daFarinha, long doSal) => new
        {
            fornecedorId = alvorada.Id,
            chave = Guid.NewGuid(),
            itens = new object[]
            {
                new { insumoId = farinha.Id, quantidade = 1m, medida = "Saco", valorTotalCentavos = daFarinha },
                new { insumoId = sal.Id, quantidade = 1m, medida = (string?)null, valorTotalCentavos = doSal },
                new { insumoId = gelo.Id, quantidade = 1m, medida = (string?)null, valorTotalCentavos = 100L },
            },
        };
        await ComprarAsync(client, token, Tres(10_000, 200));
        await EntregarEventosAsync(api);
        Assert.Equal(0L, await ContarAsync(AvisosDePreco));

        var cara = await ComprarAsync(client, token, Tres(11_850, 300));
        await EntregarEventosAsync(api);

        var sino = await PrecoLidoAsync<JsonElement>(client, "/avisos", token);
        var aviso = Assert.Single(sino.GetProperty("itens").EnumerateArray(), a => a.GetProperty("tipo").GetString() == "compra.preco-subiu");
        Assert.Equal(("aviso", "atencao", "2 insumos ficaram mais caros", "/gestao/compras?aba=precos"), (aviso.GetProperty("natureza").GetString(), aviso.GetProperty("gravidade").GetString(), aviso.GetProperty("titulo").GetString(), aviso.GetProperty("link").GetString()));
        Assert.Equal($"Compra #{cara.Numero}, Alvorada, contra a média das compras anteriores: Sal +50%, Farinha +18,5%.", aviso.GetProperty("texto").GetString());
        // The owner and the stock keeper see prices; the waiter and who only consults the stock do not.
        Assert.Equal(new[] { DonoA, Estoquista }.Order(), (await QueryAsync($"SELECT usuario_id FROM {AvisosDePreco}", r => r.GetGuid(0))).Order());

        // The same event once more, by the dispatcher and side by side.
        await AsOwnerAsync(OrgA, UnitA, tx => Exec(tx, "UPDATE outbox_eventos SET processado_em = NULL WHERE tipo = 'compra.recebida'"));
        Assert.Equal(2, await EntregarEventosAsync(api));
        var payload = (await QueryAsync($"SELECT payload::text FROM outbox_eventos WHERE tipo = 'compra.recebida' AND payload->>'CompraId' = '{cara.Id:D}'", r => r.GetString(0))).Single();
        var evento = JsonSerializer.Deserialize<CompraRecebida>(payload)!;
        var precos = api.Services.GetRequiredService<PrecosDeCompra>();
        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => precos.AvisarAsync(new OrganizationContext(OrgA, UnitA), evento, CancellationToken.None)));
        Assert.Equal(2L, await ContarAsync(AvisosDePreco));

        // Undone, it leaves the bell, and a late delivery of the receipt does not bring it back.
        await AcaoAsync(client, tokens.Dono, EstornoDaCompra(cara.Id), new { motivo = "Nota errada" });
        await EntregarEventosAsync(api);
        await precos.AvisarAsync(new OrganizationContext(OrgA, UnitA), evento, CancellationToken.None);
        Assert.Equal(0L, await ContarAsync($"{AvisosDePreco} AND resolvida_em IS NULL"));
    }

    [Fact]
    public async Task Parts_of_one_purchase_tell_once_and_an_older_event_is_judged_by_its_own_time()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var (fornecedor, insumo) = await FornecedorEInsumoAsync(client, tokens.Estoquista);
        await ComprarAsync(client, tokens.Estoquista, CompraDeUm(fornecedor, insumo, 1m, null, 100));
        var emPartes = await ComprarAsync(client, tokens.Estoquista, Agendada(fornecedor, insumo, 4m, 800));
        for (var i = 0; i < 2; i++)
        {
            await AcaoAsync(client, tokens.Estoquista, Recebimentos(emPartes.Id), new { chave = Guid.NewGuid(), itens = new[] { new { linha = 1, quantidade = 2m } } });
            await EntregarEventosAsync(api);
        }

        Assert.Equal(2L, await ContarAsync(AvisosDePreco));

        // A dear one and a cheap one delivered together: the dear one is still told.
        await ComprarAsync(client, tokens.Estoquista, CompraDeUm(fornecedor, insumo, 1m, null, 900));
        await ComprarAsync(client, tokens.Estoquista, CompraDeUm(fornecedor, insumo, 1m, null, 50));
        await EntregarEventosAsync(api);
        Assert.Equal(4L, await ContarAsync(AvisosDePreco));
        Assert.Empty((await PrecoLidoAsync<AumentosNaTela>(client, Aumentos, tokens.Estoquista)).Itens);
    }

    [Fact]
    public async Task The_price_routes_need_the_price_permission_and_stay_in_their_organization()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var (fornecedor, insumo) = await FornecedorEInsumoAsync(client, tokens.Estoquista);
        await ComprarAsync(client, tokens.Estoquista, CompraDeUm(fornecedor, insumo, 1m, null, 100));
        await ComprarAsync(client, tokens.Estoquista, CompraDeUm(fornecedor, insumo, 1m, null, 200));
        var semPreco = await PerfilAsync(api, "Recebe sem preco", "fornecedor:ver", "compra:criar", "compra:receber");
        await EntregarEventosAsync(api);

        foreach (var url in new[] { Aumentos, $"{Ranking}?insumoId={insumo}" })
        {
            using var anonimo = await SendAsync(client, HttpMethod.Get, url, null);
            Assert.Equal(HttpStatusCode.Unauthorized, anonimo.StatusCode);
            foreach (var negado in new[] { tokens.Garcom, semPreco })
            {
                using var recusa = await SendAsync(client, HttpMethod.Get, url, negado);
                Assert.Equal(HttpStatusCode.Forbidden, recusa.StatusCode);
                Assert.Empty(await recusa.Content.ReadAsStringAsync());
            }
        }

        Assert.Single((await PrecoLidoAsync<AumentosNaTela>(client, Aumentos, tokens.Dono)).Itens);
        Assert.Empty((await PrecoLidoAsync<AumentosNaTela>(client, Aumentos, tokens.DonoB)).Itens);
        Assert.Empty(await PrecoLidoAsync<List<RankingNaTela>>(client, $"{Ranking}?insumoId={insumo}", tokens.DonoB));
        Assert.Equal(0L, await ContarAsync($"{AvisosDePreco} AND usuario_id IN ('{SemCusto:D}', '{Garcom:D}', '{DonoB:D}')"));
    }
}
