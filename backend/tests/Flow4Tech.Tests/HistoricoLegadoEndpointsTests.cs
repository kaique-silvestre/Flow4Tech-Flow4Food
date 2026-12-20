using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0254: the summarized sales history of the old system (daily totals broken down by product, method and waiter) through the real authenticated routes against PostgreSQL. It lands in its own tables of Relatorios,
/// never as comandas, payments, sale events or audit entries of a sale; the rebuild of the read model keeps it; a day that already has sales is refused; the breakdowns must agree with the day total; the reports
/// that cover an imported period include it and say where it came from, and the ones it cannot feed say they are incomplete.
/// </summary>
public sealed partial class ComandasEndpointsTests
{
    private const string HlRota = "/relatorios/historico-legado/importacao";

    private const string HlCabecalho = "dia;tipo;nome;quantidade;valor\r\n";

    /// <summary>15/11/2025: 3450,00 in the day; each breakdown adds up to it. Pizza, Garcom and Pix exist in the new system; the other names stay as text.</summary>
    private const string HlDia15 = HlCabecalho
        + "15/11/2025;dia;;42;3450,00\r\n"
        + "15/11/2025;produto;Pizza;30;2100,00\r\n"
        + "15/11/2025;produto;Prato Misterioso;45;1350,00\r\n"
        + "15/11/2025;metodo;PIX;;1950,00\r\n"
        + "15/11/2025;metodo;Vale Antigo;3;1500,00\r\n"
        + "15/11/2025;garcom;Garcom;25;2000,00\r\n"
        + "15/11/2025;garcom;Maria do Antigo;17;1450,00\r\n";

    private sealed record HlOrigem(string Origem, int DiasImportados, bool IncluiLegado, bool Completo, string? Motivo);

    private sealed record HlLinha(string Nome, Guid? ReferenciaId, string? Metodo, long Quantidade, long ValorCentavos);

    private sealed record HlDetalhe(long TotalCentavos, int? Comandas, List<HlLinha> PorProduto, List<HlLinha> PorMetodo, List<HlLinha> PorGarcom);

    private sealed record HlDia(string Dia, RelTotais Totais, List<RelMetodo> PorMetodo, HlOrigem Origem, HlDetalhe? Legado);

    private sealed record HlProduto(Guid ProdutoId, string ProdutoNome, long Quantidade, long ReceitaCentavos, string Origem, long QuantidadeLegado, long ReceitaLegadoCentavos);

    private sealed record HlPorProduto(int TotalDeProdutos, long Quantidade, long ReceitaCentavos, HlOrigem Origem, List<HlProduto> Produtos);

    private sealed record HlGarcom(Guid? GarcomId, int Comandas, long TotalCentavos, string Origem, string? Nome, int ComandasLegado, long TotalLegadoCentavos);

    private sealed record HlPorGarcom(int Comandas, long TotalCentavos, HlOrigem Origem, List<HlGarcom> Garcons);

    private sealed record HlComOrigem(HlOrigem Origem);

    private sealed record HlPeriodoDre(HlOrigem Origem);

    private sealed record HlDre(HlPeriodoDre Atual, HlPeriodoDre Anterior);

    private static async Task<HlDia> HlDiaAsync(HttpClient client, string token, string dia) => await BodyAsync<HlDia>(await GetAsync(client, token, $"{VendasDoDia}?dia={dia}"), HttpStatusCode.OK);

    private static async Task<IcPrevia> HlRecusadaAsync(HttpClient client, string token, string csv) =>
        await BodyAsync<IcPrevia>(await SendAsync(client, HttpMethod.Post, HlRota, token, IcAplicar(Guid.NewGuid(), csv)), HttpStatusCode.UnprocessableEntity);

    [Fact]
    public async Task The_summarized_history_is_imported_as_its_own_totals_never_as_sales_and_the_day_report_says_where_it_came_from()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        await SeedMenuAsync();
        var eventosAntes = await CountAsync("outbox_eventos");
        var auditoriaAntes = await CountAsync("auditoria_registros");

        var modelo = await BodyAsync<Dictionary<string, JsonElement>>(await SendAsync(client, HttpMethod.Get, HlRota + "/modelo", t.Dono), HttpStatusCode.OK);
        Assert.Equal(["dia", "tipo", "nome", "quantidade", "valor"], modelo["colunas"].EnumerateArray().Select(c => c.GetString()));

