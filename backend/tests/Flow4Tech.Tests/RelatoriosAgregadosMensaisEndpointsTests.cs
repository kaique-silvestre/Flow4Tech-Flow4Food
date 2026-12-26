using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Flow4Tech.Relatorios.Application;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0307: the monthly aggregates, the long report as a request the job prepares, and the comparison between units, through the real authenticated route (real PostgreSQL, RLS, real sessions). The twelve past
/// months are seeded straight into the daily read model (one sale a month with known figures); the job is driven by calling its services, as the daily summary tests do.
/// </summary>
public sealed partial class InsumosEndpointsTests
{
    private const string PeriodoLongoRota = "/relatorios/periodo";

    private sealed record AgMetodo(string Metodo, int Pagamentos, int Estornos, long AplicadoCentavos, long EstornadoCentavos);

    private sealed record AgProduto(string ProdutoNome, long Quantidade, long ReceitaCentavos, long? CustoCentavos, bool? CustoCompleto);

    private sealed record AgDespesa(string Categoria, long TotalCentavos, int Pagamentos);

    private sealed record AgEstoque(Guid InsumoId, decimal EntradasQuantidade, long EntradasCentavos, decimal SaidasQuantidade, long SaidasCentavos);

    private sealed record AgFonte(int MesesDosAgregados, int DiasLidos);

    private sealed record AgPeriodo(AgFonte Fonte, int ComandasFechadas, long ReceitaBrutaCentavos, long EstornosCentavos, long ReceitaLiquidaCentavos, long? TicketMedioCentavos, List<AgMetodo> PorMetodo, List<AgProduto> Produtos, long? CmvCentavos, List<AgDespesa>? Despesas, long? DespesasCentavos, List<AgEstoque>? Estoque);

    private sealed record AgPedido(Guid Id, string Estado, int Progresso, DateTimeOffset? ExpiraEm, AgPeriodo? Resultado);

    private sealed record AgUnidade(Guid UnidadeId, string Nome, int ComandasFechadas, long ReceitaBrutaCentavos, long EstornosCentavos, long ReceitaLiquidaCentavos);

    private sealed record AgComparativo(List<AgUnidade> Unidades);

    private static string AgDia(DateOnly dia) => dia.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static async Task<AgPedido> AgPedirAsync(HttpClient client, string token, DateOnly de, DateOnly ate)
    {
        using var response = await SendAsync(client, HttpMethod.Post, PeriodoLongoRota, token, new { de = AgDia(de), ate = AgDia(ate) });
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var pedido = (await response.Content.ReadFromJsonAsync<AgPedido>())!;
        Assert.EndsWith($"/relatorios/periodo/pedidos/{pedido.Id:D}", response.Headers.Location!.ToString(), StringComparison.Ordinal);
        return pedido;
    }

    private static async Task<AgPedido> AgLerAsync(HttpClient client, string token, Guid pedido)
    {
        using var response = await SendAsync(client, HttpMethod.Get, $"{PeriodoLongoRota}/pedidos/{pedido:D}", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<AgPedido>())!;
    }

    /// <summary>Twelve past months of the unit, one closed comanda each on day 10: month i (0..11) bills 1000*(i+1), refunds 100 when i is a multiple of 3 and costs 100*(i+1).</summary>
    private async Task SemearAnoAsync(Guid org, Guid unidade, DateOnly mesAtual, Guid produto)
    {
        await AsOwnerAsync(org, unidade, async tx =>
        {
            for (var i = 0; i < 12; i++)
            {
                var dia = mesAtual.AddMonths(i - 12).AddDays(9);
                var (valor, estorno, custo) = (1000L * (i + 1), i % 3 == 0 ? 100L : 0L, 100L * (i + 1));
                var comanda = Guid.NewGuid();
                await Exec(tx, "INSERT INTO relatorio_vendas_dia (organizacao_id, unidade_id, dia, operador_id, metodo, pagamentos, aplicado_centavos, estornos, estornado_centavos) VALUES (@o, @u, @d, @p, 'pix', 1, @a, @n, @e)", ("o", org), ("u", unidade), ("d", dia), ("p", DonoA), ("a", valor), ("n", estorno > 0 ? 1 : 0), ("e", estorno));
                await Exec(tx, "INSERT INTO relatorio_comandas (organizacao_id, comanda_id, unidade_id, numero, estado, dia, garcom_id, total_centavos) VALUES (@o, @c, @u, @n, 'fechada', @d, @p, @a)", ("o", org), ("c", comanda), ("u", unidade), ("n", i + 1), ("d", dia), ("p", DonoA), ("a", valor));
                await Exec(tx, "INSERT INTO relatorio_itens_vendidos (organizacao_id, item_id, comanda_id, unidade_id, dia, produto_id, produto_nome, tipo, quantidade, receita_centavos, custo_centavos, custo_completo) VALUES (@o, @i, @c, @u, @d, @k, 'Pizza', 'normal', 1, @a, @s, true)", ("o", org), ("i", Guid.NewGuid()), ("c", comanda), ("u", unidade), ("d", dia), ("k", produto), ("a", valor), ("s", custo));
            }
        });
    }

