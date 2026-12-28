using System.Net;
using System.Net.Http.Json;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0370: the budget by expense category through the real authenticated route over PostgreSQL. What was spent is the DRE's by accrual, split among units included; copying never overwrites; each route asks its own
/// permission and one organization never sees another's.
/// </summary>
public sealed partial class InsumosEndpointsTests
{
    private const string Orcamento = "/financeiro/orcamento";

    private sealed record OrCategoria(Guid CategoriaId, string Categoria, string Grupo, bool Ativa, long? OrcadoCentavos, long GastoCentavos, long? FaltaCentavos, int? Percentual, int Faixa);

    private sealed record OrMes(DateOnly Mes, long OrcadoCentavos, long GastoCentavos, long GastoComOrcamentoCentavos, long FaltaCentavos, int CopiaveisDoMesAnterior, List<OrCategoria> Categorias)
    {
        public OrCategoria De(Guid id) => Categorias.Single(c => c.CategoriaId == id);
    }

    private sealed record OrCopia(int Copiadas);

    private static async Task<OrMes> OrcamentoAsync(HttpClient client, string token, string mes)
    {
        using var response = await SendAsync(client, HttpMethod.Get, $"{Orcamento}?mes={mes}", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<OrMes>())!;
    }

    private static async Task<HttpStatusCode> DefinirOrcamentoAsync(HttpClient client, string token, string mes, params (Guid Categoria, long? Valor)[] itens)
    {
        using var response = await SendAsync(client, HttpMethod.Put, Orcamento, token, new { mes, itens = itens.Select(i => new { categoriaDeDespesaId = i.Categoria, valorCentavos = i.Valor }).ToArray() });
        return response.StatusCode;
    }

