using System.Net;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0230: the management income statement through the real authenticated route (real PostgreSQL, RLS, real sessions, the real outbox worker). The owner holds every permission; the reader only
/// <c>financeiro:ver-dre</c>, never <c>relatorio:ver-custos</c>.
/// </summary>
public sealed partial class InsumosEndpointsTests
{
    private const string Dre = "/relatorios/dre";

    private sealed record DreDespesa(string Categoria, long TotalCentavos, int Pagamentos);

    private sealed record DrePeriodo(string De, string Ate, long ReceitaBrutaCentavos, long EstornosCentavos, long ReceitaLiquidaCentavos, int ComandasFechadas, long? CmvCentavos, bool? CustoCompleto, long? LucroBrutoCentavos, long DespesasCentavos, List<DreDespesa> Despesas, long? ResultadoCentavos);

    private sealed record DreLido(string RegimeDaReceita, string RegimeDasDespesas, DrePeriodo Atual, DrePeriodo Anterior);

    private static async Task<(Guid Comanda, Guid Pagamento)> DreVendaAsync(HttpClient client, string token, Guid pizza, string mesa)
    {
        var comanda = await AbrirAsync(client, token, mesa);
        _ = await LancadaAsync(client, token, comanda, new { produtoId = pizza, quantidade = 2 });
        var pagamento = Guid.NewGuid();
        await OkAsync(client, $"/comandas/{comanda}/pagamentos", token, new { pagamentoId = pagamento.ToString("D"), recebidoCentavos = 6600, versao = await VersaoAsync(client, token, comanda) });
        await OkAsync(client, $"/comandas/{comanda}/fechar", token, new { versao = await VersaoAsync(client, token, comanda) });
        return (comanda, pagamento);
    }

    [Fact]
    public async Task A_known_day_gives_the_exact_result_and_a_refund_moves_the_result_of_the_period_it_happens_in()
    {
        await using var api = new Api(_appConnection, "1");
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var (pizza, _, _) = await CardapioAsync(client, t.Dono);
        var queijo = await InsumoComSaldoAsync(client, t.Dono, "Queijo", 1000m, 5000);
        await GravarFichaAsync(client, HttpMethod.Put, $"{Fichas}/produtos/{pizza}", t.Dono, new { rendimento = 1m, versao = 0, itens = new[] { new { insumoId = queijo, quantidade = 100m } } });
        await OkAsync(client, "/caixa/turnos", t.Dono, new { fundoCentavos = 0 });

        // Sale: 2 pizzas (6000) plus 10% service = 6600, cost frozen 2 x 500 = 1000. Expenses paid today: rent 2000 and energy 700, plus a reversed 5000 that must not count.
        var (_, pagamento) = await DreVendaAsync(client, t.Dono, pizza, "Mesa 1");
        var aluguel = await CategoriaAsync(client, t.Dono, "Aluguel");
        var energia = await CategoriaAsync(client, t.Dono, "Energia");
        var contas = new List<CpConta>();
        foreach (var (categoria, valor) in new[] { (aluguel, 2000L), (energia, 700L), (aluguel, 5000L) })
        {
            contas.AddRange(await CriarContaAsync(client, t.Dono, new { descricao = "Despesa do dia", categoriaId = categoria, valorCentavos = valor, venceEm = Futuro }));
        }

        // The sale falls on the OPERATING day of the unit, the payment of a bill on a civil date: between midnight and the rollover they differ.
        // Paying on the date the DRE itself calls today keeps the test the same at any hour.
        var diaDoDre = DateOnly.Parse((await RcmAsync<DreLido>(client, t.Dono, Dre)).Atual.De, System.Globalization.CultureInfo.InvariantCulture);
        foreach (var conta in contas)
        {
            using var paga = await PagarAsync(client, t.Dono, conta.Id, conta.ValorCentavos, pagoEm: diaDoDre);
            Assert.Equal(HttpStatusCode.OK, paga.StatusCode);
        }

        var pagamentoDaConta = (await LerAsync(client, t.Dono, contas[2].Id)).Pagamentos.Single();
        using (var estorno = await SendAsync(client, HttpMethod.Post, $"{ContasAPagar}/{contas[2].Id:D}/pagamentos/{pagamentoDaConta.Id:D}/estorno", t.Dono, new { motivo = "Voltou" }))
        {
            Assert.Equal(HttpStatusCode.OK, estorno.StatusCode);
        }

        await AguardarAsync(async () => (await RcmAsync<DreLido>(client, t.Dono, Dre)).Atual.ReceitaBrutaCentavos == 6600);
        var dre = await RcmAsync<DreLido>(client, t.Dono, Dre);
        Assert.Equal(("competencia", "caixa"), (dre.RegimeDaReceita, dre.RegimeDasDespesas));
        var dia = dre.Atual;
        Assert.Equal((6600L, 0L, 6600L, 1), (dia.ReceitaBrutaCentavos, dia.EstornosCentavos, dia.ReceitaLiquidaCentavos, dia.ComandasFechadas));
        Assert.Equal(((long?)1000L, (bool?)true, (long?)5600L, 2700L), (dia.CmvCentavos, dia.CustoCompleto, dia.LucroBrutoCentavos, dia.DespesasCentavos));
        Assert.Equal([("Aluguel e condomínio", 2000L, 1), ("Energia, água e gás", 700L, 1)], dia.Despesas.Select(d => (d.Categoria, d.TotalCentavos, d.Pagamentos)));
        Assert.Equal((long?)2900L, dia.ResultadoCentavos);
        Assert.Equal((0L, 0L, (long?)0L, (long?)0L), (dre.Anterior.ReceitaLiquidaCentavos, dre.Anterior.DespesasCentavos, dre.Anterior.CmvCentavos, dre.Anterior.ResultadoCentavos));

        // A refund of 1000 on the sale's payment lowers the result of the period it happens in (today).
        using (var estornada = await SendAsync(client, HttpMethod.Post, $"/pagamentos/{pagamento:D}/estornos", t.Dono, new { valorCentavos = 1000, motivo = "item errado" }))
        {
            Assert.Equal(HttpStatusCode.Created, estornada.StatusCode);
        }

        await AguardarAsync(async () => (await RcmAsync<DreLido>(client, t.Dono, Dre)).Atual.EstornosCentavos == 1000);
        var depois = (await RcmAsync<DreLido>(client, t.Dono, Dre)).Atual;
        Assert.Equal((6600L, 1000L, 5600L, (long?)1900L), (depois.ReceitaBrutaCentavos, depois.EstornosCentavos, depois.ReceitaLiquidaCentavos, depois.ResultadoCentavos));

        // Next day's period compares with today: the same figures come as the previous period.
        var hoje = DateOnly.Parse(dia.De, System.Globalization.CultureInfo.InvariantCulture);
        var amanha = hoje.AddDays(1).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var seguinte = await RcmAsync<DreLido>(client, t.Dono, $"{Dre}?de={amanha}&ate={amanha}");
        Assert.Equal((0L, 0L, 5600L, 2700L, (long?)1900L), (seguinte.Atual.ReceitaLiquidaCentavos, seguinte.Atual.DespesasCentavos, seguinte.Anterior.ReceitaLiquidaCentavos, seguinte.Anterior.DespesasCentavos, seguinte.Anterior.ResultadoCentavos));
        Assert.Equal(dia.De, seguinte.Anterior.De);
    }