    private static async Task<DateOnly> AgMesAtualAsync(HttpClient client, string dono)
    {
        var hoje = DateOnly.Parse((await RcmAsync<DreLido>(client, dono, Dre)).Atual.De, CultureInfo.InvariantCulture);
        return new DateOnly(hoje.Year, hoje.Month, 1);
    }

    [Fact]
    public async Task R10_RelatoriosLongos_A_year_through_the_monthly_aggregates_is_the_sum_of_the_days_and_only_who_asked_reads_it()
    {
        await using var api = new Api(_appConnection, "1");
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var gestao = api.Services.GetRequiredService<GestaoDeAgregadosMensais>();
        var mesAtual = await AgMesAtualAsync(client, t.Dono);
        var produto = Guid.NewGuid();
        await SemearAnoAsync(OrgA, UnitA, mesAtual, produto);
        var (de, ate) = (mesAtual.AddMonths(-12).AddDays(5), mesAtual.AddDays(-1));

        // The job closes the twelve months that ended, once.
        Assert.Equal(12, await gestao.FecharMesesEncerradosAsync(UnidadeA));
        Assert.Equal(0, await gestao.FecharMesesEncerradosAsync(UnidadeA));
        Assert.Equal(12L, await ResumoContarAsync("relatorio_mes"));

        // A long period is a request (202), asking again returns the same one, and nothing is read until the job runs.
        var pedido = await AgPedirAsync(client, t.Dono, de, ate);
        Assert.Equal(("pendente", 0), (pedido.Estado, pedido.Progresso));
        Assert.Equal(pedido.Id, (await AgPedirAsync(client, t.Dono, de, ate)).Id);
        Assert.Equal(1L, await ResumoContarAsync("auditoria_registros WHERE acao = 'relatorio:pedir-periodo'"));
        Assert.Null((await AgLerAsync(client, t.Dono, pedido.Id)).Resultado);

        await gestao.ProcessarPedidosAsync(UnidadeA);

        var pronto = await AgLerAsync(client, t.Dono, pedido.Id);
        Assert.Equal(("pronto", 100), (pronto.Estado, pronto.Progresso));
        var r = pronto.Resultado!;

        // Eleven whole months come from the aggregates; the cut month (from day 6) comes from its days. The sum is the one of the days.
        Assert.Equal((11, DateTime.DaysInMonth(de.Year, de.Month) - 5), (r.Fonte.MesesDosAgregados, r.Fonte.DiasLidos));
        Assert.Equal((12, 78_000L, 400L, 77_600L), (r.ComandasFechadas, r.ReceitaBrutaCentavos, r.EstornosCentavos, r.ReceitaLiquidaCentavos));
        Assert.Equal((long?)6467L, r.TicketMedioCentavos);
        var pix = Assert.Single(r.PorMetodo);
        Assert.Equal(("pix", 12, 4, 78_000L, 400L), (pix.Metodo, pix.Pagamentos, pix.Estornos, pix.AplicadoCentavos, pix.EstornadoCentavos));
        var pizza = Assert.Single(r.Produtos);
        Assert.Equal((12L, 78_000L, (long?)7_800L, (bool?)true), (pizza.Quantidade, pizza.ReceitaCentavos, pizza.CustoCentavos, pizza.CustoCompleto));
        Assert.Equal((long?)7_800L, r.CmvCentavos);
        var dosDias = (await QueryAsync($"SELECT COALESCE(SUM(aplicado_centavos - estornado_centavos), 0)::bigint FROM relatorio_vendas_dia WHERE dia BETWEEN '{AgDia(de)}' AND '{AgDia(ate)}'", rd => rd.GetInt64(0))).Single();
        Assert.Equal(dosDias, r.ReceitaLiquidaCentavos);

        // The job told the person who asked, and only them; the result is theirs: another reader gets 404, the same period is a request of their own.
        Assert.Equal([DonoA], await QueryAsync("SELECT usuario_id FROM avisos WHERE tipo = 'relatorio-longo-pronto'", rd => rd.GetGuid(0)));
        var leitor = await TokenDeAsync(api, SemCusto, "Leitor de vendas", Permite("relatorio:ver-vendas"));
        using (var alheio = await SendAsync(client, HttpMethod.Get, $"{PeriodoLongoRota}/pedidos/{pedido.Id:D}", leitor))
        {
            Assert.Equal(HttpStatusCode.NotFound, alheio.StatusCode);
        }

        var doLeitor = await AgPedirAsync(client, leitor, de, ate);
        Assert.NotEqual(pedido.Id, doLeitor.Id);
        await gestao.ProcessarPedidosAsync(UnidadeA);
        var semCusto = (await AgLerAsync(client, leitor, doLeitor.Id)).Resultado!;
        Assert.Equal(r.ReceitaLiquidaCentavos, semCusto.ReceitaLiquidaCentavos);
        Assert.Equal((null, null, null, null), (semCusto.CmvCentavos, semCusto.Despesas, semCusto.DespesasCentavos, semCusto.Estoque));
        Assert.Null(Assert.Single(semCusto.Produtos).CustoCentavos);

        // The result expires: it is no longer served.
        await AsOwnerAsync(OrgA, UnitA, tx => Exec(tx, "UPDATE relatorio_pedidos SET expira_em = now() - interval '1 hour' WHERE id = @i", ("i", pedido.Id)));
        var expirado = await AgLerAsync(client, t.Dono, pedido.Id);
        Assert.Equal(("expirado", true), (expirado.Estado, expirado.Resultado is null));
    }

