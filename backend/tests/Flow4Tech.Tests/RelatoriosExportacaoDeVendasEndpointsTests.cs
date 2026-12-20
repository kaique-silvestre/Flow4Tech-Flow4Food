using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Npgsql;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0256: the export of every comanda and payment of a period (to type the sales into the old system), through the real authenticated route against real PostgreSQL. The export reads the RECORDS (comandas, items,
/// discounts, payments, refunds, credit history), so these tests write the records straight into the tables and never touch the outbox or the read model: a late or parked event cannot change a file. The unit is on
/// the default clock (Sao Paulo, UTC-3, rollover 05:00 = 08:00Z), so the operating day D runs from D 08:00Z to D+1 08:00Z.
/// </summary>
public sealed partial class ComandasEndpointsTests
{
    private const string ExportarVendasRota = "/relatorios/exportar-vendas";

    private static readonly DateTimeOffset TercaDaExportacao = new(2026, 3, 10, 15, 0, 0, TimeSpan.Zero);

    private static string[][] PlanilhaDaExportacao(string csv) => [.. csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Select(l => l.Split(';'))];

    /// <summary>The body without its byte order mark (which the spreadsheet needs and which the reader of a response drops).</summary>
    private static async Task<string> ArquivoDaExportacaoAsync(HttpClient client, string token, string path)
    {
        using var response = await GetAsync(client, token, path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var bytes = await response.Content.ReadAsByteArrayAsync();
        Assert.Equal([0xEF, 0xBB, 0xBF], bytes[..3]);
        return System.Text.Encoding.UTF8.GetString(bytes[3..]);
    }

    private static long CentavosDaExportacao(string valor) => valor.Length == 0 ? 0 : long.Parse(valor.Replace(",", "", StringComparison.Ordinal), System.Globalization.CultureInfo.InvariantCulture);

    private static string Sql(DateTimeOffset? quando) => quando is { } q ? $"'{q.UtcDateTime:yyyy-MM-dd HH:mm:ss}+00'" : "NULL";

    /// <summary>
    /// A comanda written straight into the tables with one round of items (one per price, quantity 1) and, when given, one comanda-level discount of that many cents. <paramref name="fechada"/> is the instant it left the
    /// open state (null while open). The service fee is the default 10% unless <paramref name="semTaxa"/>.
    /// </summary>
    private async Task<Guid> ComandaDaExportacaoAsync(Guid unidade, int numero, DateOnly dia, string estado, DateTimeOffset aberta, DateTimeOffset? fechada, Guid garcom, Guid produto, long[] precos, bool semTaxa = false, long desconto = 0)
    {
        var id = Guid.NewGuid();
        var cancelamento = estado == "cancelada" ? $", motivo_cancelamento = 'teste', cancelada_por = '{DonoA:D}'" : "";
        var rodada = Guid.NewGuid();
        var itens = string.Join('\n', precos.Select((preco, i) => $"INSERT INTO itens_comanda (id, organizacao_id, comanda_id, rodada_id, posicao, produto_id, produto_nome, preco_centavos, quantidade) VALUES ('{Guid.NewGuid():D}', '{OrgA:D}', '{id:D}', '{rodada:D}', {i + 1}, '{produto:D}', 'Item', {preco}, 1);"));
        await RunAsync(
            $"""
            INSERT INTO comandas (id, organizacao_id, unidade_id, dia_operacional, numero, identificacao, garcom_id, estado, aberta_em, fechada_em, taxa_servico_percentual, taxa_servico_removida)
            VALUES ('{id:D}', '{OrgA:D}', '{unidade:D}', '{dia:yyyy-MM-dd}', {numero}, 'Mesa {numero}', '{garcom:D}', '{(estado == "cancelada" ? "aberta" : estado)}', {Sql(aberta)}, {(estado == "cancelada" ? "NULL" : Sql(fechada))}, 10, {(semTaxa ? "true" : "false")});
            {(precos.Length == 0 ? "" : $"INSERT INTO rodadas (id, organizacao_id, unidade_id, comanda_id, enviada_por, enviada_em, comanda_versao) VALUES ('{rodada:D}', '{OrgA:D}', '{unidade:D}', '{id:D}', '{garcom:D}', {Sql(aberta)}, 2);")}
            {itens}
            {(desconto > 0 ? $"INSERT INTO descontos_comanda (id, organizacao_id, unidade_id, comanda_id, forma, valor_centavos, aplicado_centavos, motivo, criado_por, criado_em) VALUES ('{Guid.NewGuid():D}', '{OrgA:D}', '{unidade:D}', '{id:D}', 'valor', {desconto}, {desconto}, 'teste', '{DonoA:D}', {Sql(aberta)});" : "")}
            {(estado == "cancelada" ? $"UPDATE comandas SET estado = 'cancelada', fechada_em = {Sql(fechada)}{cancelamento} WHERE id = '{id:D}';" : "")}
            """);
        return id;
    }

    /// <summary>A payment row; the received cents are the applied cents plus the change (the tip is outside both).</summary>
    private async Task<Guid> PagamentoDaExportacaoAsync(Guid comanda, Guid unidade, string metodo, long aplicado, DateTimeOffset quando, long troco = 0, long gorjeta = 0, (Guid Divisao, int Parte)? parte = null)
    {
        var id = Guid.NewGuid();
        await RunAsync(
            $"""
            INSERT INTO pagamentos (id, organizacao_id, unidade_id, comanda_id, metodo, recebido_centavos, aplicado_centavos, troco_centavos, operador_id, registrado_em, saldo_apos_centavos, comanda_versao, metodo_nome, gorjeta_centavos, estado, divisao_id, divisao_parte)
            VALUES ('{id:D}', '{OrgA:D}', '{unidade:D}', '{comanda:D}', '{metodo}', {aplicado + troco}, {aplicado}, {troco}, '{DonoA:D}', {Sql(quando)}, 0, 2, '{metodo}', {gorjeta}, 'confirmado', {(parte is { } p ? $"'{p.Divisao:D}'" : "NULL")}, {(parte is { } q ? q.Parte.ToString(System.Globalization.CultureInfo.InvariantCulture) : "NULL")});
            """);
        return id;
    }

    private Task EstornoDaExportacaoAsync(Guid pagamento, Guid comanda, string metodo, long valor, DateTimeOffset quando) =>
        RunAsync(
            $"""
            INSERT INTO estornos_pagamento (id, organizacao_id, unidade_id, pagamento_id, comanda_id, metodo, valor_centavos, motivo, operador_id, registrado_em)
            VALUES ('{Guid.NewGuid():D}', '{OrgA:D}', '{UnitA:D}', '{pagamento:D}', '{comanda:D}', '{metodo}', {-valor}, 'cliente Fulano pediu', '{DonoA:D}', {Sql(quando)});
            """);

    private Task DivisaoDaExportacaoAsync(Guid divisao, Guid comanda, int partes, long totalPorParte) =>
        RunAsync(
            $"""
            INSERT INTO divisoes (id, organizacao_id, unidade_id, comanda_id, modo, comanda_versao, assinatura, total_centavos, taxa_servico_centavos, gorjeta_centavos, criado_por, criado_em)
            VALUES ('{divisao:D}', '{OrgA:D}', '{UnitA:D}', '{comanda:D}', 'iguais', 2, '{new string('a', 64)}', {partes * totalPorParte}, 0, 0, '{DonoA:D}', now());
            {string.Join('\n', Enumerable.Range(1, partes).Select(n => $"INSERT INTO divisao_partes (organizacao_id, divisao_id, numero, item_ids, consumo_centavos, taxa_servico_centavos, total_centavos, gorjeta_centavos) VALUES ('{OrgA:D}', '{divisao:D}', {n}, '{{}}', {totalPorParte}, 0, {totalPorParte}, 0);"))}
            """);

    private Task RecebimentoDeFiadoDaExportacaoAsync(Guid cliente, Guid metodo, string nome, long valor, DateTimeOffset quando) =>
        RunAsync(
            $"""
            INSERT INTO lancamentos_fiado (id, organizacao_id, unidade_id, cliente_id, tipo, valor_centavos, divida_apos_centavos, metodo_id, metodo_nome, operador_id, registrado_em)
            VALUES ('{Guid.NewGuid():D}', '{OrgA:D}', '{UnitA:D}', '{cliente:D}', 'recebimento', {-valor}, 0, '{metodo:D}', '{nome}', '{DonoA:D}', {Sql(quando)});
            """);

    /// <summary>
    /// Mar 10 (08:00Z to Mar 11 08:00Z): C1 (5000 - 1000 discount + 400 fee = 4400; pix 3000 + 200 tip, cash 1400 paid with 2000), C2 (no fee, voucher 2000 + fiado 1000), C3 cancelled after a payment that was refunded whole,
    /// C4 still open with a payment, C5 opened and half paid before the rollover, closed after it (Mar 11), C6 a split in three equal parts (6000 + 600 fee, one part with a tip). Refunds of C1's pix: 500 on Mar 10 and 300
    /// on Mar 12 (outside Mar 10). A credit settlement of 1500 in cash on Mar 10. The other unit of the organization has a closed comanda and a payment of its own (77,77).
    /// </summary>
    private async Task MontarExportacaoAsync(HttpClient client, string dono)
    {
        var produto = (await CreateProductAsync(client, dono, "EXP", "Chope", 100)).Id;
        var dia = new DateOnly(2026, 3, 10);
        var c1 = await ComandaDaExportacaoAsync(UnitA, 1, dia, "fechada", TercaDaExportacao, TercaDaExportacao.AddMinutes(12), Garcom, produto, [2500, 2500], desconto: 1000);
        var pix = await PagamentoDaExportacaoAsync(c1, UnitA, "pix", 3000, TercaDaExportacao.AddMinutes(10), gorjeta: 200);
        _ = await PagamentoDaExportacaoAsync(c1, UnitA, "dinheiro", 1400, TercaDaExportacao.AddMinutes(11), troco: 600);
        await EstornoDaExportacaoAsync(pix, c1, "pix", 500, TercaDaExportacao.AddHours(1));
        await EstornoDaExportacaoAsync(pix, c1, "pix", 300, TercaDaExportacao.AddDays(2).AddHours(-5));
        var c2 = await ComandaDaExportacaoAsync(UnitA, 2, dia, "fechada", TercaDaExportacao.AddHours(2), TercaDaExportacao.AddHours(2).AddMinutes(7), Garcom2, produto, [3000], semTaxa: true);
        _ = await PagamentoDaExportacaoAsync(c2, UnitA, "vale", 2000, TercaDaExportacao.AddHours(2).AddMinutes(5));
        _ = await PagamentoDaExportacaoAsync(c2, UnitA, "conta-credito", 1000, TercaDaExportacao.AddHours(2).AddMinutes(6));
        var c3 = await ComandaDaExportacaoAsync(UnitA, 3, dia, "cancelada", TercaDaExportacao.AddHours(3), TercaDaExportacao.AddHours(3).AddMinutes(5), Garcom, produto, []);
        var pagoDoCancelado = await PagamentoDaExportacaoAsync(c3, UnitA, "pix", 800, TercaDaExportacao.AddHours(3));
        await EstornoDaExportacaoAsync(pagoDoCancelado, c3, "pix", 800, TercaDaExportacao.AddHours(3).AddMinutes(4));
        var c4 = await ComandaDaExportacaoAsync(UnitA, 4, dia, "aberta", TercaDaExportacao.AddHours(4), null, Garcom, produto, [500], semTaxa: true);
        _ = await PagamentoDaExportacaoAsync(c4, UnitA, "pix", 500, TercaDaExportacao.AddHours(4));
        var c5 = await ComandaDaExportacaoAsync(UnitA, 5, dia, "fechada", new DateTimeOffset(2026, 3, 11, 6, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 3, 11, 9, 5, 0, TimeSpan.Zero), Garcom, produto, [2500], semTaxa: true);
        _ = await PagamentoDaExportacaoAsync(c5, UnitA, "pix", 1000, new DateTimeOffset(2026, 3, 11, 7, 30, 0, TimeSpan.Zero));
        _ = await PagamentoDaExportacaoAsync(c5, UnitA, "pix", 1500, new DateTimeOffset(2026, 3, 11, 9, 0, 0, TimeSpan.Zero));
        var c6 = await ComandaDaExportacaoAsync(UnitA, 6, dia, "fechada", TercaDaExportacao.AddHours(4), TercaDaExportacao.AddHours(5), Garcom, produto, [6000]);
        var divisao = Guid.NewGuid();
        await DivisaoDaExportacaoAsync(divisao, c6, 3, 2200);
        _ = await PagamentoDaExportacaoAsync(c6, UnitA, "pix", 2200, TercaDaExportacao.AddHours(4).AddMinutes(50), parte: (divisao, 1));
        _ = await PagamentoDaExportacaoAsync(c6, UnitA, "pix", 2200, TercaDaExportacao.AddHours(4).AddMinutes(51), gorjeta: 100, parte: (divisao, 2));
        _ = await PagamentoDaExportacaoAsync(c6, UnitA, "pix", 2200, TercaDaExportacao.AddHours(4).AddMinutes(52), parte: (divisao, 3));

        // The other unit of the same organization: never in this unit's export.
        var outra = await ComandaDaExportacaoAsync(UnitA2, 1, dia, "fechada", TercaDaExportacao, TercaDaExportacao.AddMinutes(31), Garcom, produto, [7777], semTaxa: true);
        _ = await PagamentoDaExportacaoAsync(outra, UnitA2, "pix", 7777, TercaDaExportacao.AddMinutes(30));
    }

    [Fact]
    public async Task The_export_closes_to_the_cent_against_the_records_whatever_the_mix_of_sales_and_never_reads_the_outbox()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        await RunAsync($"UPDATE contas SET nome = '=HYPERLINK(\"http://x\")' WHERE id = '{Garcom2:D}'");
        await MontarExportacaoAsync(client, t.Dono);
        var cliente = await CustomerWithLimitAsync(client, t.Dono, 100_000);
        var metodos = await MethodsAsync(client, t.Dono);
        await RecebimentoDeFiadoDaExportacaoAsync(cliente, MetodoId(metodos, "dinheiro"), "Dinheiro", 1500, TercaDaExportacao.AddHours(2));
        Assert.Equal(0L, await CountAsync("outbox_eventos WHERE tipo IN ('pagamento.registrado', 'pagamento.estornado', 'comanda.fechada')"));

        // Comandas of Mar 10: closed, cancelled and still open are all there; C5 closed on Mar 11 (after the rollover), so it belongs to Mar 11; the other unit's comanda is not here.
        var comandas = PlanilhaDaExportacao(await ArquivoDaExportacaoAsync(client, t.Dono, $"{ExportarVendasRota}?arquivo=comandas&de=2026-03-10&ate=2026-03-10"));
        Assert.Equal("Comanda;Estado;Dia operacional;Aberta em (UTC);Encerrada em (UTC);Garcom;Consumo;Desconto;Taxa de servico;Total", string.Join(';', comandas[0]));
        var linhas = comandas[1..^1];
        Assert.Equal(["1;fechada", "2;fechada", "3;cancelada", "4;aberta", "6;fechada"], linhas.Select(l => $"{l[0]};{l[1]}"));
        Assert.Equal(["50,00;10,00;4,00;44,00", "30,00;0,00;0,00;30,00", ";;;", ";;;", "60,00;0,00;6,00;66,00"], linhas.Select(l => string.Join(';', l[6..])));
        Assert.Equal(["Garcom", "'=HYPERLINK(\"http://x\")"], new[] { linhas[0][5], linhas[1][5] }.Select(n => n.Trim('"').Replace("\"\"", "\"", StringComparison.Ordinal)));
        Assert.DoesNotContain("\r\n=", string.Join("\r\n", comandas.Select(l => string.Join(';', l))), StringComparison.Ordinal);
        var total = comandas[^1];
        Assert.Equal(("Total", "3 fechadas"), (total[0], total[1]));
        Assert.Equal((14_000L, 1000L, 1000L, 14_000L), (CentavosDaExportacao(total[6]), CentavosDaExportacao(total[7]), CentavosDaExportacao(total[8]), CentavosDaExportacao(total[9])));
        Assert.Equal(linhas.Sum(l => CentavosDaExportacao(l[9])), CentavosDaExportacao(total[9]));

        // Payments of Mar 10: several in one comanda, tip, change, voucher and fiado as methods, a split in three, the refunds on the day they happened (500 and the whole 800; the 300 is Mar 12), a payment on a comanda
        // cancelled afterwards, one on a comanda still open, one paid before the rollover of a comanda that closes after it, and the credit settlement.
        var pagamentos = PlanilhaDaExportacao(await ArquivoDaExportacaoAsync(client, t.Dono, $"{ExportarVendasRota}?arquivo=pagamentos&de=2026-03-10&ate=2026-03-10"));
        Assert.Equal("Tipo;Dia operacional;Quando (UTC);Comanda;Comanda aberta no dia;Metodo;Recebido;Aplicado;Troco;Gorjeta;Operador", string.Join(';', pagamentos[0]));
        var detalhe = pagamentos[1..].Where(l => l[0] is "pagamento" or "estorno" or "recebimento-fiado").ToList();
        Assert.Equal(
            ["pagamento;1;pix", "pagamento;1;dinheiro", "estorno;1;pix", "recebimento-fiado;;dinheiro", "pagamento;2;vale", "pagamento;2;conta-credito", "pagamento;3;pix", "estorno;3;pix", "pagamento;4;pix", "pagamento;6;pix", "pagamento;6;pix", "pagamento;6;pix", "pagamento;5;pix"],
            detalhe.Select(l => $"{l[0]};{l[3]};{l[5]}"));
        Assert.All(detalhe, l => Assert.Equal("2026-03-10", l[1]));
        Assert.Equal("2026-03-10", detalhe[^1][4]);
        Assert.Equal(["30,00;30,00;0,00;2,00", "20,00;14,00;6,00;0,00"], detalhe.Take(2).Select(l => $"{l[6]};{l[7]};{l[8]};{l[9]}"));
        Assert.Equal(("", "-5,00"), (detalhe[2][6], detalhe[2][7]));
        Assert.Equal(("15,00", "", ""), (detalhe[3][6], detalhe[3][7], detalhe[3][3]));
        var pag = pagamentos.Single(l => l[0] == "Total pagamentos");
        var est = pagamentos.Single(l => l[0] == "Total estornos");
        var liquido = pagamentos.Single(l => l[0] == "Liquido");
        Assert.Equal((16_900L, 16_300L, 600L, 300L), (CentavosDaExportacao(pag[6]), CentavosDaExportacao(pag[7]), CentavosDaExportacao(pag[8]), CentavosDaExportacao(pag[9])));
        Assert.Equal((-1300L, 15_000L, 300L), (CentavosDaExportacao(est[7]), CentavosDaExportacao(liquido[7]), CentavosDaExportacao(liquido[9])));
        Assert.Equal(detalhe.Where(l => l[0] == "pagamento").Sum(l => CentavosDaExportacao(l[7])), CentavosDaExportacao(pag[7]));
        Assert.Equal(detalhe.Where(l => l[0] != "recebimento-fiado").Sum(l => CentavosDaExportacao(l[7])), CentavosDaExportacao(liquido[7]));
        var porMetodo = pagamentos.Where(l => l[0] == "Liquido por metodo").ToDictionary(l => l[5], l => CentavosDaExportacao(l[7]));
        Assert.Equal(new Dictionary<string, long> { ["conta-credito"] = 1000, ["dinheiro"] = 1400, ["pix"] = 10_600, ["vale"] = 2000 }, porMetodo);
        Assert.Equal(15_000L, porMetodo.Values.Sum());
        Assert.Equal(1500L, CentavosDaExportacao(pagamentos.Single(l => l[0] == "Total recebimentos de fiado")[6]));
        Assert.Equal(1500L, CentavosDaExportacao(pagamentos.Single(l => l[0] == "Recebimentos de fiado por metodo" && l[5] == "dinheiro")[6]));
        Assert.DoesNotContain("Fulano", string.Join(' ', pagamentos.Select(l => string.Join(';', l))), StringComparison.Ordinal);
        Assert.DoesNotContain("Seu Ze", string.Join(' ', pagamentos.Select(l => string.Join(';', l))), StringComparison.Ordinal);

        // The tables themselves, summed by SQL, say the same.
        var noBanco = (await QueryAsync(OrgA, UnitA, "SELECT (SELECT SUM(aplicado_centavos) FROM pagamentos WHERE unidade_id = '" + UnitA.ToString("D") + "' AND registrado_em >= '2026-03-10 08:00+00' AND registrado_em < '2026-03-11 08:00+00')::bigint, (SELECT SUM(valor_centavos) FROM estornos_pagamento WHERE unidade_id = '" + UnitA.ToString("D") + "' AND registrado_em >= '2026-03-10 08:00+00' AND registrado_em < '2026-03-11 08:00+00')::bigint", r => (r.GetInt64(0), r.GetInt64(1)))).Single();
        Assert.Equal((CentavosDaExportacao(pag[7]), CentavosDaExportacao(est[7])), noBanco);

        // Mar 10 to 12: C5 closes on Mar 11, its second payment is Mar 11's and the 300 refund is Mar 12's.
        var periodo = "&de=2026-03-10&ate=2026-03-12";
        var comandas3 = PlanilhaDaExportacao(await ArquivoDaExportacaoAsync(client, t.Dono, $"{ExportarVendasRota}?arquivo=comandas{periodo}"));
        Assert.Equal(["1", "2", "3", "4", "6", "5"], comandas3[1..^1].Select(l => l[0]));
        Assert.Equal((16_500L, "4 fechadas"), (CentavosDaExportacao(comandas3[^1][9]), comandas3[^1][1]));
        var pagamentos3 = PlanilhaDaExportacao(await ArquivoDaExportacaoAsync(client, t.Dono, $"{ExportarVendasRota}?arquivo=pagamentos{periodo}"));
        Assert.Equal(16_200L, CentavosDaExportacao(pagamentos3.Single(l => l[0] == "Liquido")[7]));
        Assert.Equal(["2026-03-11", "2026-03-12"], pagamentos3[1..].Where(l => l[1] is "2026-03-11" or "2026-03-12").Select(l => l[1]));

        // Mar 12 alone is the late refund; Mar 9 and a day with no sales are valid, empty files with zero totals.
        var soEstorno = PlanilhaDaExportacao(await ArquivoDaExportacaoAsync(client, t.Dono, $"{ExportarVendasRota}?arquivo=pagamentos&de=2026-03-12&ate=2026-03-12"));
        Assert.Equal((-300L, 1), (CentavosDaExportacao(soEstorno.Single(l => l[0] == "Liquido")[7]), soEstorno.Count(l => l[0] == "estorno")));
        foreach (var vazio in new[] { "2026-03-09", "2026-03-20" })
        {
            var planilha = PlanilhaDaExportacao(await ArquivoDaExportacaoAsync(client, t.Dono, $"{ExportarVendasRota}?arquivo=pagamentos&de={vazio}&ate={vazio}"));
            Assert.Equal(0L, CentavosDaExportacao(planilha.Single(l => l[0] == "Liquido")[7]));
        }
    }

    [Fact]
    public async Task The_export_needs_both_permissions_is_audited_and_never_shows_another_organization_or_unit()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        await MontarExportacaoAsync(client, t.Dono);
        const string consulta = "?arquivo=pagamentos&de=2026-03-10&ate=2026-03-10";

        // Denied: the waiter, the export permission alone, the read permission alone (403, no body); no session is 401. None is audited.
        var soExporta = await GiveCustomerProfileAsync(api, Garcom2, "Exportador cego", "relatorio:exportar");
        var soVe = await GiveCustomerProfileAsync(api, Mudo, "Leitor de vendas", "relatorio:ver-vendas");
        foreach (var token in (string[])[soExporta, soVe, t.Garcom])
        {
            using var negado = await GetAsync(client, token, ExportarVendasRota + consulta);
            Assert.Equal(HttpStatusCode.Forbidden, negado.StatusCode);
            Assert.Empty(await negado.Content.ReadAsStringAsync());
        }

        using (var anonimo = await GetAsync(client, null!, ExportarVendasRota + consulta))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, anonimo.StatusCode);
        }

        Assert.Equal(0L, await CountAsync("auditoria_registros WHERE acao = 'relatorio:exportar' AND resultado = 'sucesso'"));

        // Invalid: unknown file, backwards period, more than a month, a date that is not one. 400 and no audit record.
        foreach (var query in (string[])["", "?arquivo=tudo", "?arquivo=comandas&de=2026-03-11&ate=2026-03-10", "?arquivo=comandas&de=2026-02-01&ate=2026-03-10", "?arquivo=comandas&de=ontem"])
        {
            using var invalida = await GetAsync(client, t.Dono, ExportarVendasRota + query);
            Assert.Equal(HttpStatusCode.BadRequest, invalida.StatusCode);
        }

        Assert.Equal(0L, await CountAsync("auditoria_registros WHERE acao = 'relatorio:exportar' AND resultado = 'sucesso'"));

        // Allowed (the owner, and a profile with both permissions): the file, audited once each with the report and period and no data of the file.
        using (var feito = await GetAsync(client, t.Dono, ExportarVendasRota + consulta))
        {
            Assert.Equal((HttpStatusCode.OK, "text/csv", "pagamentos_2026-03-10_2026-03-10.csv"), (feito.StatusCode, feito.Content.Headers.ContentType!.MediaType, feito.Content.Headers.ContentDisposition!.FileName));
            Assert.DoesNotContain("77,77", await feito.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }

        var ambos = await GiveCustomerProfileAsync(api, Mudo, "Exportador", "relatorio:exportar");
        _ = await ArquivoDaExportacaoAsync(client, ambos, ExportarVendasRota + "?arquivo=comandas&de=2026-03-10&ate=2026-03-10");
        Assert.Equal(2L, await CountAsync("auditoria_registros WHERE acao = 'relatorio:exportar' AND resultado = 'sucesso'"));
        var registro = (await QueryAsync(OrgA, UnitA, "SELECT depois::text FROM auditoria_registros WHERE acao = 'relatorio:exportar' AND resultado = 'sucesso' ORDER BY ocorrido_em DESC LIMIT 1", r => r.GetString(0))).Single();
        using var json = JsonDocument.Parse(registro);
        Assert.Equal(("vendas-do-periodo-comandas", "2026-03-10", "2026-03-10", UnitA.ToString("D")), (json.RootElement.GetProperty("relatorio").GetString(), json.RootElement.GetProperty("de").GetString(), json.RootElement.GetProperty("ate").GetString(), json.RootElement.GetProperty("unidadeId").GetString()));

        // Another organization's owner exports its own (empty) sales, audited in its own chain; nothing of organization A is in it.
        foreach (var (arquivo, linhasEsperadas) in new[] { ("comandas", 2), ("pagamentos", 5) })
        {
            var deB = PlanilhaDaExportacao(await ArquivoDaExportacaoAsync(client, t.DonoB, $"{ExportarVendasRota}?arquivo={arquivo}&de=2026-03-10&ate=2026-03-10"));
            Assert.Equal(linhasEsperadas, deB.Length);
        }

        Assert.Equal(2L, await CountAsync("auditoria_registros WHERE acao = 'relatorio:exportar' AND resultado = 'sucesso'"));

        // The other unit of the same organization (payment 77,77, comanda 1 in it) is in no line of this unit.
        var daOutraUnidade = await ArquivoDaExportacaoAsync(client, t.Dono, ExportarVendasRota + "?arquivo=comandas&de=2026-03-10&ate=2026-03-10");
        Assert.DoesNotContain("77,77", daOutraUnidade, StringComparison.Ordinal);
        Assert.Equal(5, PlanilhaDaExportacao(daOutraUnidade).Length - 2);
    }

    /// <summary>The SQL of the runbook, as it is written there, with the owner credential: sales after the mark are counted, none before it, and a wrong organization shows in the control line.</summary>
    [Fact]
    public async Task The_runbook_proof_that_nothing_was_sold_after_the_export_counts_what_it_says()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        await MontarExportacaoAsync(client, t.Dono);
        await RecebimentoDeFiadoDaExportacaoAsync(await CustomerWithLimitAsync(client, t.Dono, 100_000), MetodoId(await MethodsAsync(client, t.Dono), "dinheiro"), "Dinheiro", 1500, TercaDaExportacao.AddHours(2));
        var texto = await File.ReadAllTextAsync(Path.Combine(Path.GetDirectoryName(SessoesEndpointsTests.MigrationsDirectory())!, "..", "docs", "runbooks", "virada.md"));
        var inicio = texto.IndexOf("SELECT set_config('app.organizacao_id'", StringComparison.Ordinal);
        var sql = "BEGIN; " + texto[inicio..(texto.IndexOf("ROLLBACK;", inicio, StringComparison.Ordinal) + "ROLLBACK;".Length)];
        Assert.Contains("<marca>", sql, StringComparison.Ordinal);

        async Task<Dictionary<string, long>> ProvarAsync(Guid org, string marca)
        {
            await using var source = NpgsqlDataSource.Create(_ownerConnection);
            await using var command = source.CreateCommand(sql.Replace("<org>", org.ToString("D"), StringComparison.Ordinal).Replace("<marca>", marca, StringComparison.Ordinal));
            await using var reader = await command.ExecuteReaderAsync();
            while (reader.GetName(0) != "o_que")
            {
                Assert.True(await reader.NextResultAsync());
            }

            var linhas = new Dictionary<string, long>(StringComparer.Ordinal);
            while (await reader.ReadAsync())
            {
                linhas[reader.GetString(0)] = reader.GetInt64(1);
            }

            return linhas;
        }

        const string controle = "controle: todas as comandas";
        var antes = await ProvarAsync(OrgA, "2026-03-10T00:00:00Z");
        Assert.Equal(5, antes.Count);
        Assert.All(antes, l => Assert.True(l.Value > 0, l.Key));

        var depois = await ProvarAsync(OrgA, "2026-04-01T00:00:00Z");
        Assert.Equal(antes[controle], depois[controle]);
        Assert.All(depois.Where(l => l.Key != controle), l => Assert.Equal(0, l.Value));

        Assert.All(await ProvarAsync(Guid.NewGuid(), "2026-03-10T00:00:00Z"), l => Assert.Equal(0, l.Value));
    }

    [Fact]
    public async Task A_period_with_more_rows_than_one_file_may_hold_is_refused_not_cut_and_leaves_no_audit_record()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var produto = (await CreateProductAsync(client, t.Dono, "EXP", "Chope", 100)).Id;
        var comanda = await ComandaDaExportacaoAsync(UnitA, 1, new DateOnly(2026, 3, 10), "aberta", TercaDaExportacao, null, Garcom, produto, [100]);
        await RunAsync(
            $"""
            INSERT INTO pagamentos (id, organizacao_id, unidade_id, comanda_id, metodo, recebido_centavos, aplicado_centavos, troco_centavos, operador_id, registrado_em, saldo_apos_centavos, comanda_versao, metodo_nome, gorjeta_centavos, estado)
            SELECT gen_random_uuid(), '{OrgA:D}', '{UnitA:D}', '{comanda:D}', 'pix', 1, 1, 0, '{DonoA:D}', timestamptz '2026-03-10 15:00:00+00' + (g * interval '1 millisecond'), 0, 2, 'pix', 0, 'confirmado'
            FROM generate_series(1, 50001) g
            """);
        using var grande = await GetAsync(client, t.Dono, ExportarVendasRota + "?arquivo=pagamentos&de=2026-03-10&ate=2026-03-10");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, grande.StatusCode);
        Assert.Contains("excede-o-limite", await grande.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(0L, await CountAsync("auditoria_registros WHERE acao = 'relatorio:exportar' AND resultado = 'sucesso'"));
    }

    [Fact]
    public async Task A_sale_whose_events_were_never_delivered_or_were_pruned_is_still_exported_complete()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        _ = await OpenShiftAsync(client, t.Dono, 10_000);
        var (comanda, versao, _) = await ComandaWithConsumoAsync(client, t, 1250, 2);
        var m = await MethodsAsync(client, t.Dono);
        var recebimento = await ReceiveOkAsync(client, t.Dono, comanda, versao, Linha(MetodoId(m, "pix"), 2000, 100), Linha(MetodoId(m, "dinheiro"), 1000));
        using (var fechada = await CloseAsync(client, t.Dono, comanda, recebimento.Conta.Versao))
        {
            Assert.Equal(HttpStatusCode.OK, fechada.StatusCode);
        }

        using var estornada = await SendAsync(client, HttpMethod.Post, $"/pagamentos/{recebimento.Pagamentos[0].Id:D}/estornos", t.Dono, new { valorCentavos = 400, motivo = "erro de digitacao" });
        Assert.Equal(HttpStatusCode.Created, estornada.StatusCode);

        // Whatever state the outbox and the read model are in, the file is the records': take the reference with them as they are, then empty them and take it again.
        var antesComandas = await ArquivoDaExportacaoAsync(client, t.Dono, ExportarVendasRota + "?arquivo=comandas");
        var antesPagamentos = await ArquivoDaExportacaoAsync(client, t.Dono, ExportarVendasRota + "?arquivo=pagamentos");
        await RunAsync("DELETE FROM outbox_eventos");
        await RunAsync("DELETE FROM relatorio_pagamentos; DELETE FROM relatorio_comandas; DELETE FROM relatorio_vendas_dia");
        Assert.Equal((0L, 0L, 0L), (await CountAsync("outbox_eventos WHERE tipo LIKE 'pagamento.%' OR tipo LIKE 'comanda.%'"), await CountAsync("relatorio_comandas"), await CountAsync("relatorio_vendas_dia")));
        var depoisComandas = await ArquivoDaExportacaoAsync(client, t.Dono, ExportarVendasRota + "?arquivo=comandas");
        var depoisPagamentos = await ArquivoDaExportacaoAsync(client, t.Dono, ExportarVendasRota + "?arquivo=pagamentos");
        Assert.Equal(antesComandas, depoisComandas);
        Assert.Equal(antesPagamentos, depoisPagamentos);

        // And it is complete: number 1, 25,00 + 2,50 fee, both methods, the tip, the change and the partial refund.
        var c = PlanilhaDaExportacao(depoisComandas);
        Assert.Equal(("1", "fechada", "25,00", "0,00", "2,50", "27,50"), (c[1][0], c[1][1], c[1][6], c[1][7], c[1][8], c[1][9]));
        var p = PlanilhaDaExportacao(depoisPagamentos);
        Assert.Equal(["pagamento;1;pix;20,00;20,00;0,00;1,00", "pagamento;1;dinheiro;10,00;7,50;2,50;0,00", "estorno;1;pix;;-4,00;;"], p[1..4].Select(l => $"{l[0]};{l[3]};{l[5]};{l[6]};{l[7]};{l[8]};{l[9]}"));
        Assert.Equal(2350L, CentavosDaExportacao(p.Single(l => l[0] == "Liquido")[7]));
    }

    [Fact]
    public async Task A_change_of_the_rollover_inside_the_period_places_each_sale_by_the_rule_in_force_at_it()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var produto = (await CreateProductAsync(client, t.Dono, "EXP", "Chope", 100)).Id;
        // The rollover moves from 05:00 to 06:00 at Mar 10 12:00Z. The sale at Mar 10 08:30Z (05:30 local) is still Mar 10 by 05:00; the sale at Mar 11 08:30Z (05:30 local) is Mar 10 by 06:00; the sale at Mar 9 08:30Z is Mar 9.
        await RunAsync($"INSERT INTO configuracoes_versoes (id, organizacao_id, unidade_id, chave, versao, valor, travado, vigente_a_partir_de, criado_em, criado_por) VALUES ('{Guid.NewGuid():D}', '{OrgA:D}', NULL, 'dia-operacional.virada', 1, '06:00', false, '2026-03-10 12:00+00', '2026-03-10 11:00+00', '{DonoA:D}')");
        var comanda = await ComandaDaExportacaoAsync(UnitA, 1, new DateOnly(2026, 3, 9), "aberta", new DateTimeOffset(2026, 3, 9, 8, 0, 0, TimeSpan.Zero), null, Garcom, produto, [100]);
        foreach (var (dia, hora) in new[] { (9, 8), (10, 8), (11, 8) })
        {
            _ = await PagamentoDaExportacaoAsync(comanda, UnitA, "pix", 100 * dia, new DateTimeOffset(2026, 3, dia, hora, 30, 0, TimeSpan.Zero));
        }

        async Task<string[][]> DiaAsync(string dia) => PlanilhaDaExportacao(await ArquivoDaExportacaoAsync(client, t.Dono, $"{ExportarVendasRota}?arquivo=pagamentos&de={dia}&ate={dia}"));
        var nove = await DiaAsync("2026-03-09");
        var dez = await DiaAsync("2026-03-10");
        var onze = await DiaAsync("2026-03-11");
        Assert.Equal((900L, 2100L, 0L), (CentavosDaExportacao(nove.Single(l => l[0] == "Liquido")[7]), CentavosDaExportacao(dez.Single(l => l[0] == "Liquido")[7]), CentavosDaExportacao(onze.Single(l => l[0] == "Liquido")[7])));
        Assert.Equal(["2026-03-10", "2026-03-10"], dez[1..3].Select(l => l[1]));
    }

    [Fact]
    public async Task The_number_of_commands_of_an_export_does_not_grow_with_its_rows()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var produto = (await CreateProductAsync(client, t.Dono, "EXP", "Chope", 100)).Id;
        await SemearSemanaDaExportacaoAsync(produto, 0, 3);
        _ = await ComandosDaExportacaoAsync(client, t.Dono);
        var poucas = await ComandosDaExportacaoAsync(client, t.Dono);
        await SemearSemanaDaExportacaoAsync(produto, 3, 600);
        var muitas = await ComandosDaExportacaoAsync(client, t.Dono);
        Assert.Equal(poucas, muitas);
        Assert.True(poucas.Total < 150, $"{poucas.Total} commands for the two files");
        Assert.True(poucas.Comandas > 0 && poucas.Pagamentos > 0);
    }

    /// <summary><paramref name="quantas"/> closed comandas from number <paramref name="desde"/> + 1 on the week of Mar 9 to 15, each with one item, one payment and one refund, written with set statements.</summary>
    private async Task SemearSemanaDaExportacaoAsync(Guid produto, int desde, int quantas) =>
        await RunAsync(
            $"""
            INSERT INTO comandas (id, organizacao_id, unidade_id, dia_operacional, numero, identificacao, garcom_id, estado, aberta_em, fechada_em, taxa_servico_percentual, taxa_servico_removida)
            SELECT md5('c' || g)::uuid, '{OrgA:D}', '{UnitA:D}', date '2026-03-09' + (g % 7), g, 'Mesa', '{Garcom:D}', 'fechada', timestamptz '2026-03-09 12:00+00' + (g % 7) * interval '1 day' + (g * interval '1 second'), timestamptz '2026-03-09 12:30+00' + (g % 7) * interval '1 day' + (g * interval '1 second'), 10, false
            FROM generate_series({desde + 1}, {desde + quantas}) g;
            INSERT INTO rodadas (id, organizacao_id, unidade_id, comanda_id, enviada_por, enviada_em, comanda_versao)
            SELECT md5('r' || g)::uuid, '{OrgA:D}', '{UnitA:D}', md5('c' || g)::uuid, '{Garcom:D}', timestamptz '2026-03-09 12:01+00' + (g % 7) * interval '1 day', 2 FROM generate_series({desde + 1}, {desde + quantas}) g;
            INSERT INTO itens_comanda (id, organizacao_id, comanda_id, rodada_id, posicao, produto_id, produto_nome, preco_centavos, quantidade)
            SELECT md5('i' || g)::uuid, '{OrgA:D}', md5('c' || g)::uuid, md5('r' || g)::uuid, 1, '{produto:D}', 'Item', 1000, 1 FROM generate_series({desde + 1}, {desde + quantas}) g;
            INSERT INTO pagamentos (id, organizacao_id, unidade_id, comanda_id, metodo, recebido_centavos, aplicado_centavos, troco_centavos, operador_id, registrado_em, saldo_apos_centavos, comanda_versao, metodo_nome, gorjeta_centavos, estado)
            SELECT md5('p' || g)::uuid, '{OrgA:D}', '{UnitA:D}', md5('c' || g)::uuid, CASE WHEN g % 2 = 0 THEN 'pix' ELSE 'credito' END, 1100, 1100, 0, '{DonoA:D}', timestamptz '2026-03-09 12:20+00' + (g % 7) * interval '1 day' + (g * interval '1 second'), 0, 2, 'm', 0, 'confirmado'
            FROM generate_series({desde + 1}, {desde + quantas}) g;
            INSERT INTO estornos_pagamento (id, organizacao_id, unidade_id, pagamento_id, comanda_id, metodo, valor_centavos, motivo, operador_id, registrado_em)
            SELECT md5('e' || g)::uuid, '{OrgA:D}', '{UnitA:D}', md5('p' || g)::uuid, md5('c' || g)::uuid, 'pix', -100, 'teste', '{DonoA:D}', timestamptz '2026-03-09 12:25+00' + (g % 7) * interval '1 day' + (g * interval '1 second')
            FROM generate_series({desde + 1}, {desde + quantas}) g WHERE g % 5 = 0;
            """);

    private sealed record ContagemDeComandos(int Total, int Comandas, int Pagamentos);

    /// <summary>The database commands one export of each file of the week makes.</summary>
    private static async Task<ContagemDeComandos> ComandosDaExportacaoAsync(HttpClient client, string token)
    {
        var comandas = await ComandosDoArquivoAsync(client, token, "comandas");
        var pagamentos = await ComandosDoArquivoAsync(client, token, "pagamentos");
        return new ContagemDeComandos(comandas + pagamentos, comandas, pagamentos);
    }

    /// <summary>
    /// The commands of one request, told apart by its trace id: the other test classes run in parallel in this process and every test container uses the same database name, so counting by database also
    /// counted theirs (as in F4-0273).
    /// </summary>
    private static async Task<int> ComandosDoArquivoAsync(HttpClient client, string token, string arquivo)
    {
        var trace = ActivityTraceId.CreateRandom();
        var comandos = 0;
        using var ouvinte = new ActivityListener
        {
            ShouldListenTo = fonte => fonte.Name == "Npgsql",
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStopped = atividade =>
            {
                if (atividade.TraceId == trace)
                {
                    _ = Interlocked.Increment(ref comandos);
                }
            },
        };
        ActivitySource.AddActivityListener(ouvinte);
        using var pedido = new HttpRequestMessage(HttpMethod.Get, new Uri($"{ExportarVendasRota}?arquivo={arquivo}&de=2026-03-09&ate=2026-03-15", UriKind.Relative));
        pedido.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        pedido.Headers.Add("traceparent", $"00-{trace}-{ActivitySpanId.CreateRandom()}-01");
        using var resposta = await client.SendAsync(pedido);
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        return Volatile.Read(ref comandos);
    }
}