    [Fact]
    public async Task A_refund_on_a_later_day_leaves_the_sale_day_unchanged_and_lowers_the_day_it_happens()
    {
        await using var api = new Api(_appConnection, "1");
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var (pizza, _, _) = await CardapioAsync(client, t.Dono);
        var queijo = await InsumoComSaldoAsync(client, t.Dono, "Queijo", 1000m, 5000);
        await GravarFichaAsync(client, HttpMethod.Put, $"{Fichas}/produtos/{pizza}", t.Dono, new { rendimento = 1m, versao = 0, itens = new[] { new { insumoId = queijo, quantidade = 100m } } });
        await OkAsync(client, "/caixa/turnos", t.Dono, new { fundoCentavos = 0 });
        var (_, pagamento) = await DreVendaAsync(client, t.Dono, pizza, "Mesa 1");
        await AguardarAsync(async () => (await RcmAsync<DreLido>(client, t.Dono, Dre)).Atual.ReceitaBrutaCentavos == 6600 && (await QueryAsync("SELECT count(*) FROM relatorio_vendas_dia", r => r.GetInt64(0))).Single() > 0);
        var hoje = DateOnly.Parse((await RcmAsync<DreLido>(client, t.Dono, Dre)).Atual.De, System.Globalization.CultureInfo.InvariantCulture);
        var ontem = hoje.AddDays(-1).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

        // The sale moves to yesterday in the read model (an advanced clock would do the same); the refund then happens today.
        await AsOwnerAsync(OrgA, UnitA, async tx =>
        {
            await Exec(tx, "UPDATE relatorio_comandas SET dia = dia - 1");
            await Exec(tx, "UPDATE relatorio_vendas_dia SET dia = dia - 1");
            await Exec(tx, "UPDATE relatorio_itens_vendidos SET dia = dia - 1");
        });
        var antes = (await RcmAsync<DreLido>(client, t.Dono, $"{Dre}?de={ontem}&ate={ontem}")).Atual;
        Assert.Equal((6600L, 0L, (long?)5600L), (antes.ReceitaLiquidaCentavos, antes.EstornosCentavos, antes.LucroBrutoCentavos));

        using (var estornada = await SendAsync(client, HttpMethod.Post, $"/pagamentos/{pagamento:D}/estornos", t.Dono, new { valorCentavos = 1000, motivo = "item errado" }))
        {
            Assert.Equal(HttpStatusCode.Created, estornada.StatusCode);
        }

        await AguardarAsync(async () => (await RcmAsync<DreLido>(client, t.Dono, Dre)).Atual.EstornosCentavos == 1000);
        var diaDaVenda = (await RcmAsync<DreLido>(client, t.Dono, $"{Dre}?de={ontem}&ate={ontem}")).Atual;
        Assert.Equal((antes.ReceitaBrutaCentavos, antes.EstornosCentavos, antes.ReceitaLiquidaCentavos, antes.CmvCentavos, antes.ResultadoCentavos), (diaDaVenda.ReceitaBrutaCentavos, diaDaVenda.EstornosCentavos, diaDaVenda.ReceitaLiquidaCentavos, diaDaVenda.CmvCentavos, diaDaVenda.ResultadoCentavos));
        var diaDoEstorno = (await RcmAsync<DreLido>(client, t.Dono, Dre)).Atual;
        Assert.Equal((0L, 1000L, -1000L, (long?)-1000L), (diaDoEstorno.ReceitaBrutaCentavos, diaDoEstorno.EstornosCentavos, diaDoEstorno.ReceitaLiquidaCentavos, diaDoEstorno.ResultadoCentavos));
    }

