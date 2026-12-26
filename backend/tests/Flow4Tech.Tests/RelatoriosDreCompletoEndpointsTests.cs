using System.Net;
using System.Globalization;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0304: the DRE by the chart of accounts through the real authenticated route (real PostgreSQL, RLS, real sessions): regimes, operator fees, the split among units, the consolidation and the composition of a line.
/// </summary>
public sealed partial class InsumosEndpointsTests
{
    private sealed record DrePlanoGrupo(string Grupo, long TotalCentavos);

    private sealed record DrePlano(long ReceitaBrutaCentavos, long DescontosCentavos, long CortesiasCentavos, long EstornosCentavos, long TaxasDeOperadoraCentavos, long DeducoesCentavos, long ReceitaLiquidaCentavos, long? CmvCentavos, long? MargemDeContribuicaoCentavos, long DespesasCentavos, List<DrePlanoGrupo> Grupos, long? ResultadoCentavos);

    private sealed record DreCompletoPeriodo(string De, long DespesasCentavos, DrePlano Plano);

    private sealed record DreCompletoUnidade(Guid UnidadeId, string Nome, DreCompletoPeriodo Atual);

    private sealed record DreCompleto(string RegimeDasDespesas, DreCompletoPeriodo Atual, DreCompletoPeriodo Anterior, DreCompletoPeriodo AnoAnterior, List<Guid> Unidades, List<DreCompletoUnidade> PorUnidade);

    private sealed record DreItem(Guid UnidadeId, string Descricao, long ValorCentavos);

    private sealed record DreComposicao(string Linha, long TotalCentavos, List<DreItem> Itens);

