using System.Net;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Kernel;
using Npgsql;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0254 fix 1: an imported day without breakdown lines, without the number of comandas or with sales of its own in the new system is never presented as complete or added twice; any import of the history
/// can be undone at any time and the old ones can be listed; the reports an imported day can fall in (peak, comandas history, losses, dashboard) declare the period incomplete.
/// </summary>
public sealed partial class ComandasEndpointsTests
{
    private const string HlImportacoes = "/relatorios/historico-legado/importacoes";

    private sealed record FxOrigem(string Origem, int DiasImportados, bool IncluiLegado, bool Completo, string? Motivo, List<string>? Motivos, List<string>? DiasEmConflito);

    private sealed record FxLegado(long TotalCentavos, int? Comandas, List<string>? SemAbertura);

    private sealed record FxTotais(long AplicadoCentavos, int ComandasFechadas, long? TicketMedioCentavos);

    private sealed record FxDia(FxTotais Totais, FxOrigem Origem, FxLegado? Legado);

    private sealed record FxLinhaProduto(string ProdutoNome, long Quantidade, string Origem);

    private sealed record FxPorProduto(long Quantidade, long ReceitaCentavos, FxOrigem Origem, List<FxLinhaProduto> Produtos);

    private sealed record FxLinhaGarcom(Guid? GarcomId, string? Nome, int Comandas, long TotalCentavos, long? TicketMedioCentavos, string Origem);

    private sealed record FxPorGarcom(int Comandas, long TotalCentavos, long? TicketMedioCentavos, FxOrigem Origem, List<FxLinhaGarcom> Garcons);

    private sealed record FxComOrigem(FxOrigem Origem);

    private sealed record FxImportacao(Guid Id, DateTimeOffset CriadoEm, Guid CriadoPor, string? CriadoPorNome, Guid UnidadeId, string? UnidadeNome, string PrimeiroDia, string UltimoDia, int Dias, long TotalCentavos, bool Desfeita, DateTimeOffset? DesfeitaEm);

    private sealed record FxImportacoes(List<FxImportacao> Importacoes);

    private static async Task<FxDia> FxDiaAsync(HttpClient client, string token, string dia) => await BodyAsync<FxDia>(await GetAsync(client, token, $"{VendasDoDia}?dia={dia}"), HttpStatusCode.OK);

    /// <summary>The imports are made three days older (the owner credential: the application one may only mark an import undone).</summary>
    private async Task EnvelhecerImportacoesAsync()
    {
        await using var source = NpgsqlDataSource.Create(_ownerConnection);
        await using var tx = await new TenantDatabase(source).BeginAsync(new OrganizationContext(OrgA, UnitA));
        await using var command = new NpgsqlCommand("UPDATE importacoes_cadastros SET criado_em = criado_em - interval '3 days'", tx.Connection, tx.Transaction);
        _ = await command.ExecuteNonQueryAsync();
        await tx.CommitAsync();
    }