    [Fact]
    public async Task The_dre_needs_its_permission_hides_costs_without_the_cost_permission_and_isolates_organizations()
    {
        await using var api = new Api(_appConnection, "1");
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var (pizza, _, _) = await CardapioAsync(client, t.Dono);
        await OkAsync(client, "/caixa/turnos", t.Dono, new { fundoCentavos = 0 });
        _ = await DreVendaAsync(client, t.Dono, pizza, "Mesa 1");
        var leitor = await TokenDeAsync(api, SemCusto, "Leitor do DRE", Permite("financeiro:ver-dre"));
        await AguardarAsync(async () => (await RcmAsync<DreLido>(client, t.Dono, Dre)).Atual.ReceitaBrutaCentavos == 6600);

        // With only financeiro:ver-dre: revenue and expenses come, no trace of cost, profit or result.
        var corpo = await TextoAsync(client, leitor, Dre);
        foreach (var palavra in (string[])["cmv", "custo", "lucro", "resultado"])
        {
            Assert.DoesNotContain(palavra, corpo, StringComparison.OrdinalIgnoreCase);
        }

        var lido = await RcmAsync<DreLido>(client, leitor, Dre);
        Assert.Equal((6600L, (long?)null, (long?)null, (long?)null), (lido.Atual.ReceitaLiquidaCentavos, lido.Atual.CmvCentavos, lido.Atual.LucroBrutoCentavos, lido.Atual.ResultadoCentavos));

        // The pizza has no recipe: the owner sees the cost as incomplete and no result.
        var dono = (await RcmAsync<DreLido>(client, t.Dono, Dre)).Atual;
        Assert.Equal(((long?)0L, (bool?)false, (long?)null, (long?)null), (dono.CmvCentavos, dono.CustoCompleto, dono.LucroBrutoCentavos, dono.ResultadoCentavos));

        // Denied without the permission (even with the cost one), 401 without a session.
        var semDre = await TokenDeAsync(api, Estoquista, "So custos", Permite("relatorio:ver-custos"), Permite("relatorio:ver-vendas"));
        foreach (var token in (string[])[semDre, t.Garcom])
        {
            using var negado = await SendAsync(client, HttpMethod.Get, Dre, token);
            Assert.Equal(HttpStatusCode.Forbidden, negado.StatusCode);
            Assert.Empty(await negado.Content.ReadAsStringAsync());
        }

        using (var anonimo = await SendAsync(client, HttpMethod.Get, Dre, null))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, anonimo.StatusCode);
        }

        // Another organization sees nothing of it.
        var outra = await RcmAsync<DreLido>(client, t.DonoB, Dre);
        Assert.Equal((0L, 0L, 0), (outra.Atual.ReceitaBrutaCentavos, outra.Atual.DespesasCentavos, outra.Atual.ComandasFechadas));

        foreach (var query in (string[])["?de=2025-01-01&ate=2026-03-10", "?de=2026-03-10&ate=2026-03-09", "?de=ontem"])
        {
            using var invalida = await SendAsync(client, HttpMethod.Get, Dre + query, t.Dono);
            Assert.Equal(HttpStatusCode.BadRequest, invalida.StatusCode);
        }
    }
}