        // The preview reads and plans every row and writes NOTHING (no day, no import record, no audit entry).
        var previa = await BodyAsync<IcPrevia>(await SendAsync(client, HttpMethod.Post, HlRota + "/previa", t.Dono, IcArquivo(HlDia15)), HttpStatusCode.OK);
        Assert.True(previa.Valida);
        Assert.Equal(new IcResumo(7, 0, 0, 345_000), previa.Resumo);
        Assert.Equal(["15/11/2025", "15/11/2025 · Pizza"], previa.Itens.Take(2).Select(i => i.Chave));
        Assert.Equal((0L, 0L, 0L), (await CountAsync("relatorio_legado_dias"), await CountAsync("relatorio_legado_linhas"), await CountAsync("importacoes_cadastros")));

        var id = Guid.NewGuid();
        Assert.Equal(new IcResumo(7, 0, 0, 345_000), await IcApplyAsync(client, t.Dono, HlRota, HlDia15, id: id));

        // Its own tables hold exactly the sheet, in cents; the ONE audit entry carries counts only (no name, no figure of the sheet).
        Assert.Equal((1L, 6L), (await CountAsync("relatorio_legado_dias WHERE total_centavos = 345000 AND comandas = 42"), await CountAsync("relatorio_legado_linhas")));
        Assert.Equal(1L, await CountAsync($"auditoria_registros WHERE acao = 'relatorio:importar-historico' AND resultado = 'sucesso' AND objeto_id = '{id:D}'"));
        Assert.Equal(auditoriaAntes + 1, await CountAsync("auditoria_registros"));
        Assert.Equal(0L, await CountAsync("auditoria_registros WHERE depois::text LIKE '%Maria%' OR depois::text LIKE '%Pizza%'"));

        // It is NOT a sale: no comanda, no payment, no sales event, nothing in the read model of the sales.
        Assert.Equal((0L, 0L, 0L, 0L), (await CountAsync("comandas"), await CountAsync("pagamentos"), await CountAsync("relatorio_vendas_dia"), await CountAsync("relatorio_comandas")));
        Assert.Equal(eventosAntes, await CountAsync("outbox_eventos"));

        // The day report answers the old system's day, marked as legacy, with the breakdowns as separate views (never summed with the total or each other).
        var dia = await HlDiaAsync(client, t.Dono, "2025-11-15");
        Assert.Equal(new HlOrigem("legado", 1, true, true, null), dia.Origem);
        Assert.Equal((345_000L, 42, 0L), (dia.Totais.AplicadoCentavos, dia.Totais.ComandasFechadas, dia.Totais.EstornadoCentavos));
        Assert.Empty(dia.PorMetodo);
        var legado = dia.Legado!;
        Assert.Equal((345_000L, (int?)42), (legado.TotalCentavos, legado.Comandas));
        Assert.Equal([("Pizza", ProdPizza, 30L, 210_000L), ("Prato Misterioso", null, 45L, 135_000L)], legado.PorProduto.Select(l => (l.Nome, l.ReferenciaId, l.Quantidade, l.ValorCentavos)).OrderByDescending(l => l.Item4));
        Assert.Equal(("PIX", "pix", 195_000L), legado.PorMetodo.Select(l => (l.Nome, l.Metodo, l.ValorCentavos)).First());
        Assert.Equal(("Vale Antigo", null), (legado.PorMetodo[1].Nome, legado.PorMetodo[1].ReferenciaId?.ToString()));
        Assert.Equal([("Garcom", (Guid?)Garcom), ("Maria do Antigo", null)], legado.PorGarcom.Select(l => (l.Nome, l.ReferenciaId)));
        Assert.All(new[] { legado.PorProduto, legado.PorMetodo, legado.PorGarcom }, view => Assert.Equal(345_000L, view.Sum(l => l.ValorCentavos)));

        // A day with nothing imported is "novo" with no legacy block.
        var vazio = await HlDiaAsync(client, t.Dono, "2025-11-14");
        Assert.Equal(new HlOrigem("novo", 0, false, true, null), vazio.Origem);
        Assert.Null(vazio.Legado);