    private static string DiaTexto(DateOnly dia) => dia.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    [Fact]
    public async Task Regimes_fees_and_commissions_fall_on_the_right_lines_and_a_line_composition_adds_up_to_its_value()
    {
        await using var api = new Api(_appConnection, "1");
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var (pizza, _, _) = await CardapioAsync(client, t.Dono);
        var queijo = await InsumoComSaldoAsync(client, t.Dono, "Queijo", 1000m, 5000);
        await GravarFichaAsync(client, HttpMethod.Put, $"{Fichas}/produtos/{pizza}", t.Dono, new { rendimento = 1m, versao = 0, itens = new[] { new { insumoId = queijo, quantidade = 100m } } });
        await OkAsync(client, "/caixa/turnos", t.Dono, new { fundoCentavos = 0 });
        _ = await DreVendaAsync(client, t.Dono, pizza, "Mesa 1");
        await AguardarAsync(async () => (await RcmAsync<DreCompleto>(client, t.Dono, Dre)).Atual.Plano.ReceitaBrutaCentavos == 6600);
        var hoje = DateOnly.Parse((await RcmAsync<DreCompleto>(client, t.Dono, Dre)).Atual.De, CultureInfo.InvariantCulture);

        // A commission (staff) and the rent: the rent is due far ahead and paid today; its accrual date is set to a month ago, so the regimes see it on different days.
        var pessoal = await CategoriaAsync(client, t.Dono, "Pessoal");
        var aluguel = await CategoriaAsync(client, t.Dono, "Aluguel");
        var comissao = Assert.Single(await CriarContaAsync(client, t.Dono, new { descricao = "Comissao do garcom", categoriaId = pessoal, valorCentavos = 1000, venceEm = Futuro }));
        var renda = Assert.Single(await CriarContaAsync(client, t.Dono, new { descricao = "Aluguel", categoriaId = aluguel, valorCentavos = 2000, venceEm = Futuro }));
        foreach (var conta in new[] { comissao, renda })
        {
            using var paga = await PagarAsync(client, t.Dono, conta.Id, conta.ValorCentavos, pagoEm: hoje);
            Assert.Equal(HttpStatusCode.OK, paga.StatusCode);
        }

        // The card operator kept 150 of the sale.
        await AsOwnerAsync(OrgA, UnitA, tx => Exec(
            tx,
            """
            INSERT INTO contas_receber (id, organizacao_id, unidade_id, origem, operadora, metodo_nome, bruto_centavos, taxa_bp, taxa_fixa_centavos, taxa_centavos, liquido_centavos, prazo_dias, prazo_util, previsto_em, situacao, criada_em, atualizada_em)
            VALUES (@i, @o, @u, 'repasse', 'Stone', 'Credito', 3000, 500, 0, 150, 2850, 30, false, current_date + 30, 'aberta', now(), now())
            """,
            ("i", Guid.CreateVersion7()), ("o", OrgA), ("u", UnitA)));
        var taxaDia = (await QueryAsync("SELECT (criada_em AT TIME ZONE 'UTC')::date FROM contas_receber", r => DateOnly.FromDateTime(r.GetDateTime(0)))).Single();
        var periodo = $"de={DiaTexto(hoje < taxaDia ? hoje : taxaDia)}&ate={DiaTexto(hoje > taxaDia ? hoje : taxaDia)}";

        // Default regime: cash. The numbers of the old fields are the old ones; the plan adds the fee as a deduction and the commission under staff.
        var caixa = await RcmAsync<DreCompleto>(client, t.Dono, $"{Dre}?{periodo}");
        Assert.Equal("caixa", caixa.RegimeDasDespesas);
        Assert.Equal(3000L, caixa.Atual.DespesasCentavos);
        var plano = caixa.Atual.Plano;
        Assert.Equal((6600L, 150L, 6450L, (long?)1000L, (long?)5450L, 3000L, (long?)2450L), (plano.ReceitaBrutaCentavos, plano.TaxasDeOperadoraCentavos, plano.ReceitaLiquidaCentavos, plano.CmvCentavos, plano.MargemDeContribuicaoCentavos, plano.DespesasCentavos, plano.ResultadoCentavos));
        Assert.Equal([("ocupacao", 2000L), ("pessoal", 1000L)], plano.Grupos.Select(g => (g.Grupo, g.TotalCentavos)));

        // Accrual: the bills count on their accrual date (the due date here: 2090), not on the day paid.
        var competencia = await RcmAsync<DreCompleto>(client, t.Dono, $"{Dre}?{periodo}&regime=competencia");
        Assert.Equal(("competencia", 0L), (competencia.RegimeDasDespesas, competencia.Atual.DespesasCentavos));
        await AsOwnerAsync(OrgA, UnitA, tx => Exec(tx, "UPDATE contas_pagar SET competencia = @d WHERE id = @i", ("d", hoje), ("i", renda.Id)));
        var depois = await RcmAsync<DreCompleto>(client, t.Dono, $"{Dre}?{periodo}&regime=competencia");
        Assert.Equal([("ocupacao", 2000L)], depois.Atual.Plano.Grupos.Select(g => (g.Grupo, g.TotalCentavos)));
        var tarde = await RcmAsync<DreCompleto>(client, t.Dono, $"{Dre}?de=2090-01-01&ate=2090-01-31&regime=competencia");
        Assert.Equal([("pessoal", 1000L)], tarde.Atual.Plano.Grupos.Select(g => (g.Grupo, g.TotalCentavos)));

        // The composition of a line adds up to the line.
        var pessoalLinha = await RcmAsync<DreComposicao>(client, t.Dono, $"{Dre}/composicao?{periodo}&linha=despesas:pessoal");
        Assert.Equal(1000L, pessoalLinha.TotalCentavos);
        Assert.Equal("Comissao do garcom", Assert.Single(pessoalLinha.Itens).Descricao);
        var taxas = await RcmAsync<DreComposicao>(client, t.Dono, $"{Dre}/composicao?{periodo}&linha=taxas-de-operadora");
        Assert.Equal((plano.TaxasDeOperadoraCentavos, plano.TaxasDeOperadoraCentavos), (taxas.TotalCentavos, taxas.Itens.Sum(i => i.ValorCentavos)));
        var cmv = await RcmAsync<DreComposicao>(client, t.Dono, $"{Dre}/composicao?{periodo}&linha=cmv");
        Assert.Equal((plano.CmvCentavos!.Value, plano.CmvCentavos.Value), (cmv.TotalCentavos, cmv.Itens.Sum(i => i.ValorCentavos)));

        // Bad regime, bad line: 400; the cost line without the cost permission: 403.
        foreach (var query in (string[])[$"{Dre}?regime=outro", $"{Dre}/composicao?linha=lucro", $"{Dre}/composicao"])
        {
            using var invalida = await SendAsync(client, HttpMethod.Get, query, t.Dono);
            Assert.Equal(HttpStatusCode.BadRequest, invalida.StatusCode);
        }

        var leitor = await TokenDeAsync(api, SemCusto, "Leitor do DRE", Permite("financeiro:ver-dre"));
        using var semCusto = await SendAsync(client, HttpMethod.Get, $"{Dre}/composicao?{periodo}&linha=cmv", leitor);
        Assert.Equal(HttpStatusCode.Forbidden, semCusto.StatusCode);
        var corpo = await TextoAsync(client, leitor, $"{Dre}?{periodo}");
        foreach (var palavra in (string[])["cmv", "margem", "resultado"])
        {
            Assert.DoesNotContain(palavra, corpo, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task A_split_bill_lands_on_each_unit_to_the_cent_the_consolidation_adds_up_and_more_than_one_unit_needs_its_permission()
    {
        await using var api = new Api(_appConnection, "1");
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var filial = Guid.CreateVersion7();
        await AsOwnerAsync(OrgA, UnitA, tx => Exec(tx, "INSERT INTO unidades (id, organizacao_id, nome) VALUES (@u, @o, 'Filial')", ("u", filial), ("o", OrgA)));
        var hoje = DateOnly.Parse((await RcmAsync<DreCompleto>(client, t.Dono, Dre)).Atual.De, CultureInfo.InvariantCulture);
        var conta = await UmaContaAsync(client, t.Dono, 10_001, descricao: "Contador");
        var feito = await SendAsync(client, HttpMethod.Put, $"{ContasAPagar}/{conta.Id:D}/rateio", t.Dono, new { partilhas = new[] { new { unidadeDoRateioId = UnitA, percentualBp = 6_000 }, new { unidadeDoRateioId = filial, percentualBp = 4_000 } } });
        Assert.Equal(HttpStatusCode.OK, feito.StatusCode);
        using (var paga = await PagarAsync(client, t.Dono, conta.Id, 10_001, pagoEm: hoje))
        {
            Assert.Equal(HttpStatusCode.OK, paga.StatusCode);
        }

        var dia = DiaTexto(hoje);
        var ambas = $"unidades={UnitA:D}&unidades={filial:D}";
        var dre = await RcmAsync<DreCompleto>(client, t.Dono, $"{Dre}?de={dia}&ate={dia}&{ambas}");
        Assert.Equal([(UnitA, 6_001L), (filial, 4_000L)], dre.PorUnidade.OrderBy(u => u.Nome == "Filial").Select(u => (u.UnidadeId, u.Atual.DespesasCentavos)));
        Assert.Equal(10_001L, dre.Atual.DespesasCentavos);
        Assert.Equal(dre.Atual.Plano.DespesasCentavos, dre.PorUnidade.Sum(u => u.Atual.Plano.DespesasCentavos));
        Assert.NotNull(dre.AnoAnterior);
        Assert.Equal(2, dre.Unidades.Count);

        // The session's own unit alone: only its share, no side by side.
        var propria = await RcmAsync<DreCompleto>(client, t.Dono, $"{Dre}?de={dia}&ate={dia}");
        Assert.Equal((6_001L, 0), (propria.Atual.DespesasCentavos, propria.PorUnidade.Count));
        var composicao = await RcmAsync<DreComposicao>(client, t.Dono, $"{Dre}/composicao?de={dia}&ate={dia}&{ambas}&linha=despesas:{dre.Atual.Plano.Grupos.Single().Grupo}");
        Assert.Equal((10_001L, 2), (composicao.TotalCentavos, composicao.Itens.Count));

        // Without relatorio:ver-todas-unidades: own unit fine, any other unit denied, an unknown unit is a bad request.
        var leitor = await TokenDeAsync(api, SemCusto, "Leitor do DRE", Permite("financeiro:ver-dre"));
        Assert.Equal(6_001L, (await RcmAsync<DreCompleto>(client, leitor, $"{Dre}?de={dia}&ate={dia}")).Atual.DespesasCentavos);
        using (var negada = await SendAsync(client, HttpMethod.Get, $"{Dre}?de={dia}&ate={dia}&{ambas}", leitor))
        {
            Assert.Equal(HttpStatusCode.Forbidden, negada.StatusCode);
        }

        using (var desconhecida = await SendAsync(client, HttpMethod.Get, $"{Dre}?de={dia}&ate={dia}&unidades={Guid.NewGuid():D}", t.Dono))
        {
            Assert.Equal(HttpStatusCode.BadRequest, desconhecida.StatusCode);
        }

        using var deOutra = await SendAsync(client, HttpMethod.Get, $"{Dre}?de={dia}&ate={dia}&unidades={UnitB:D}", t.Dono);
        Assert.Equal(HttpStatusCode.BadRequest, deOutra.StatusCode);
    }
}
