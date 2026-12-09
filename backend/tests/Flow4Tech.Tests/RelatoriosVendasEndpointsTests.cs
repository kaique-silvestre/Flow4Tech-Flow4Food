using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Flow4Tech.Comandas.Application;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0228: the sales reports (per waiter, per product, the peak by weekday and hour, the comparison with the previous period) and their audited CSV export, through the real authenticated routes (real
/// PostgreSQL, application credential with RLS, real sessions). The day is assembled from events, as the F4-0227 tests do; 15:00Z of 2026-03-10 (a Tuesday) is 12:00 on the unit's wall clock.
/// </summary>
public sealed partial class ComandasEndpointsTests
{
    private const string PorGarcomRota = "/relatorios/vendas-por-garcom";
    private const string PorProdutoRota = "/relatorios/vendas-por-produto";
    private const string PicoRota = "/relatorios/pico-de-vendas";
    private const string ExportarRota = "/relatorios/exportar";

    private static readonly Guid CatPratos = Guid.Parse("0197b000-0000-7000-8000-00000000e001");
    private static readonly Guid CatBebidas = Guid.Parse("0197b000-0000-7000-8000-00000000e002");
    private static readonly Guid CatPizzas = Guid.Parse("0197b000-0000-7000-8000-00000000e003");
    private static readonly Guid ProdPizza = Guid.Parse("0197b000-0000-7000-8000-00000000f001");
    private static readonly Guid ProdAgua = Guid.Parse("0197b000-0000-7000-8000-00000000f002");
    private static readonly Guid ProdFormula = Guid.Parse("0197b000-0000-7000-8000-00000000f003");

    private sealed record RvGarcom(Guid? GarcomId, int Comandas, long TotalCentavos, long? TicketMedioCentavos, long Itens, long ReceitaDosItensCentavos);

    private sealed record RvAnteriorGarcom(string De, string Ate, int Comandas, long TotalCentavos, long Itens, long? VariacaoDoTotalPontosBase, long? VariacaoDosItensPontosBase);

    private sealed record RvPorGarcom(int Comandas, long TotalCentavos, long? TicketMedioCentavos, long Itens, long ReceitaDosItensCentavos, RvAnteriorGarcom Anterior, List<RvGarcom> Garcons);

    private sealed record RvProduto(Guid ProdutoId, string ProdutoNome, long Quantidade, long ReceitaCentavos, long? ParticipacaoPontosBase);

    private sealed record RvAnteriorProduto(long Quantidade, long ReceitaCentavos, long? VariacaoDaQuantidadePontosBase, long? VariacaoDaReceitaPontosBase);

    private sealed record RvPorProduto(string Ordem, int TotalDeProdutos, long Quantidade, long ReceitaCentavos, RvAnteriorProduto Anterior, List<RvProduto> Produtos);

    private sealed record RvCelula(int DiaDaSemana, int Hora, int Comandas, long TotalCentavos);

    private sealed record RvPico(int Comandas, int ComandasSemHorario, RvCelula? Pico, List<RvCelula> Celulas, List<RvCelula> PorHora, List<RvCelula> PorDiaDaSemana);

    private static IDomainEventLike Sold(Guid comanda, params LinhaVendida[] linhas) => new(ComandaItensVendidos.Type, new ComandaItensVendidos(Guid.NewGuid(), comanda, UnitA, linhas));

    private static LinhaVendida Line(Guid produto, string nome, int quantidade, long receita, string tipo = "normal") => new(Guid.NewGuid(), produto, nome, quantidade, tipo, receita, null, true);

    private static async Task<T> RvAsync<T>(HttpClient client, string token, string path) => await BodyAsync<T>(await GetAsync(client, token, path), HttpStatusCode.OK);

    /// <summary>A menu with two categories and a subcategory under Pratos (the pizza is in it), through SQL: the report asks the menu only for which products a category holds.</summary>
    private async Task SeedMenuAsync()
    {
        await RunAsync(
            $"""
            INSERT INTO categorias (id, organizacao_id, nome, criada_em, atualizada_em) VALUES ('{CatPratos:D}', '{OrgA:D}', 'Pratos', now(), now()), ('{CatBebidas:D}', '{OrgA:D}', 'Bebidas', now(), now());
            INSERT INTO categorias (id, organizacao_id, nome, criada_em, atualizada_em, categoria_pai_id) VALUES ('{CatPizzas:D}', '{OrgA:D}', 'Pizzas', now(), now(), '{CatPratos:D}');
            INSERT INTO produtos (id, organizacao_id, categoria_id, codigo, nome, preco_centavos, criado_em, atualizado_em) VALUES
              ('{ProdPizza:D}', '{OrgA:D}', '{CatPizzas:D}', 'PIZZA', 'Pizza', 2000, now(), now()),
              ('{ProdAgua:D}', '{OrgA:D}', '{CatBebidas:D}', 'AGUA', 'Agua', 500, now(), now()),
              ('{ProdFormula:D}', '{OrgA:D}', '{CatBebidas:D}', 'FORM', '=1+1', 100, now(), now());
            """);
    }

    /// <summary>Tuesday 10/03: C1 (Garcom) pix 3000 + cash 1500, 2 pizzas, a water and a courtesy pizza, closed at 12h; C2 (Garcom2) cash 2000, a pizza, closed at 19h; C3 cancelled. Monday 09/03: C4 (Garcom) 2 waters, 1000.</summary>
    private async Task<(Guid C1, Guid C2)> AssembleSalesAsync(HttpClient client, string dono)
    {
        var (c1, c2, c3, c4) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var terca = new DateTimeOffset(2026, 3, 10, 15, 0, 0, TimeSpan.Zero);
        var segunda = terca.AddDays(-1);
        await WriteEventAsync(Opened(c1, 1, Garcom), terca);
        await WriteEventAsync(Paid(Guid.NewGuid(), c1, 3000, "pix", DonoA), terca.AddMinutes(10));
        await WriteEventAsync(Paid(Guid.NewGuid(), c1, 1500, "dinheiro", DonoA), terca.AddMinutes(11));
        await WriteEventAsync(Closed(c1, 1, 4500, DonoA), terca.AddMinutes(12));
        await WriteEventAsync(Sold(c1, Line(ProdPizza, "Pizza", 2, 4000), Line(ProdAgua, "Agua", 1, 500), Line(ProdPizza, "Pizza", 1, 0, "cortesia")), terca.AddMinutes(12));
        await WriteEventAsync(Opened(c2, 2, Garcom2), terca.AddHours(7));
        await WriteEventAsync(Paid(Guid.NewGuid(), c2, 2000, "dinheiro", DonoA), terca.AddHours(7).AddMinutes(20));
        await WriteEventAsync(Closed(c2, 2, 2000, DonoA), terca.AddHours(7).AddMinutes(30));
        await WriteEventAsync(Sold(c2, Line(ProdPizza, "Pizza", 1, 2000)), terca.AddHours(7).AddMinutes(30));
        await WriteEventAsync(Opened(c3, 3, Garcom), terca.AddHours(1));
        await WriteEventAsync(Cancelled(c3, 3, DonoA), terca.AddHours(1).AddMinutes(5));
        await WriteEventAsync(Opened(c4, 4, Garcom), segunda);
        await WriteEventAsync(Paid(Guid.NewGuid(), c4, 1000, "pix", DonoA), segunda.AddMinutes(10));
        await WriteEventAsync(Closed(c4, 4, 1000, DonoA), segunda.AddMinutes(12));
        await WriteEventAsync(Sold(c4, Line(ProdAgua, "Agua", 2, 1000)), segunda.AddMinutes(12));
        _ = await BodyAsync<RelReconstrucao>(await SendAsync(client, HttpMethod.Post, Reconstruir, dono), HttpStatusCode.OK);
        return (c1, c2);
    }

    [Fact]
    public async Task Sales_per_waiter_per_product_and_peak_total_what_the_day_report_totals_compare_with_the_previous_period_and_filters_combine()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        await SeedMenuAsync();
        _ = await AssembleSalesAsync(client, t.Dono);
        const string dia = "?de=2026-03-10&ate=2026-03-10";

        // Per waiter: the totals are the ones of the sales of the day report (two closed comandas, 6500 net), and the previous period (Monday) is compared.
        var vendasDoDia = await SalesAsync(client, t.Dono, "?dia=2026-03-10");
        var garcons = await RvAsync<RvPorGarcom>(client, t.Dono, PorGarcomRota + dia);
        Assert.Equal((vendasDoDia.Totais.ComandasFechadas, vendasDoDia.Totais.LiquidoCentavos), (garcons.Comandas, garcons.TotalCentavos));
        Assert.Equal((2, 6500L, (long?)3250L, 4L, 6500L), (garcons.Comandas, garcons.TotalCentavos, garcons.TicketMedioCentavos, garcons.Itens, garcons.ReceitaDosItensCentavos));
        Assert.Equal([(Garcom, 1, 4500L, 3L, 4500L), (Garcom2, 1, 2000L, 1L, 2000L)], garcons.Garcons.Select(g => (g.GarcomId!.Value, g.Comandas, g.TotalCentavos, g.Itens, g.ReceitaDosItensCentavos)));
        Assert.Equal(("2026-03-09", "2026-03-09", 1, 1000L, 2L, (long?)55_000L, (long?)10_000L), (garcons.Anterior.De, garcons.Anterior.Ate, garcons.Anterior.Comandas, garcons.Anterior.TotalCentavos, garcons.Anterior.Itens, garcons.Anterior.VariacaoDoTotalPontosBase, garcons.Anterior.VariacaoDosItensPontosBase));

        // Per product: courtesies are not sales; the bestsellers by quantity or by revenue, with the share of the revenue, and the top cut.
        var produtos = await RvAsync<RvPorProduto>(client, t.Dono, PorProdutoRota + dia);
        Assert.Equal(("quantidade", 2, 4L, 6500L), (produtos.Ordem, produtos.TotalDeProdutos, produtos.Quantidade, produtos.ReceitaCentavos));
        Assert.Equal([("Pizza", 3L, 6000L, (long?)9231L), ("Agua", 1L, 500L, (long?)769L)], produtos.Produtos.Select(p => (p.ProdutoNome, p.Quantidade, p.ReceitaCentavos, p.ParticipacaoPontosBase)));
        Assert.Equal((2L, 1000L, (long?)10_000L, (long?)55_000L), (produtos.Anterior.Quantidade, produtos.Anterior.ReceitaCentavos, produtos.Anterior.VariacaoDaQuantidadePontosBase, produtos.Anterior.VariacaoDaReceitaPontosBase));
        var porAgua = await RvAsync<RvPorProduto>(client, t.Dono, PorProdutoRota + "?de=2026-03-09&ate=2026-03-10&ordem=quantidade");
        Assert.Equal("Agua", porAgua.Produtos[1].ProdutoNome);
        var umSo = await RvAsync<RvPorProduto>(client, t.Dono, PorProdutoRota + dia + "&ordem=receita&limite=1");
        Assert.Equal((1, 2, "receita", "Pizza"), (umSo.Produtos.Count, umSo.TotalDeProdutos, umSo.Ordem, umSo.Produtos[0].ProdutoNome));

        // Peak: Tuesday (2) at 12h and 19h on the unit's clock, Sunday-based weekday; the busiest slot is the one that billed more.
        var pico = await RvAsync<RvPico>(client, t.Dono, PicoRota + dia);
        Assert.Equal([(2, 12, 1, 4500L), (2, 19, 1, 2000L)], pico.Celulas.Select(c => (c.DiaDaSemana, c.Hora, c.Comandas, c.TotalCentavos)));
        Assert.Equal((2, 0, 2, 12, 4500L), (pico.Comandas, pico.ComandasSemHorario, pico.Pico!.DiaDaSemana, pico.Pico.Hora, pico.Pico.TotalCentavos));
        Assert.Equal((24, 7, 1, 1), (pico.PorHora.Count, pico.PorDiaDaSemana.Count, pico.PorHora[19].Comandas, pico.PorHora[12].Comandas));
        Assert.Equal(2, pico.PorDiaDaSemana[2].Comandas);

        // Combined filters: waiter, payment method and category narrow every report the same way.
        var doGarcom2 = await RvAsync<RvPorGarcom>(client, t.Dono, $"{PorGarcomRota}{dia}&garcomId={Garcom2:D}");
        Assert.Equal((1, 2000L), (doGarcom2.Comandas, doGarcom2.TotalCentavos));
        var pix = await RvAsync<RvPorProduto>(client, t.Dono, $"{PorProdutoRota}{dia}&metodo=pix");
        Assert.Equal([("Pizza", 2L), ("Agua", 1L)], pix.Produtos.Select(p => (p.ProdutoNome, p.Quantidade)));
        var pixDoGarcom2 = await RvAsync<RvPorProduto>(client, t.Dono, $"{PorProdutoRota}{dia}&metodo=pix&garcomId={Garcom2:D}");
        Assert.Empty(pixDoGarcom2.Produtos);
        var pizzas = await RvAsync<RvPorProduto>(client, t.Dono, $"{PorProdutoRota}{dia}&categoriaId={CatPratos:D}");
        Assert.Equal([("Pizza", 3L)], pizzas.Produtos.Select(p => (p.ProdutoNome, p.Quantidade)));
        var bebidas = await RvAsync<RvPorGarcom>(client, t.Dono, $"{PorGarcomRota}{dia}&categoriaId={CatBebidas:D}");
        Assert.Equal((Garcom, 1, 1L, 500L), (bebidas.Garcons.Single().GarcomId, bebidas.Garcons[0].Comandas, bebidas.Garcons[0].Itens, bebidas.Garcons[0].ReceitaDosItensCentavos));
        var picoPix = await RvAsync<RvPico>(client, t.Dono, $"{PicoRota}{dia}&metodo=dinheiro&garcomId={Garcom2:D}");
        Assert.Equal([(2, 19)], picoPix.Celulas.Select(c => (c.DiaDaSemana, c.Hora)));

        // Both days: the Monday comanda is a different weekday (1) and the previous period is now the two days before.
        var dois = await RvAsync<RvPico>(client, t.Dono, $"{PicoRota}?de=2026-03-09&ate=2026-03-10");
        Assert.Equal((3, 1), (dois.Comandas, dois.Celulas[0].DiaDaSemana));

        // Derived data: emptying the read model and rebuilding gives the same three reports.
        var antes = (await TextAsync(client, t.Dono, PorGarcomRota + dia), await TextAsync(client, t.Dono, PorProdutoRota + dia), await TextAsync(client, t.Dono, PicoRota + dia));
        await RunAsync("DELETE FROM relatorio_comandas");
        await RunAsync("DELETE FROM relatorio_itens_vendidos");
        Assert.Equal(0, (await RvAsync<RvPorGarcom>(client, t.Dono, PorGarcomRota + dia)).Comandas);
        _ = await BodyAsync<RelReconstrucao>(await SendAsync(client, HttpMethod.Post, Reconstruir, t.Dono), HttpStatusCode.OK);
        Assert.Equal(antes, (await TextAsync(client, t.Dono, PorGarcomRota + dia), await TextAsync(client, t.Dono, PorProdutoRota + dia), await TextAsync(client, t.Dono, PicoRota + dia)));
    }

    private static async Task<string> TextAsync(HttpClient client, string token, string path)
    {
        using var response = await GetAsync(client, token, path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync();
    }

    [Fact]
    public async Task The_sales_reports_deny_without_permission_or_session_hide_other_organizations_and_refuse_invalid_filters()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        await SeedMenuAsync();
        _ = await AssembleSalesAsync(client, t.Dono);
        var leitor = await GiveCustomerProfileAsync(api, Mudo, "Leitor de vendas", "relatorio:ver-vendas");
        const string dia = "?de=2026-03-10&ate=2026-03-10";

        // Allowed with the read permission alone; denied (403, no body) to the waiter; 401 without a session.
        Assert.Equal(2, (await RvAsync<RvPorGarcom>(client, leitor, PorGarcomRota + dia)).Comandas);
        foreach (var path in (string[])[PorGarcomRota, PorProdutoRota, PicoRota])
        {
            using var negado = await GetAsync(client, t.Garcom, path);
            using var anonimo = await GetAsync(client, null!, path);
            Assert.Equal((HttpStatusCode.Forbidden, HttpStatusCode.Unauthorized), (negado.StatusCode, anonimo.StatusCode));
            Assert.Empty(await negado.Content.ReadAsStringAsync());
        }

        // Another organization sees nothing of it.
        Assert.Equal((0, 0), ((await RvAsync<RvPorGarcom>(client, t.DonoB, PorGarcomRota + dia)).Comandas, (await RvAsync<RvPorProduto>(client, t.DonoB, PorProdutoRota + dia)).Produtos.Count));
        Assert.Empty((await RvAsync<RvPico>(client, t.DonoB, PicoRota + dia)).Celulas);

        // Invalid: backwards or too long a period, a method that is not a key, an unknown ordering, a category that does not exist.
        foreach (var query in (string[])["?de=2026-03-11&ate=2026-03-10", "?de=2025-01-01&ate=2026-03-10", "?metodo=Pix%20Cartao", $"?categoriaId={Guid.NewGuid():D}", "?de=ontem"])
        {
            foreach (var path in (string[])[PorGarcomRota, PorProdutoRota, PicoRota])
            {
                using var invalida = await GetAsync(client, t.Dono, path + query);
                Assert.Equal(HttpStatusCode.BadRequest, invalida.StatusCode);
            }
        }

        using var ordem = await GetAsync(client, t.Dono, PorProdutoRota + "?ordem=nome");
        Assert.Equal(HttpStatusCode.BadRequest, ordem.StatusCode);
    }

    [Fact]
    public async Task Exporting_needs_both_permissions_is_audited_in_the_same_unit_of_work_and_the_csv_cannot_run_a_formula()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        await SeedMenuAsync();
        var (c1, _) = await AssembleSalesAsync(client, t.Dono);
        await WriteEventAsync(Sold(c1, Line(ProdFormula, "=1+1", 1, 100), Line(Guid.NewGuid(), "Suco; \"grande\"", 1, 300)), new DateTimeOffset(2026, 3, 10, 15, 13, 0, TimeSpan.Zero));
        _ = await BodyAsync<RelReconstrucao>(await SendAsync(client, HttpMethod.Post, Reconstruir, t.Dono), HttpStatusCode.OK);
        const string dia = "&de=2026-03-10&ate=2026-03-10";

        // The export permission alone is not enough, and the permission to see alone cannot export; the waiter holds neither; no session is a 401. None of them is audited.
        var soExporta = await GiveCustomerProfileAsync(api, Garcom2, "Exportador cego", "relatorio:exportar");
        var soVe = await GiveCustomerProfileAsync(api, Mudo, "Leitor de vendas", "relatorio:ver-vendas");
        foreach (var token in (string[])[soExporta, soVe, t.Garcom])
        {
            using var negado = await GetAsync(client, token, $"{ExportarRota}?relatorio=vendas-por-garcom{dia}");
            Assert.Equal(HttpStatusCode.Forbidden, negado.StatusCode);
            Assert.Empty(await negado.Content.ReadAsStringAsync());
        }

        using (var anonimo = await GetAsync(client, null!, $"{ExportarRota}?relatorio=vendas-por-garcom{dia}"))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, anonimo.StatusCode);
        }

        Assert.Equal(0L, await CountAsync("auditoria_registros WHERE acao = 'relatorio:exportar' AND resultado = 'sucesso'"));

        // Invalid exports (an unknown report, a bad ordering, a bad period) are 400 and leave no audit record.
        foreach (var query in (string[])["?relatorio=dre", "?relatorio=vendas-por-produto&ordem=nome", "?relatorio=pico-de-vendas&de=2026-03-11&ate=2026-03-10", ""])
        {
            using var invalida = await GetAsync(client, t.Dono, ExportarRota + query);
            Assert.Equal(HttpStatusCode.BadRequest, invalida.StatusCode);
        }

        Assert.Equal(0L, await CountAsync("auditoria_registros WHERE acao = 'relatorio:exportar' AND resultado = 'sucesso'"));

        // Allowed: the CSV carries the same figures as the report, with names, a decimal comma and the formula defused.
        using var porGarcom = await GetAsync(client, t.Dono, $"{ExportarRota}?relatorio=vendas-por-garcom{dia}");
        Assert.Equal((HttpStatusCode.OK, "text/csv", "vendas-por-garcom_2026-03-10_2026-03-10.csv"), (porGarcom.StatusCode, porGarcom.Content.Headers.ContentType!.MediaType, porGarcom.Content.Headers.ContentDisposition!.FileName));
        var bytes = await porGarcom.Content.ReadAsByteArrayAsync();
        Assert.Equal([0xEF, 0xBB, 0xBF], bytes[..3]);
        var csvGarcom = System.Text.Encoding.UTF8.GetString(bytes[3..]);
        Assert.StartsWith("Garcom;Comandas;Total;Ticket medio;Itens;Receita dos itens\r\n", csvGarcom, StringComparison.Ordinal);
        Assert.Contains("Garcom;1;45,00;45,00;5;49,00\r\n", csvGarcom, StringComparison.Ordinal);
        Assert.Contains("Garcom Dois;1;20,00;20,00;1;20,00\r\n", csvGarcom, StringComparison.Ordinal);
        Assert.EndsWith("Total;2;65,00;32,50;6;69,00\r\n", csvGarcom, StringComparison.Ordinal);

        using var porProduto = await GetAsync(client, t.Dono, $"{ExportarRota}?relatorio=vendas-por-produto&ordem=receita{dia}");
        var csvProduto = await porProduto.Content.ReadAsStringAsync();
        Assert.Contains("\r\n'=1+1;1;1,00;", csvProduto, StringComparison.Ordinal);
        Assert.Contains("\r\n\"Suco; \"\"grande\"\"\";1;3,00;", csvProduto, StringComparison.Ordinal);
        Assert.DoesNotContain("\r\n=1+1", csvProduto, StringComparison.Ordinal);

        using var porPico = await GetAsync(client, t.Dono, $"{ExportarRota}?relatorio=pico-de-vendas{dia}");
        Assert.Contains("\r\nterca;12;1;45,00\r\nterca;19;1;20,00\r\n", await porPico.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        // Having both permissions exports too; every successful export left one audit record with the report and filters, no data of the file.
        var ambos = await GiveCustomerProfileAsync(api, Mudo, "Exportador", "relatorio:exportar");
        using (var feito = await GetAsync(client, ambos, $"{ExportarRota}?relatorio=vendas-por-produto&metodo=pix&garcomId={Garcom:D}&categoriaId={CatPratos:D}{dia}"))
        {
            Assert.Equal(HttpStatusCode.OK, feito.StatusCode);
        }

        Assert.Equal(4L, await CountAsync("auditoria_registros WHERE acao = 'relatorio:exportar' AND resultado = 'sucesso'"));
        var registro = (await QueryAsync(OrgA, UnitA, "SELECT depois::text FROM auditoria_registros WHERE acao = 'relatorio:exportar' AND resultado = 'sucesso' ORDER BY ocorrido_em DESC LIMIT 1", r => r.GetString(0))).Single();
        using var json = JsonDocument.Parse(registro);
        Assert.Equal(("vendas-por-produto", "pix", Garcom.ToString("D"), CatPratos.ToString("D")), (json.RootElement.GetProperty("relatorio").GetString(), json.RootElement.GetProperty("metodo").GetString(), json.RootElement.GetProperty("garcomId").GetString(), json.RootElement.GetProperty("categoriaId").GetString()));
        Assert.DoesNotContain("Pizza", registro, StringComparison.Ordinal);

        // Another organization's owner exports an empty report and audits it in its own chain.
        using var outra = await GetAsync(client, t.DonoB, $"{ExportarRota}?relatorio=vendas-por-garcom{dia}");
        Assert.EndsWith("Receita dos itens\r\nTotal;0;0,00;;0;0,00\r\n", await outra.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(4L, await CountAsync("auditoria_registros WHERE acao = 'relatorio:exportar' AND resultado = 'sucesso'"));
    }
}