        // The same id with the same file answers the first result; another file under the id is refused; a new id with the same file writes nothing.
        var repetida = await BodyAsync<IcAplicada>(await SendAsync(client, HttpMethod.Post, HlRota, t.Dono, IcAplicar(id, HlDia15)), HttpStatusCode.OK);
        Assert.True(repetida.JaAplicada);
        await IcExpectCodeAsync(await SendAsync(client, HttpMethod.Post, HlRota, t.Dono, IcAplicar(id, HlCabecalho + "16/11/2025;dia;;;10,00\r\n")), HttpStatusCode.Conflict, "importacao-id-reutilizado");
        Assert.Equal(new IcResumo(0, 0, 7, 0), await IcApplyAsync(client, t.Dono, HlRota, HlDia15, HttpStatusCode.OK));
        Assert.Equal((1L, 6L, 1L), (await CountAsync("relatorio_legado_dias"), await CountAsync("relatorio_legado_linhas"), await CountAsync("importacoes_cadastros")));

        // The same day with other numbers is refused (undo the earlier import first); nothing changed.
        var outros = await HlRecusadaAsync(client, t.Dono, HlCabecalho + "15/11/2025;dia;;42;3450,01\r\n");
        Assert.Equal([(2, "dia")], outros.Erros.Select(e => (e.Linha, e.Coluna)));
        Assert.Equal(1L, await CountAsync("relatorio_legado_dias WHERE total_centavos = 345000"));
    }

    [Fact]
    public async Task A_breakdown_that_does_not_add_up_is_reported_by_line_and_never_adjusted_and_every_wrong_row_refuses_the_whole_sheet()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var amanha = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(2).ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture);

        // Products add up to 3450,00 less 1 cent; the waiters add up; only the products are told, on the line of the day, with the sums and the lines that were added.
        var csv = HlCabecalho
            + "15/11/2025;dia;;42;3450,00\r\n"
            + "15/11/2025;produto;Pizza;30;2100,00\r\n"
            + "15/11/2025;produto;Suco;45;1349,99\r\n"
            + "15/11/2025;garcom;Garcom;25;3450,00\r\n";
        var previa = await BodyAsync<IcPrevia>(await SendAsync(client, HttpMethod.Post, HlRota + "/previa", t.Dono, IcArquivo(csv)), HttpStatusCode.OK);
        Assert.False(previa.Valida);
        var erro = Assert.Single(previa.Erros);
        Assert.Equal((2, "valor"), (erro.Linha, erro.Coluna));
        Assert.Contains("produtos", erro.Mensagem, StringComparison.Ordinal);
        Assert.Contains("R$ 3.449,99", erro.Mensagem, StringComparison.Ordinal);
        Assert.Contains("R$ 3.450,00", erro.Mensagem, StringComparison.Ordinal);
        Assert.Contains("linhas 3, 4", erro.Mensagem, StringComparison.Ordinal);

        // Applying it is a 422 with the same report; nothing is written, not even the part that agrees.
        var recusada = await HlRecusadaAsync(client, t.Dono, csv);
        Assert.Equal([(2, "valor")], recusada.Erros.Select(e => (e.Linha, e.Coluna)));
        Assert.Equal((0L, 0L, 0L, 0L), (await CountAsync("relatorio_legado_dias"), await CountAsync("relatorio_legado_linhas"), await CountAsync("importacoes_cadastros"), await CountAsync("auditoria_registros WHERE acao = 'relatorio:importar-historico'")));

        // Each kind of wrong cell answers with its own line and column (a bad date, an amount with a thousands dot, a product without quantity, an unknown type); the sheet is refused whole.
        var celulas = HlCabecalho
            + "31/02/2025;dia;;;1,00\r\n"
            + "18/11/2025;dia;;;1.250,00\r\n"
            + "18/11/2025;produto;Pizza;;1,00\r\n"
            + "18/11/2025;quilo;Pizza;1;1,00\r\n";
        var erros = (await BodyAsync<IcPrevia>(await SendAsync(client, HttpMethod.Post, HlRota + "/previa", t.Dono, IcArquivo(celulas)), HttpStatusCode.OK)).Erros;
        Assert.Equal([(2, "dia"), (3, "valor"), (4, "quantidade"), (5, "tipo")], erros.Select(e => (e.Linha, e.Coluna)));
        Assert.All(erros, e => Assert.False(string.IsNullOrWhiteSpace(e.Mensagem)));

        // Once every cell reads, the shape of the sheet is checked: a breakdown of a day without its total, a day told twice and a name repeated inside a breakdown.
        var forma = HlCabecalho
            + "16/11/2025;produto;Pizza;1;10,00\r\n"
            + "17/11/2025;dia;;;10,00\r\n"
            + "17/11/2025;dia;;;10,00\r\n"
            + "17/11/2025;produto;Pizza;1;10,00\r\n"
            + "17/11/2025;produto;PIZZA;1;5,00\r\n";
        var estrutura = (await BodyAsync<IcPrevia>(await SendAsync(client, HttpMethod.Post, HlRota + "/previa", t.Dono, IcArquivo(forma)), HttpStatusCode.OK)).Erros;
        Assert.Equal([(2, "dia"), (4, "dia"), (6, "nome")], estrutura.Select(e => (e.Linha, e.Coluna)));

        // A day that is not over is refused on its line once the sheet is otherwise valid.
        var hoje = await HlRecusadaAsync(client, t.Dono, HlCabecalho + $"{amanha};dia;;;1,00\r\n");
        Assert.Equal([(2, "dia")], hoje.Erros.Select(e => (e.Linha, e.Coluna)));
        Assert.Equal(0L, await CountAsync("relatorio_legado_dias"));
    }

    [Fact]
    public async Task A_day_that_already_has_sales_in_the_new_system_is_refused_and_never_added_to_them()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        await SeedMenuAsync();
        _ = await AssembleSalesAsync(client, t.Dono);
        var vendasAntes = await SalesAsync(client, t.Dono, "?dia=2026-03-10");

        var recusada = await HlRecusadaAsync(client, t.Dono, HlCabecalho + "10/03/2026;dia;;;99,00\r\n08/03/2026;dia;;;50,00\r\n");
        var erro = Assert.Single(recusada.Erros);
        Assert.Equal((2, "dia"), (erro.Linha, erro.Coluna));
        Assert.Contains("vendas no sistema novo", erro.Mensagem, StringComparison.Ordinal);
        Assert.Equal(0L, await CountAsync("relatorio_legado_dias"));

        // The day before the sales is fine, and the day with sales keeps answering only the new system's figures.
        Assert.Equal(new IcResumo(1, 0, 0, 5000), await IcApplyAsync(client, t.Dono, HlRota, HlCabecalho + "08/03/2026;dia;;;50,00\r\n"));
        var depois = await SalesAsync(client, t.Dono, "?dia=2026-03-10");
        Assert.Equal((vendasAntes.Totais.LiquidoCentavos, vendasAntes.Totais.ComandasFechadas), (depois.Totais.LiquidoCentavos, depois.Totais.ComandasFechadas));
        Assert.Equal("novo", (await HlDiaAsync(client, t.Dono, "2026-03-10")).Origem.Origem);
    }

    [Fact]
    public async Task Rebuilding_the_read_model_does_not_erase_the_imported_history_and_undoing_removes_exactly_what_the_import_created()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        await SeedMenuAsync();
        var primeira = Guid.NewGuid();
        Assert.Equal(new IcResumo(7, 0, 0, 345_000), await IcApplyAsync(client, t.Dono, HlRota, HlDia15, id: primeira));
        _ = await AssembleSalesAsync(client, t.Dono);

        // The rebuild empties the read model of the sales and replays the events: the imported days and lines are still there, unchanged.
        _ = await BodyAsync<RelReconstrucao>(await SendAsync(client, HttpMethod.Post, Reconstruir, t.Dono), HttpStatusCode.OK);
        Assert.Equal((1L, 6L), (await CountAsync("relatorio_legado_dias WHERE total_centavos = 345000"), await CountAsync("relatorio_legado_linhas")));
        Assert.Equal(345_000L, (await HlDiaAsync(client, t.Dono, "2025-11-15")).Totais.AplicadoCentavos);

        // Any import of the history can be undone (once), not only the newest: the older one goes first and takes only its own day.
        var (segunda, primeira2) = (Guid.NewGuid(), Guid.NewGuid());
        Assert.Equal(new IcResumo(1, 0, 0, 1000), await IcApplyAsync(client, t.Dono, HlRota, HlCabecalho + "16/11/2025;dia;;;10,00\r\n", id: segunda));
        Assert.Equal(1, (await BodyAsync<IcDesfeita>(await SendAsync(client, HttpMethod.Post, $"{HlRota}/{primeira}/desfazer", t.Dono), HttpStatusCode.OK)).Revertidos);
        Assert.Equal((1L, 0L), (await CountAsync("relatorio_legado_dias"), await CountAsync("relatorio_legado_linhas")));
        _ = await IcApplyAsync(client, t.Dono, HlRota, HlDia15, id: primeira2);
        Assert.Equal(1, (await BodyAsync<IcDesfeita>(await SendAsync(client, HttpMethod.Post, $"{HlRota}/{segunda}/desfazer", t.Dono), HttpStatusCode.OK)).Revertidos);
        Assert.Equal((1L, 6L), (await CountAsync("relatorio_legado_dias"), await CountAsync("relatorio_legado_linhas")));
        await IcExpectCodeAsync(await SendAsync(client, HttpMethod.Post, $"{HlRota}/{segunda}/desfazer", t.Dono), HttpStatusCode.Conflict, "importacao-ja-desfeita");
        await IcExpectCodeAsync(await SendAsync(client, HttpMethod.Post, $"{HlRota}/{Guid.NewGuid()}/desfazer", t.Dono), HttpStatusCode.NotFound, "importacao-nao-encontrada");

        Assert.Equal(1, (await BodyAsync<IcDesfeita>(await SendAsync(client, HttpMethod.Post, $"{HlRota}/{primeira2}/desfazer", t.Dono), HttpStatusCode.OK)).Revertidos);
        Assert.Equal((0L, 0L), (await CountAsync("relatorio_legado_dias"), await CountAsync("relatorio_legado_linhas")));
        Assert.Equal(3L, await CountAsync("auditoria_registros WHERE acao = 'relatorio:desfazer-importacao-historico' AND resultado = 'sucesso'"));
        Assert.Equal("novo", (await HlDiaAsync(client, t.Dono, "2025-11-15")).Origem.Origem);

        // The days the sales report still answers after undoing are the new system's only.
        Assert.Equal(6500L, (await SalesAsync(client, t.Dono, "?dia=2026-03-10")).Totais.LiquidoCentavos);
    }

    [Fact]
    public async Task The_sales_reports_that_cover_an_imported_period_include_it_with_its_origin_and_a_filter_that_cannot_cut_it_says_so()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        await SeedMenuAsync();
        _ = await AssembleSalesAsync(client, t.Dono);
        _ = await IcApplyAsync(client, t.Dono, HlRota, HlDia15, id: Guid.NewGuid());
        const string periodo = "?de=2025-11-15&ate=2026-03-10";

        // By product: the product both systems sold is ONE line (misto) with the legacy part visible; a name that matched nothing is a line of its own, with the empty id.
        var produtos = await RvAsync<HlPorProduto>(client, t.Dono, PorProdutoRota + periodo + "&ordem=receita");
        Assert.Equal(new HlOrigem("misto", 1, true, true, null), produtos.Origem);
        Assert.Equal((3, 81L, 352_500L), (produtos.TotalDeProdutos, produtos.Quantidade, produtos.ReceitaCentavos));
        Assert.Equal(
            [("Pizza", ProdPizza, 33L, 216_000L, "misto", 30L, 210_000L), ("Prato Misterioso", Guid.Empty, 45L, 135_000L, "legado", 45L, 135_000L), ("Agua", ProdAgua, 3L, 1500L, "novo", 0L, 0L)],
            produtos.Produtos.Select(p => (p.ProdutoNome, p.ProdutoId, p.Quantidade, p.ReceitaCentavos, p.Origem, p.QuantidadeLegado, p.ReceitaLegadoCentavos)));

        // By waiter: the same account is one line; the legacy waiter with no account keeps the name as text; the totals are the sum of the lines of THIS view only.
        var garcons = await RvAsync<HlPorGarcom>(client, t.Dono, PorGarcomRota + periodo);
        Assert.Equal(new HlOrigem("misto", 1, true, true, null), garcons.Origem);
        Assert.Equal((45, 352_500L), (garcons.Comandas, garcons.TotalCentavos));
        Assert.Equal(
            [((Guid?)Garcom, 27, 205_500L, "misto", (string?)null, 25, 200_000L), (null, 17, 145_000L, "legado", "Maria do Antigo", 17, 145_000L), (Garcom2, 1, 2000L, "novo", null, 0, 0L)],
            garcons.Garcons.Select(g => (g.GarcomId, g.Comandas, g.TotalCentavos, g.Origem, g.Nome, g.ComandasLegado, g.TotalLegadoCentavos)));

        // A period with no imported day is exactly the report it always was: new, complete, no legacy line.
        var soNovo = await RvAsync<HlPorProduto>(client, t.Dono, PorProdutoRota + "?de=2026-03-10&ate=2026-03-10");
        Assert.Equal(new HlOrigem("novo", 0, false, true, null), soNovo.Origem);
        Assert.DoesNotContain(soNovo.Produtos, p => p.QuantidadeLegado > 0);

        // The comparison with the previous period carries the legacy figures of that period too ("same days of last year"), with its own origin.
        var anterior = await RvAsync<JsonElement>(client, t.Dono, PorProdutoRota + "?de=2025-11-16&ate=2025-11-16");
        Assert.Equal(("legado", 345_000L), (anterior.GetProperty("anterior").GetProperty("origem").GetProperty("origem").GetString(), anterior.GetProperty("anterior").GetProperty("receitaCentavos").GetInt64()));

        // A filter by waiter, method or category cannot cut the daily totals: the legacy days are NOT in the figures and the answer says why.
        var doGarcom = await RvAsync<HlPorProduto>(client, t.Dono, $"{PorProdutoRota}{periodo}&garcomId={Garcom:D}");
        Assert.Equal(new HlOrigem("novo", 1, false, false, "filtro"), doGarcom.Origem);
        Assert.DoesNotContain(doGarcom.Produtos, p => p.Origem != "novo");
        var pix = await RvAsync<HlPorGarcom>(client, t.Dono, $"{PorGarcomRota}{periodo}&metodo=pix");
        Assert.Equal(new HlOrigem("novo", 1, false, false, "filtro"), pix.Origem);
        var porOperador = await BodyAsync<HlDia>(await GetAsync(client, t.Dono, $"{VendasDoDia}?dia=2025-11-15&metodo=pix"), HttpStatusCode.OK);
        Assert.Equal((new HlOrigem("novo", 1, false, false, "filtro"), 0L), (porOperador.Origem, porOperador.Totais.AplicadoCentavos));

        // The CSV carries the origin column only when the history is inside the figures, and the legacy waiter by the name it had.
        using var csv = await GetAsync(client, t.Dono, $"{ExportarRota}?relatorio=vendas-por-garcom&de=2025-11-15&ate=2026-03-10");
        var texto = await csv.Content.ReadAsStringAsync();
        Assert.Contains("Receita dos itens;Origem\r\n", texto, StringComparison.Ordinal);
        Assert.Contains("Maria do Antigo;17;1450,00;85,29;0;0,00;legado\r\n", texto, StringComparison.Ordinal);
        Assert.EndsWith("Total;45;3525,00;78,33;6;75,00;misto\r\n", texto, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_reports_the_old_summary_cannot_feed_say_the_period_is_incomplete_instead_of_showing_it_as_whole()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        _ = await IcApplyAsync(client, t.Dono, HlRota, HlDia15, id: Guid.NewGuid());
        var incompleto = new HlOrigem("novo", 1, false, false, "legado-sem-dados");
        var completo = new HlOrigem("novo", 0, false, true, null);

        // Cash closing, CMV and DRE do not receive the legacy figures and say so; a period without imported days is complete.
        Assert.Equal(incompleto, (await RvAsync<HlComOrigem>(client, t.Dono, "/relatorios/fechamento-de-caixa?de=2025-11-14&ate=2025-11-16")).Origem);
        Assert.Equal(incompleto, (await RvAsync<HlComOrigem>(client, t.Dono, "/relatorios/cmv-por-produto?de=2025-11-14&ate=2025-11-16")).Origem);
        var dre = await RvAsync<HlDre>(client, t.Dono, "/relatorios/dre?de=2025-11-15&ate=2025-11-15");
        Assert.Equal((incompleto, completo), (dre.Atual.Origem, dre.Anterior.Origem));
        var dreDepois = await RvAsync<HlDre>(client, t.Dono, "/relatorios/dre?de=2025-11-16&ate=2025-11-16");
        Assert.Equal((completo, incompleto), (dreDepois.Atual.Origem, dreDepois.Anterior.Origem));
        Assert.Equal(completo, (await RvAsync<HlComOrigem>(client, t.Dono, "/relatorios/fechamento-de-caixa?de=2025-12-01&ate=2025-12-02")).Origem);
        Assert.Equal(0L, (await RvAsync<JsonElement>(client, t.Dono, "/relatorios/dre?de=2025-11-15&ate=2025-11-15")).GetProperty("atual").GetProperty("receitaBrutaCentavos").GetInt64());
    }

    [Fact]
    public async Task Importing_needs_its_own_permission_and_one_organization_never_sees_or_undoes_the_history_of_the_other()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var soVe = await GiveCustomerProfileAsync(api, Mudo, "Leitor de vendas", "relatorio:ver-vendas");

        // Denied (403, no body) to the waiter and to someone who only reads the reports, on every route of the import; 401 without a session; nothing is written.
        foreach (var token in (string[])[t.Garcom, soVe])
        {
            using var modelo = await SendAsync(client, HttpMethod.Get, HlRota + "/modelo", token);
            using var previa = await SendAsync(client, HttpMethod.Post, HlRota + "/previa", token, IcArquivo(HlDia15));
            using var aplicar = await SendAsync(client, HttpMethod.Post, HlRota, token, IcAplicar(Guid.NewGuid(), HlDia15));
            using var desfazer = await SendAsync(client, HttpMethod.Post, $"{HlRota}/{Guid.NewGuid()}/desfazer", token);
            foreach (var r in new[] { modelo, previa, aplicar, desfazer })
            {
                Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
                Assert.Empty(await r.Content.ReadAsStringAsync());
            }
        }

        using (var anonimo = await SendAsync(client, HttpMethod.Post, HlRota, null!, IcAplicar(Guid.NewGuid(), HlDia15)))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, anonimo.StatusCode);
        }

        Assert.Equal((0L, 0L, 0L), (await CountAsync("relatorio_legado_dias"), await CountAsync("importacoes_cadastros"), await CountAsync("auditoria_registros WHERE acao LIKE 'relatorio:%historico%'")));

        // Allowed with the permission alone (it does not need to read the reports to import).
        var importador = await GiveCustomerProfileAsync(api, Garcom2, "Importador do historico", "relatorio:importar-historico");
        var id = Guid.NewGuid();
        Assert.Equal(new IcResumo(7, 0, 0, 345_000), await IcApplyAsync(client, importador, HlRota, HlDia15, id: id));
        using (var soImportaNaoLe = await GetAsync(client, importador, $"{VendasDoDia}?dia=2025-11-15"))
        {
            Assert.Equal(HttpStatusCode.Forbidden, soImportaNaoLe.StatusCode);
        }

        // The other organization sees none of it, cannot undo it (404, as if it did not exist) and imports the same days on its own, separately.
        var deB = await HlDiaAsync(client, t.DonoB, "2025-11-15");
        Assert.Equal((new HlOrigem("novo", 0, false, true, null), 0L), (deB.Origem, deB.Totais.AplicadoCentavos));
        await IcExpectCodeAsync(await SendAsync(client, HttpMethod.Post, $"{HlRota}/{id}/desfazer", t.DonoB), HttpStatusCode.NotFound, "importacao-nao-encontrada");
        Assert.Equal(new IcResumo(1, 0, 0, 777), await IcApplyAsync(client, t.DonoB, HlRota, HlCabecalho + "15/11/2025;dia;;;7,77\r\n"));
        Assert.Equal((1L, 1L), (await CountAsync("relatorio_legado_dias WHERE total_centavos = 345000"), (await QueryAsync(OrgB, UnitB, "SELECT COUNT(*) FROM relatorio_legado_dias WHERE total_centavos = 777", r => r.GetInt64(0))).Single()));
        Assert.Equal((0L, 345_000L), ((await QueryAsync(OrgB, UnitB, "SELECT COUNT(*) FROM relatorio_legado_dias WHERE total_centavos = 345000", r => r.GetInt64(0))).Single(), (await HlDiaAsync(client, t.Dono, "2025-11-15")).Totais.AplicadoCentavos));
        Assert.Equal(777L, (await HlDiaAsync(client, t.DonoB, "2025-11-15")).Totais.AplicadoCentavos);
    }
}