    [Fact]
    public async Task The_same_year_read_only_from_the_days_gives_the_same_report_as_from_the_aggregates()
    {
        await using var api = new Api(_appConnection, "1");
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var gestao = api.Services.GetRequiredService<GestaoDeAgregadosMensais>();
        var mesAtual = await AgMesAtualAsync(client, t.Dono);
        await SemearAnoAsync(OrgA, UnitA, mesAtual, Guid.NewGuid());
        var (de, ate) = (mesAtual.AddMonths(-12), mesAtual.AddDays(-1));

        // Day 1 of the current month has no sale, so the two periods hold the same figures; they differ only so that asking again is not the same request.
        var dosDias = await AgPedirAsync(client, t.Dono, de, ate.AddDays(1));
        await gestao.ProcessarPedidosAsync(UnidadeA);
        _ = await gestao.FecharMesesEncerradosAsync(UnidadeA);
        var dosMeses = await AgPedirAsync(client, t.Dono, de, ate);
        Assert.NotEqual(dosDias.Id, dosMeses.Id);
        await gestao.ProcessarPedidosAsync(UnidadeA);

        var (a, b) = ((await AgLerAsync(client, t.Dono, dosDias.Id)).Resultado!, (await AgLerAsync(client, t.Dono, dosMeses.Id)).Resultado!);
        Assert.Equal(0, a.Fonte.MesesDosAgregados);
        Assert.True(a.Fonte.DiasLidos > 360);
        Assert.Equal((12, 0), (b.Fonte.MesesDosAgregados, b.Fonte.DiasLidos));
        Assert.Equal((a.ComandasFechadas, a.ReceitaBrutaCentavos, a.EstornosCentavos, a.CmvCentavos, a.DespesasCentavos), (b.ComandasFechadas, b.ReceitaBrutaCentavos, b.EstornosCentavos, b.CmvCentavos, b.DespesasCentavos));
        Assert.Equal(a.PorMetodo, b.PorMetodo);
        Assert.Equal(a.Produtos, b.Produtos);
    }