    private static string FxHoje(int diasAtras) => DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-diasAtras).ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public async Task A_day_without_the_lines_of_a_view_makes_that_view_incomplete_and_a_day_without_comandas_has_no_average_ticket()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        await SeedMenuAsync();

        // 15/11 has only its total and the number of comandas; 16/11 has every breakdown; 20/11 has money but no number of comandas anywhere; 21/11 has 4 comandas.
        var csv = HlCabecalho
            + "15/11/2025;dia;;42;3450,00\r\n"
            + "16/11/2025;dia;;10;1000,00\r\n16/11/2025;produto;Pizza;5;1000,00\r\n16/11/2025;metodo;Pix;;1000,00\r\n16/11/2025;garcom;Garcom;10;1000,00\r\n"
            + "20/11/2025;dia;;;500,00\r\n20/11/2025;garcom;Garcom Dois;;500,00\r\n"
            + "21/11/2025;dia;;4;100,00\r\n";
        _ = await IcApplyAsync(client, t.Dono, HlRota, csv);

        // Sales of the day: the total is there but the views the sheet did not give are told, and the day is not complete.
        var soTotal = await FxDiaAsync(client, t.Dono, "2025-11-15");
        Assert.Equal((345_000L, (long?)8214L), (soTotal.Totais.AplicadoCentavos, soTotal.Totais.TicketMedioCentavos));
        Assert.Equal((false, "sem-abertura"), (soTotal.Origem.Completo, soTotal.Origem.Motivo));
        Assert.Equal(["produto", "metodo", "garcom"], soTotal.Legado!.SemAbertura);
        var completo = await FxDiaAsync(client, t.Dono, "2025-11-16");
        Assert.Equal((true, (string?)null), (completo.Origem.Completo, completo.Origem.Motivo));
        Assert.Empty(completo.Legado!.SemAbertura ?? []);

        // By product over days 15 and 16: only one of the two imported days has product lines, so the product view says it is incomplete (and still counts what it has).
        var produtos = await RvAsync<FxPorProduto>(client, t.Dono, PorProdutoRota + "?de=2025-11-15&ate=2025-11-16");
        Assert.Equal((true, false, "sem-abertura", 2), (produtos.Origem.IncluiLegado, produtos.Origem.Completo, produtos.Origem.Motivo, produtos.Origem.DiasImportados));
        Assert.Equal((5L, 100_000L), (produtos.Quantidade, produtos.ReceitaCentavos));
        var soCompleto = await RvAsync<FxPorProduto>(client, t.Dono, PorProdutoRota + "?de=2025-11-16&ate=2025-11-16");
        Assert.True(soCompleto.Origem.Completo);
        var garconsSemLinhas = await RvAsync<FxPorGarcom>(client, t.Dono, PorGarcomRota + "?de=2025-11-15&ate=2025-11-15");
        Assert.Equal((false, "sem-abertura"), (garconsSemLinhas.Origem.Completo, garconsSemLinhas.Origem.Motivo));

        // Money with no number of comandas: no average ticket (the money is never divided by only the new comandas) and the day says why.
        var semComandas = await FxDiaAsync(client, t.Dono, "2025-11-20");
        Assert.Equal((50_000L, (long?)null), (semComandas.Totais.AplicadoCentavos, semComandas.Totais.TicketMedioCentavos));
        Assert.Contains("sem-comandas", semComandas.Origem.Motivos ?? []);
        Assert.False(semComandas.Origem.Completo);
        var comComandas = await FxDiaAsync(client, t.Dono, "2025-11-21");
        Assert.Equal((10_000L, (long?)2500L), (comComandas.Totais.AplicadoCentavos, comComandas.Totais.TicketMedioCentavos));

        // By waiter: the waiter line that came from a sheet without comandas has no ticket and the report says "sem-comandas"; the day with a count keeps its ticket.
        var garcons = await RvAsync<FxPorGarcom>(client, t.Dono, PorGarcomRota + "?de=2025-11-20&ate=2025-11-20");
        Assert.Equal((null, false, "sem-comandas"), (garcons.TicketMedioCentavos, garcons.Origem.Completo, garcons.Origem.Motivo));
        Assert.All(garcons.Garcons, g => Assert.Null(g.TicketMedioCentavos));
        var garconsComContagem = await RvAsync<FxPorGarcom>(client, t.Dono, PorGarcomRota + "?de=2025-11-16&ate=2025-11-16");
        Assert.Equal((true, (long?)100_00L), (garconsComContagem.Origem.Completo, garconsComContagem.TicketMedioCentavos));
    }

    [Fact]
    public async Task A_day_with_an_imported_total_and_sales_of_its_own_counts_only_the_new_sales_and_declares_the_conflict_after_a_late_event_and_after_a_rebuild()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        await SeedMenuAsync();
        _ = await IcApplyAsync(client, t.Dono, HlRota, HlCabecalho + "12/11/2025;dia;;3;210,00\r\n12/11/2025;produto;Pizza;7;210,00\r\n14/11/2025;dia;;3;90,00\r\n14/11/2025;produto;Pizza;3;90,00\r\n");

        // A late event of the new system lands on the imported day (the import happened first).
        var comanda = Guid.NewGuid();
        var quando = new DateTimeOffset(2025, 11, 12, 15, 0, 0, TimeSpan.Zero);
        await WriteEventAsync(Opened(comanda, 1, Garcom), quando, aindaNaoEntregue: true);
        await WriteEventAsync(Paid(Guid.NewGuid(), comanda, 3000, "pix", DonoA), quando.AddMinutes(10), aindaNaoEntregue: true);
        await WriteEventAsync(Closed(comanda, 1, 3000, DonoA), quando.AddMinutes(12), aindaNaoEntregue: true);
        await WaitUntilAsync(async () => await CountAsync("relatorio_comandas WHERE estado = 'fechada'") == 1 && await CountAsync("relatorio_vendas_dia") == 1);

        async Task AssertConflictAsync()
        {
            // The day answers the new sales alone, never the sum with the imported total, and says which day conflicts.
            var dia = await FxDiaAsync(client, t.Dono, "2025-11-12");
            Assert.Equal((3000L, 1), (dia.Totais.AplicadoCentavos, dia.Totais.ComandasFechadas));
            Assert.Null(dia.Legado);
            Assert.Equal(("novo", false, false, "dia-em-conflito", 1), (dia.Origem.Origem, dia.Origem.IncluiLegado, dia.Origem.Completo, dia.Origem.Motivo, dia.Origem.DiasImportados));
            Assert.Equal(["2025-11-12"], dia.Origem.DiasEmConflito);

            // A period with the conflicting day and a clean imported day: the clean one counts, the conflicting one does not ("misto": days of both sources), and the affected day is listed.
            var produtos = await RvAsync<FxPorProduto>(client, t.Dono, PorProdutoRota + "?de=2025-11-12&ate=2025-11-14");
            Assert.Equal((3L, 9000L), (produtos.Quantidade, produtos.ReceitaCentavos));
            Assert.Equal(("misto", false, "dia-em-conflito", 2), (produtos.Origem.Origem, produtos.Origem.Completo, produtos.Origem.Motivo, produtos.Origem.DiasImportados));
            Assert.Equal(["2025-11-12"], produtos.Origem.DiasEmConflito);
            var garcons = await RvAsync<FxPorGarcom>(client, t.Dono, PorGarcomRota + "?de=2025-11-12&ate=2025-11-12");
            Assert.Equal((1, 3000L, false, "dia-em-conflito"), (garcons.Comandas, garcons.TotalCentavos, garcons.Origem.Completo, garcons.Origem.Motivo));
        }

        await AssertConflictAsync();

        // The rebuild replays the events and changes nothing about it: the import stays, is still not added, and is still declared.
        _ = await BodyAsync<RelReconstrucao>(await SendAsync(client, HttpMethod.Post, Reconstruir, t.Dono), HttpStatusCode.OK);
        Assert.Equal(2L, await CountAsync("relatorio_legado_dias"));
        await AssertConflictAsync();
    }

    [Fact]
    public async Task Any_import_of_the_history_can_be_undone_at_any_time_and_the_old_ones_can_be_listed_under_the_same_permission()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var primeira = Guid.NewGuid();
        var segunda = Guid.NewGuid();
        _ = await IcApplyAsync(client, t.Dono, HlRota, HlCabecalho + "14/11/2025;dia;;1;10,00\r\n15/11/2025;dia;;1;20,00\r\n", id: primeira);
        _ = await IcApplyAsync(client, t.Dono, HlRota, HlCabecalho + "16/11/2025;dia;;1;30,00\r\n", id: segunda);
        await EnvelhecerImportacoesAsync();

        var lista = await BodyAsync<FxImportacoes>(await SendAsync(client, HttpMethod.Get, HlImportacoes, t.Dono), HttpStatusCode.OK);
        Assert.Equal([segunda, primeira], lista.Importacoes.Select(i => i.Id));
        var antiga = lista.Importacoes[1];
        Assert.Equal(("2025-11-14", "2025-11-15", 2, 3000L, false, DonoA), (antiga.PrimeiroDia, antiga.UltimoDia, antiga.Dias, antiga.TotalCentavos, antiga.Desfeita, antiga.CriadoPor));
        Assert.False(string.IsNullOrWhiteSpace(antiga.CriadoPorNome));

        // The list says which unit each import (and so its undo) belongs to, and the audit of both carries the unit of the import record.
        var nomeDaUnidade = (await QueryAsync(OrgA, UnitA, $"SELECT nome FROM unidades WHERE id = '{UnitA:D}'", r => r.GetString(0))).Single();
        Assert.All(lista.Importacoes, i => Assert.Equal((UnitA, nomeDaUnidade), (i.UnidadeId, i.UnidadeNome)));
        Assert.Equal(2L, await CountAsync($"auditoria_registros WHERE acao = 'relatorio:importar-historico' AND depois->>'unidadeId' = '{UnitA:D}'"));

        // The older one, past a day, undoes: only the days IT created go, the newer import is untouched.
        Assert.Equal(2, (await BodyAsync<IcDesfeita>(await SendAsync(client, HttpMethod.Post, $"{HlRota}/{primeira}/desfazer", t.Dono), HttpStatusCode.OK)).Revertidos);
        Assert.Equal(["2025-11-16"], (await QueryAsync(OrgA, UnitA, "SELECT dia::text FROM relatorio_legado_dias ORDER BY dia", r => r.GetString(0))));
        var depois = await BodyAsync<FxImportacoes>(await SendAsync(client, HttpMethod.Get, HlImportacoes, t.Dono), HttpStatusCode.OK);
        Assert.Equal((false, true), (depois.Importacoes[0].Desfeita, depois.Importacoes[1].Desfeita));
        Assert.NotNull(depois.Importacoes[1].DesfeitaEm);
        Assert.Equal(1L, await CountAsync($"auditoria_registros WHERE acao = 'relatorio:desfazer-importacao-historico' AND depois->>'unidadeId' = '{UnitA:D}'"));

        // Correcting a day is undo plus import; the other kinds of import keep their own rule (only the newest, within a day).
        Assert.Equal(new IcResumo(2, 0, 0, 3000), await IcApplyAsync(client, t.Dono, HlRota, HlCabecalho + "14/11/2025;dia;;1;10,00\r\n15/11/2025;dia;;1;20,00\r\n"));
        var cliente = Guid.NewGuid();
        _ = await IcApplyAsync(client, t.Dono, ImpClientes, IcCabecalhoDeClientes + "Ana Lima;11 98888-7766;;;sim\r\n", id: cliente);
        _ = await IcApplyAsync(client, t.Dono, ImpClientes, IcCabecalhoDeClientes + "Bia Costa;11 97777-6655;;;sim\r\n");
        await IcExpectCodeAsync(await SendAsync(client, HttpMethod.Post, $"{ImpClientes}/{cliente}/desfazer", t.Dono), HttpStatusCode.Conflict, "importacao-nao-recente");

        // The list is under the import permission: denied to the waiter and to someone who only reads reports, 401 without session, and the other organization sees none.
        var soVe = await GiveCustomerProfileAsync(api, Mudo, "Leitor de vendas", "relatorio:ver-vendas");
        foreach (var token in (string[])[t.Garcom, soVe])
        {
            using var negado = await SendAsync(client, HttpMethod.Get, HlImportacoes, token);
            Assert.Equal(HttpStatusCode.Forbidden, negado.StatusCode);
        }

        using (var anonimo = await SendAsync(client, HttpMethod.Get, HlImportacoes, null!))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, anonimo.StatusCode);
        }

        Assert.Empty((await BodyAsync<FxImportacoes>(await SendAsync(client, HttpMethod.Get, HlImportacoes, t.DonoB), HttpStatusCode.OK)).Importacoes);
    }

    [Fact]
    public async Task Two_simultaneous_undos_of_one_import_remove_its_days_once_and_one_of_them_is_refused()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var id = Guid.NewGuid();
        _ = await IcApplyAsync(client, t.Dono, HlRota, HlCabecalho + "14/11/2025;dia;;1;10,00\r\n15/11/2025;dia;;1;20,00\r\n", id: id);

        var respostas = await Task.WhenAll(Enumerable.Range(0, 2).Select(async _ =>
        {
            using var r = await SendAsync(client, HttpMethod.Post, $"{HlRota}/{id}/desfazer", t.Dono);
            return (r.StatusCode, Corpo: await r.Content.ReadAsStringAsync());
        }));

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], respostas.Select(r => r.StatusCode).Order());
        Assert.Contains("importacao-ja-desfeita", respostas.Single(r => r.StatusCode == HttpStatusCode.Conflict).Corpo, StringComparison.Ordinal);
        Assert.Equal([true], (await BodyAsync<FxImportacoes>(await SendAsync(client, HttpMethod.Get, HlImportacoes, t.Dono), HttpStatusCode.OK)).Importacoes.Select(i => i.Desfeita));
        Assert.Equal(0L, await CountAsync("relatorio_legado_dias"));
        Assert.Equal(1L, await CountAsync("auditoria_registros WHERE acao = 'relatorio:desfazer-importacao-historico' AND resultado = 'sucesso'"));
    }

    [Fact]
    public async Task An_undone_import_cannot_be_undone_again_and_never_takes_the_days_of_a_later_import_of_the_same_day()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var primeira = Guid.NewGuid();
        var segunda = Guid.NewGuid();
        const string planilha = HlCabecalho + "15/11/2025;dia;;1;20,00\r\n";
        _ = await IcApplyAsync(client, t.Dono, HlRota, planilha, id: primeira);
        Assert.Equal(1, (await BodyAsync<IcDesfeita>(await SendAsync(client, HttpMethod.Post, $"{HlRota}/{primeira}/desfazer", t.Dono), HttpStatusCode.OK)).Revertidos);
        _ = await IcApplyAsync(client, t.Dono, HlRota, planilha, id: segunda);

        await IcExpectCodeAsync(await SendAsync(client, HttpMethod.Post, $"{HlRota}/{primeira}/desfazer", t.Dono), HttpStatusCode.Conflict, "importacao-ja-desfeita");
        Assert.Equal(["2025-11-15"], await QueryAsync(OrgA, UnitA, "SELECT dia::text FROM relatorio_legado_dias", r => r.GetString(0)));
        Assert.Equal(1L, await CountAsync("auditoria_registros WHERE acao = 'relatorio:desfazer-importacao-historico' AND resultado = 'sucesso'"));

        // The later import still undoes its own day.
        Assert.Equal(1, (await BodyAsync<IcDesfeita>(await SendAsync(client, HttpMethod.Post, $"{HlRota}/{segunda}/desfazer", t.Dono), HttpStatusCode.OK)).Revertidos);
        Assert.Equal(0L, await CountAsync("relatorio_legado_dias"));
    }

    [Fact]
    public async Task The_preview_labels_a_day_row_by_its_date_alone_and_every_other_row_by_date_dot_name_because_the_screen_counts_days_from_it()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var planilha = HlCabecalho
            + "14/11/2025;dia;;3;50,00\r\n14/11/2025;produto;Chopp Artesanal;3;50,00\r\n14/11/2025;metodo;Pix;;50,00\r\n14/11/2025;garcom;Zé do Bar;3;50,00\r\n"
            + "15/11/2025;dia;;1;20,00\r\n";
        var previa = await BodyAsync<IcPrevia>(await SendAsync(client, HttpMethod.Post, HlRota + "/previa", t.Dono, IcArquivo(planilha)), HttpStatusCode.OK);

        Assert.Equal(["14/11/2025", "14/11/2025 · Chopp Artesanal", "14/11/2025 · Pix", "14/11/2025 · Zé do Bar", "15/11/2025"], previa.Itens.Select(i => i.Chave));
        Assert.All(previa.Itens, i => Assert.Equal("criar", i.Acao));
        // The screen counts the days as the rows without the separator: exactly the two day rows.
        Assert.Equal(["14/11/2025", "15/11/2025"], previa.Itens.Where(i => !i.Chave.Contains(" · ", StringComparison.Ordinal)).Select(i => i.Chave));
    }

    [Fact]
    public async Task The_reports_an_imported_day_can_fall_in_declare_the_period_incomplete_and_the_ones_that_cannot_do_not()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var dia = FxHoje(3);
        var iso = DateOnly.ParseExact(dia, "dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

        // Before the import every one of them is complete; the dashboard answers its origin too.
        Assert.True((await RvAsync<FxComOrigem>(client, t.Dono, "/relatorios/dashboard")).Origem.Completo);
        _ = await IcApplyAsync(client, t.Dono, HlRota, HlCabecalho + $"{dia};dia;;5;100,00\r\n");

        // Peak hours, the comandas history and the losses cover the period: the imported day is no zero, the answer says it is not covered.
        foreach (var rota in (string[])[PicoRota, "/relatorios/historico-de-comandas", "/relatorios/perdas-e-cortesias"])
        {
            var origem = (await RvAsync<FxComOrigem>(client, t.Dono, $"{rota}?de={iso}&ate={iso}")).Origem;
            Assert.Equal((false, 1, "legado-sem-dados"), (origem.Completo, origem.DiasImportados, origem.Motivo));
            var limpa = (await RvAsync<FxComOrigem>(client, t.Dono, $"{rota}?de=2025-01-01&ate=2025-01-02")).Origem;
            Assert.Equal(("novo", 0, true, null), (limpa.Origem, limpa.DiasImportados, limpa.Completo, limpa.Motivo));
        }

        // The dashboard series and their comparisons (daily history, previous month, year) cover the window: same declaration.
        var painel = (await RvAsync<FxComOrigem>(client, t.Dono, "/relatorios/dashboard")).Origem;
        Assert.Equal((false, 1, "legado-sem-dados"), (painel.Completo, painel.DiasImportados, painel.Motivo));

        // The CSV of the peak carries the notice as a column (and on every row when there are rows).
        using var csv = await GetAsync(client, t.Dono, $"{ExportarRota}?relatorio=pico-de-vendas&de={iso}&ate={iso}");
        Assert.StartsWith("Dia da semana;Hora;Comandas;Total;Aviso\r\n", await csv.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }
}