    private static async Task<int> CopiarOrcamentoAsync(HttpClient client, string token, string mes)
    {
        using var response = await SendAsync(client, HttpMethod.Post, $"{Orcamento}/copia", token, new { mes });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<OrCopia>())!.Copiadas;
    }

    [Fact]
    public async Task What_was_spent_is_the_expense_of_the_dre_by_accrual_in_the_month_with_the_split_among_units()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var filial = Guid.CreateVersion7();
        await AsOwnerAsync(OrgA, UnitA, tx => Exec(tx, "INSERT INTO unidades (id, organizacao_id, nome) VALUES (@u, @o, 'Filial')", ("u", filial), ("o", OrgA)));
        var aluguel = await CategoriaAsync(client, t.Dono, "Aluguel");
        var pessoal = await CategoriaAsync(client, t.Dono, "Pessoal");
        var insumos = await CategoriaAsync(client, t.Dono, "Insumos e mercadorias");
        async Task<CpConta> Conta(Guid categoria, long valor, string vence) => Assert.Single(await CriarContaAsync(client, t.Dono, new { descricao = "Conta de teste", categoriaId = categoria, valorCentavos = valor, venceEm = vence }));

        // Split 60/40 with a cent left over; one on each edge of the month; one the month before and one after; one cancelled; one of the cost of goods, which takes no budget.
        var dividida = await Conta(aluguel, 10_001, "2089-05-31");
        using (var rateio = await SendAsync(client, HttpMethod.Put, $"{ContasAPagar}/{dividida.Id:D}/rateio", t.Dono, new { partilhas = new[] { new { unidadeDoRateioId = UnitA, percentualBp = 6_000 }, new { unidadeDoRateioId = filial, percentualBp = 4_000 } } }))
        {
            Assert.Equal(HttpStatusCode.OK, rateio.StatusCode);
        }

        _ = await Conta(pessoal, 3_000, "2089-05-01");
        _ = await Conta(pessoal, 777, "2089-04-30");
        _ = await Conta(pessoal, 888, "2089-06-01");
        _ = await Conta(insumos, 5_555, "2089-05-10");
        var cancelada = await Conta(pessoal, 9_999, "2089-05-15");
        using (var cancelar = await SendAsync(client, HttpMethod.Post, $"{ContasAPagar}/{cancelada.Id:D}/cancelamento", t.Dono, new { motivo = "Lançada errada" }))
        {
            Assert.Equal(HttpStatusCode.OK, cancelar.StatusCode);
        }

        // A bill due in June that belongs to May counts in May, as in the DRE.
        var competencia = await Conta(pessoal, 400, "2089-06-20");
        await AsOwnerAsync(OrgA, UnitA, tx => Exec(tx, "UPDATE contas_pagar SET competencia = '2089-05-20' WHERE id = @i", ("i", competencia.Id)));

        Assert.Equal(HttpStatusCode.NoContent, await DefinirOrcamentoAsync(client, t.Dono, "2089-05-01", (aluguel, 6_001)));
        var mes = await OrcamentoAsync(client, t.Dono, "2089-05-17");
        var dre = await RcmAsync<DreCompleto>(client, t.Dono, $"{Dre}?de=2089-05-01&ate=2089-05-31&regime=competencia");

        Assert.Equal(new DateOnly(2089, 5, 1), mes.Mes);
        Assert.Equal((9_401L, dre.Atual.Plano.DespesasCentavos), (mes.GastoCentavos, mes.GastoCentavos));
        Assert.Equal(
            dre.Atual.Plano.Grupos.Select(g => (g.Grupo, g.TotalCentavos)).Order(),
            mes.Categorias.Where(c => c.GastoCentavos > 0).GroupBy(c => c.Grupo).Select(g => (g.Key, g.Sum(c => c.GastoCentavos))).Order());
        Assert.DoesNotContain(mes.Categorias, c => c.Grupo is "cmv" or "deducoes" or "receitas");

        // With a budget: used up to the cent. Without: only what was spent.
        Assert.Equal((6_001L, 6_001L, 0L, 100, 100), (mes.De(aluguel).OrcadoCentavos!.Value, mes.De(aluguel).GastoCentavos, mes.De(aluguel).FaltaCentavos!.Value, mes.De(aluguel).Percentual!.Value, mes.De(aluguel).Faixa));
        Assert.Equal((null, 3_400L, null, null, 0), (mes.De(pessoal).OrcadoCentavos, mes.De(pessoal).GastoCentavos, mes.De(pessoal).FaltaCentavos, mes.De(pessoal).Percentual, mes.De(pessoal).Faixa));
        Assert.Equal((6_001L, 6_001L, 0L), (mes.OrcadoCentavos, mes.GastoComOrcamentoCentavos, mes.FaltaCentavos));
    }

    [Fact]
    public async Task Copying_fills_only_what_is_empty_repeating_it_is_harmless_and_each_change_is_audited()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var aluguel = await CategoriaAsync(client, t.Dono, "Aluguel");
        var pessoal = await CategoriaAsync(client, t.Dono, "Pessoal");
        Guid velha;
        using (var criada = await SendAsync(client, HttpMethod.Post, "/financeiro/categorias", t.Dono, new { nome = "Categoria antiga" }))
        {
            velha = (await criada.Content.ReadFromJsonAsync<CpCategoria>())!.Id;
        }

        Assert.Equal(HttpStatusCode.NoContent, await DefinirOrcamentoAsync(client, t.Dono, "2089-04-01", (aluguel, 500_000), (pessoal, 900_000), (velha, 100)));
        using (var desativada = await SendAsync(client, HttpMethod.Patch, $"/financeiro/categorias/{velha:D}", t.Dono, new { ativo = false }))
        {
            Assert.Equal(HttpStatusCode.OK, desativada.StatusCode);
        }

        // May already has its own rent: the copy brings the staff only, never the deactivated category.
        Assert.Equal(HttpStatusCode.NoContent, await DefinirOrcamentoAsync(client, t.Dono, "2089-05-20", (aluguel, 550_000)));
        Assert.Equal(1, (await OrcamentoAsync(client, t.Dono, "2089-05-01")).CopiaveisDoMesAnterior);
        Assert.Equal(1, await CopiarOrcamentoAsync(client, t.Dono, "2089-05-01"));
        var maio = await OrcamentoAsync(client, t.Dono, "2089-05-01");
        Assert.Equal((550_000L, 900_000L, 0), (maio.De(aluguel).OrcadoCentavos!.Value, maio.De(pessoal).OrcadoCentavos!.Value, maio.CopiaveisDoMesAnterior));
        Assert.DoesNotContain(maio.Categorias, c => c.CategoriaId == velha);
        Assert.Equal(0, await CopiarOrcamentoAsync(client, t.Dono, "2089-05-01"));

        // Null takes it away; the others stay. The month before is untouched.
        Assert.Equal(HttpStatusCode.NoContent, await DefinirOrcamentoAsync(client, t.Dono, "2089-05-01", (pessoal, null)));
        maio = await OrcamentoAsync(client, t.Dono, "2089-05-01");
        Assert.Equal((550_000L, null), (maio.De(aluguel).OrcadoCentavos, maio.De(pessoal).OrcadoCentavos));
        var abril = await OrcamentoAsync(client, t.Dono, "2089-04-01");
        Assert.Equal((500_000L, 900_000L, false), (abril.De(aluguel).OrcadoCentavos, abril.De(pessoal).OrcadoCentavos, abril.De(velha).Ativa));

        // Repeating what is already so writes nothing and audits nothing.
        Assert.Equal(HttpStatusCode.NoContent, await DefinirOrcamentoAsync(client, t.Dono, "2089-05-01", (aluguel, 550_000)));
        var trilha = await QueryAsync("SELECT acao, objeto_id FROM auditoria_registros WHERE objeto_tipo = 'orcamento' ORDER BY sequencia", r => (r.GetString(0), r.GetString(1)));
        Assert.Equal([("orcamento:definir", "2089-04"), ("orcamento:definir", "2089-05"), ("orcamento:copiar", "2089-05"), ("orcamento:definir", "2089-05")], trilha);

        // A category with a budget is not deleted: it is deactivated, like one with bills.
        Assert.Equal((HttpStatusCode.Conflict, "categoria-em-uso"), await ResultadoAsync(await SendAsync(client, HttpMethod.Delete, $"/financeiro/categorias/{velha:D}", t.Dono)));
    }

    [Fact]
    public async Task Each_route_asks_its_permission_bad_input_changes_nothing_and_another_organization_reaches_nothing()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var leitor = await TokenDeAsync(api, SemCusto, "Leitor do orçamento", Permite("orcamento:ver"));
        var gestor = await TokenDeAsync(api, Garcom, "Gestor do orçamento", Permite("orcamento:gerenciar"));
        var sem = await TokenDeAsync(api, Estoquista, "Sem orçamento", Permite("conta-pagar:ver"));
        var aluguel = await CategoriaAsync(client, t.Dono, "Aluguel");
        var insumos = await CategoriaAsync(client, t.Dono, "Insumos e mercadorias");
        const string Mes = "2089-05-01";

        Assert.Equal(HttpStatusCode.NoContent, await DefinirOrcamentoAsync(client, gestor, Mes, (aluguel, 1_000)));
        Assert.Equal(1_000L, (await OrcamentoAsync(client, leitor, Mes)).De(aluguel).OrcadoCentavos);
        foreach (var token in new[] { leitor, sem })
        {
            Assert.Equal(HttpStatusCode.Forbidden, await DefinirOrcamentoAsync(client, token, Mes, (aluguel, 2_000)));
            using var copia = await SendAsync(client, HttpMethod.Post, $"{Orcamento}/copia", token, new { mes = Mes });
            Assert.Equal(HttpStatusCode.Forbidden, copia.StatusCode);
        }

        foreach (var token in new[] { gestor, sem })
        {
            using var leitura = await SendAsync(client, HttpMethod.Get, Orcamento, token);
            Assert.Equal(HttpStatusCode.Forbidden, leitura.StatusCode);
        }

        // Bad input: all or nothing.
        Assert.Equal(HttpStatusCode.BadRequest, await DefinirOrcamentoAsync(client, gestor, Mes));
        Assert.Equal(HttpStatusCode.BadRequest, await DefinirOrcamentoAsync(client, gestor, Mes, (aluguel, 0)));
        Assert.Equal(HttpStatusCode.BadRequest, await DefinirOrcamentoAsync(client, gestor, Mes, (aluguel, 5), (aluguel, 6)));
        Assert.Equal(HttpStatusCode.BadRequest, await DefinirOrcamentoAsync(client, gestor, "1999-12-31", (aluguel, 5)));
        Assert.Equal(HttpStatusCode.NotFound, await DefinirOrcamentoAsync(client, gestor, Mes, (aluguel, 5), (insumos, 6)));
        Assert.Equal(HttpStatusCode.NotFound, await DefinirOrcamentoAsync(client, gestor, Mes, (aluguel, 5), (Guid.CreateVersion7(), 6)));

        // The other organization names A's category: the same answer as an unknown one; and its own month is empty.
        Assert.Equal(HttpStatusCode.NotFound, await DefinirOrcamentoAsync(client, t.DonoB, Mes, (aluguel, 5)));
        var deB = await OrcamentoAsync(client, t.DonoB, Mes);
        Assert.Equal((0L, 0L, 0), (deB.OrcadoCentavos, deB.GastoCentavos, deB.CopiaveisDoMesAnterior));
        Assert.DoesNotContain(deB.Categorias, c => c.CategoriaId == aluguel);
        Assert.Equal(1_000L, (await OrcamentoAsync(client, leitor, Mes)).De(aluguel).OrcadoCentavos);
    }
}