    [Fact]
    public async Task Rebuilding_is_refused_while_a_month_is_frozen_and_otherwise_redoes_the_months_from_the_rebuilt_days()
    {
        await using var api = new Api(_appConnection, "1");
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var gestao = api.Services.GetRequiredService<GestaoDeAgregadosMensais>();
        var mesAtual = await AgMesAtualAsync(client, t.Dono);
        await SemearAnoAsync(OrgA, UnitA, mesAtual, Guid.NewGuid());
        Assert.Equal(12, await gestao.FecharMesesEncerradosAsync(UnidadeA));
        var congelado = mesAtual.AddMonths(-1);
        await AsOwnerAsync(OrgA, UnitA, tx => Exec(tx, "UPDATE relatorio_mes SET congelado = true WHERE mes = @m", ("m", congelado)));

        // An archived month has no events left to replay (ADR-036): the whole rebuild is refused and nothing changes.
        using (var recusada = await SendAsync(client, HttpMethod.Post, "/relatorios/reconstruir", t.Dono))
        {
            Assert.Equal(HttpStatusCode.Conflict, recusada.StatusCode);
            Assert.Contains("mes-arquivado", await recusada.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }

        var intactos = await QueryAsync("SELECT comandas FROM relatorio_mes", rd => rd.GetInt32(0));
        Assert.Equal(12, intactos.Count);
        Assert.All(intactos, comandas => Assert.Equal(1, comandas));
        Assert.Equal(0L, await ResumoContarAsync("auditoria_registros WHERE acao = 'relatorio:reconstruir-mensais'"));

        // No event backs the seeded days, so the rebuild of the daily model empties them and the months, all hot again, are rewritten from that (zero).
        await AsOwnerAsync(OrgA, UnitA, tx => Exec(tx, "UPDATE relatorio_mes SET congelado = false WHERE mes = @m", ("m", congelado)));
        using (var reconstruir = await SendAsync(client, HttpMethod.Post, "/relatorios/reconstruir", t.Dono))
        {
            Assert.Equal(HttpStatusCode.OK, reconstruir.StatusCode);
        }

        var meses = await QueryAsync("SELECT comandas FROM relatorio_mes", rd => rd.GetInt32(0));
        Assert.Equal(12, meses.Count);
        Assert.All(meses, comandas => Assert.Equal(0, comandas));
        Assert.Equal(1L, await ResumoContarAsync("auditoria_registros WHERE acao = 'relatorio:reconstruir-mensais'"));
    }

    [Fact]
    public async Task The_closed_month_of_a_real_sale_keeps_the_expenses_and_the_stock_flows_and_reads_the_same_as_its_days()
    {
        await using var api = new Api(_appConnection, "1");
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var gestao = api.Services.GetRequiredService<GestaoDeAgregadosMensais>();
        var (pizza, _, _) = await CardapioAsync(client, t.Dono);
        var queijo = await InsumoComSaldoAsync(client, t.Dono, "Queijo", 1000m, 5000);
        await GravarFichaAsync(client, HttpMethod.Put, $"{Fichas}/produtos/{pizza}", t.Dono, new { rendimento = 1m, versao = 0, itens = new[] { new { insumoId = queijo, quantidade = 100m } } });
        await OkAsync(client, "/caixa/turnos", t.Dono, new { fundoCentavos = 0 });
        _ = await DreVendaAsync(client, t.Dono, pizza, "Mesa 1");
        var aluguel = await CategoriaAsync(client, t.Dono, "Aluguel");
        var conta = Assert.Single(await CriarContaAsync(client, t.Dono, new { descricao = "Aluguel do mes", categoriaId = aluguel, valorCentavos = 2000, venceEm = Futuro }));
        await AguardarAsync(async () => (await RcmAsync<DreLido>(client, t.Dono, Dre)).Atual.ReceitaBrutaCentavos == 6600);
        var hoje = DateOnly.Parse((await RcmAsync<DreLido>(client, t.Dono, Dre)).Atual.De, CultureInfo.InvariantCulture);
        using (var paga = await PagarAsync(client, t.Dono, conta.Id, conta.ValorCentavos, pagoEm: hoje))
        {
            Assert.Equal(HttpStatusCode.OK, paga.StatusCode);
        }

        var mes = new DateOnly(hoje.Year, hoje.Month, 1);
        var (de, ate) = (mes.AddMonths(-2), mes.AddMonths(1).AddDays(-1));
        var dosDias = await AgPedirAsync(client, t.Dono, de, ate);
        await gestao.ProcessarPedidosAsync(UnidadeA);
        Assert.True(await gestao.FecharMesAsync(UnidadeA, hoje));
        var dosMeses = await AgPedirAsync(client, t.Dono, de.AddDays(-1), ate);
        await gestao.ProcessarPedidosAsync(UnidadeA);

        var (a, b) = ((await AgLerAsync(client, t.Dono, dosDias.Id)).Resultado!, (await AgLerAsync(client, t.Dono, dosMeses.Id)).Resultado!);
        Assert.Equal((0, 1), (a.Fonte.MesesDosAgregados, b.Fonte.MesesDosAgregados));
        Assert.Equal((6600L, 1, (long?)1000L, (long?)2000L), (a.ReceitaBrutaCentavos, a.ComandasFechadas, a.CmvCentavos, a.DespesasCentavos));
        Assert.Equal((a.ReceitaBrutaCentavos, a.ComandasFechadas, a.CmvCentavos, a.DespesasCentavos), (b.ReceitaBrutaCentavos, b.ComandasFechadas, b.CmvCentavos, b.DespesasCentavos));
        Assert.Equal(a.PorMetodo, b.PorMetodo);
        Assert.Equal(a.Produtos, b.Produtos);
        Assert.Equal(a.Despesas, b.Despesas);
        Assert.Equal(a.Estoque, b.Estoque);
        var entrada = Assert.Single(a.Estoque!, e => e.InsumoId == queijo);
        Assert.Equal((1000m, 5000L), (entrada.EntradasQuantidade, entrada.EntradasCentavos));
        Assert.Equal((200m, 1000L), (entrada.SaidasQuantidade, entrada.SaidasCentavos));
    }

    [Fact]
    public async Task The_comparison_between_units_needs_its_permission_sees_every_unit_of_the_organization_and_no_other()
    {
        await using var api = new Api(_appConnection, "1");
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var gestao = api.Services.GetRequiredService<GestaoDeAgregadosMensais>();
        var mesAtual = await AgMesAtualAsync(client, t.Dono);
        var segunda = Guid.Parse("0197b000-0000-7000-8000-0000000000a2");
        await AsOwnerAsync(OrgA, UnitA, tx => Exec(tx, "INSERT INTO unidades (id, organizacao_id, nome) VALUES (@u, @o, 'Filial')", ("u", segunda), ("o", OrgA)));
        await SemearAnoAsync(OrgA, UnitA, mesAtual, Guid.NewGuid());
        await AsOwnerAsync(OrgA, segunda, async tx =>
        {
            var dia = mesAtual.AddMonths(-3).AddDays(4);
            var comanda = Guid.NewGuid();
            await Exec(tx, "INSERT INTO relatorio_vendas_dia (organizacao_id, unidade_id, dia, operador_id, metodo, pagamentos, aplicado_centavos) VALUES (@o, @u, @d, @p, 'pix', 1, 9000)", ("o", OrgA), ("u", segunda), ("d", dia), ("p", DonoA));
            await Exec(tx, "INSERT INTO relatorio_comandas (organizacao_id, comanda_id, unidade_id, numero, estado, dia, garcom_id, total_centavos) VALUES (@o, @c, @u, 1, 'fechada', @d, @p, 9000)", ("o", OrgA), ("c", comanda), ("u", segunda), ("d", dia), ("p", DonoA));
        });
        _ = await gestao.FecharMesesEncerradosAsync(UnidadeA);
        _ = await gestao.FecharMesesEncerradosAsync(new Flow4Tech.Kernel.OrganizationContext(OrgA, segunda));
        var (de, ate) = (mesAtual.AddMonths(-12), mesAtual.AddDays(-1));

        var comparativo = await RcmAsync<AgComparativo>(client, t.Dono, $"/relatorios/comparativo-unidades?de={AgDia(de)}&ate={AgDia(ate)}");
        Assert.Equal([(UnitA, 12, 78_000L, 400L, 77_600L), (segunda, 1, 9_000L, 0L, 9_000L)], comparativo.Unidades.Select(u => (u.UnidadeId, u.ComandasFechadas, u.ReceitaBrutaCentavos, u.EstornosCentavos, u.ReceitaLiquidaCentavos)));
        Assert.DoesNotContain(comparativo.Unidades, u => u.UnidadeId == UnitB);

        var leitor = await TokenDeAsync(api, SemCusto, "Leitor de vendas", Permite("relatorio:ver-vendas"));
        using (var negado = await SendAsync(client, HttpMethod.Get, $"/relatorios/comparativo-unidades?de={AgDia(de)}&ate={AgDia(ate)}", leitor))
        {
            Assert.Equal(HttpStatusCode.Forbidden, negado.StatusCode);
        }

        using var longo = await SendAsync(client, HttpMethod.Get, $"/relatorios/comparativo-unidades?de={AgDia(mesAtual.AddYears(-2))}&ate={AgDia(ate)}", t.Dono);
        Assert.Equal(HttpStatusCode.BadRequest, longo.StatusCode);
    }
}
