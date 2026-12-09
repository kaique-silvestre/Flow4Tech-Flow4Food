using System.Net;
using System.Net.Http.Json;
using Flow4Tech.Identidade.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Authorization;
using Flow4Tech.Permissoes.Application;
using Flow4Tech.Permissoes.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0229: the cash closing, losses and courtesies, and the CMV by product reports through the real authenticated routes (real PostgreSQL, application credential with RLS, real sessions, the real
/// outbox worker). The owner holds every permission; the "reader" holds only the three read permissions of the reports, never <c>relatorio:ver-custos</c>.
/// </summary>
public sealed partial class InsumosEndpointsTests
{
    private const string RcmCaixa = "/relatorios/fechamento-de-caixa";
    private const string RcmPerdas = "/relatorios/perdas-e-cortesias";
    private const string RcmCmv = "/relatorios/cmv-por-produto";

    private sealed record RcmTurno(Guid TurnoId, Guid OperadorId, string Dia, long FundoCentavos, long EsperadoCentavos, long ContadoCentavos, long DiferencaCentavos, string Situacao);

    private sealed record RcmOperador(Guid OperadorId, int Turnos, long EsperadoCentavos, long ContadoCentavos, long DiferencaCentavos);

    private sealed record RcmCaixaLido(long EsperadoCentavos, long ContadoCentavos, long DiferencaCentavos, List<RcmOperador> PorOperador, List<RcmTurno> Turnos);

    private sealed record RcmCortesia(Guid ComandaId, string Tipo, string ProdutoNome, int Quantidade, long ValorDeTabelaCentavos, string Motivo, Guid ResponsavelId);

    private sealed record RcmPerda(string InsumoNome, string? UnidadeBase, decimal Quantidade, long? ValorCentavos, string Motivo, Guid ResponsavelId);

    private sealed record RcmPerdasLido(int TotalDeCortesias, long ValorDeTabelaDasCortesiasCentavos, int TotalDePerdas, long? ValorDasPerdasCentavos, List<RcmCortesia> Cortesias, List<RcmPerda> Perdas);

    private sealed record RcmProduto(string ProdutoNome, long Quantidade, long ReceitaCentavos, long? CustoCentavos, long? MargemCentavos, long? CmvPontosBase, bool? CustoCompleto);

    private sealed record RcmCmvLido(long ReceitaCentavos, long? CustoCentavos, long? MargemCentavos, long? CmvPontosBase, List<RcmProduto> Produtos);

    private static async Task AguardarAsync(Func<Task<bool>> pronto)
    {
        using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (!await pronto())
        {
            await Task.Delay(100, limite.Token);
        }
    }

    private async Task<string> LeitorDeRelatoriosAsync(Api api)
    {
        var perfis = api.Services.GetRequiredService<GestaoDePerfis>();
        var dono = new FakeRequest(DonoA, new OrganizationContext(OrgA, UnitA));
        var perfil = await perfis.CriarAsync(dono, "Leitor de relatorios", [new(RuleEffect.Allow, "relatorio:ver-vendas"), new(RuleEffect.Allow, "relatorio:ver-caixa"), new(RuleEffect.Allow, "relatorio:ver-perdas")]);
        Assert.Equal(ResultadoGestao.Ok, perfil.Resultado);
        Assert.Equal(ResultadoGestao.Ok, await perfis.AtribuirAsync(dono, SemCusto, perfil.Id!.Value));
        var versao = (await QueryAsync($"SELECT versao_credencial FROM contas WHERE id = '{SemCusto:D}'", r => r.GetInt32(0))).Single();
        return (await api.Services.GetRequiredService<Sessoes>().IniciarAsync(SemCusto, OrgA, versao, false, new ClienteDaSessao("127.0.0.1", "testes"))).AccessToken;
    }

    private static async Task<string> TextoAsync(HttpClient client, string token, string path)
    {
        using var response = await SendAsync(client, HttpMethod.Get, path, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync();
    }

    private static async Task<T> RcmAsync<T>(HttpClient client, string token, string path)
    {
        using var response = await SendAsync(client, HttpMethod.Get, path, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<(Guid Comanda, Guid Pizza1, Guid Cortesia)> RcmComandaAsync(HttpClient client, string token, Guid pizza, Guid agua, string mesa)
    {
        var comanda = await AbrirAsync(client, token, mesa);
        var rodada = await LancadaAsync(client, token, comanda, new { produtoId = pizza, quantidade = 2 }, new { produtoId = pizza, quantidade = 1 }, new { produtoId = agua, quantidade = 1 });
        return (comanda, rodada.Itens[0].Id, rodada.Itens[1].Id);
    }

    [Fact]
    public async Task Cash_closing_losses_courtesies_and_cmv_come_from_the_events_with_the_frozen_cost_and_survive_a_rebuild()
    {
        await using var api = new Api(_appConnection, "1");
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var (pizza, agua, _) = await CardapioAsync(client, t.Dono);
        var queijo = await InsumoComSaldoAsync(client, t.Dono, "Queijo", 1000m, 5000);
        await GravarFichaAsync(client, HttpMethod.Put, $"{Fichas}/produtos/{pizza}", t.Dono, new { rendimento = 1m, versao = 0, itens = new[] { new { insumoId = queijo, quantidade = 100m } } });
        await OkAsync(client, "/caixa/turnos", t.Dono, new { fundoCentavos = 10_000 });

        // One comanda: 2 pizzas and a water charged, 1 pizza given as a courtesy; paid in cash and closed.
        var (comanda, _, cortesia) = await RcmComandaAsync(client, t.Dono, pizza, agua, "Mesa 1");
        await OkAsync(client, $"/comandas/{comanda}/itens/{cortesia}/cortesia", t.Dono, new { versao = await VersaoAsync(client, t.Dono, comanda), motivo = "aniversario" });
        var conta = await ContaAsync(client, t.Dono, comanda);
        await OkAsync(client, $"/comandas/{comanda}/pagamentos", t.Dono, new { pagamentoId = Guid.NewGuid().ToString("D"), recebidoCentavos = 7150, versao = conta.Versao });
        await OkAsync(client, $"/comandas/{comanda}/fechar", t.Dono, new { versao = await VersaoAsync(client, t.Dono, comanda) });

        // A courtesy of a cancelled item and one of a cancelled comanda are not courtesies any more.
        var (c2, item2, cortesia2) = await RcmComandaAsync(client, t.Dono, pizza, agua, "Mesa 2");
        await OkAsync(client, $"/comandas/{c2}/itens/{cortesia2}/cortesia", t.Dono, new { versao = await VersaoAsync(client, t.Dono, c2), motivo = "erro" });
        await OkAsync(client, $"/comandas/{c2}/itens/{cortesia2}/cancelar", t.Dono, new { versao = await VersaoAsync(client, t.Dono, c2), motivo = "cliente-desistiu" });
        var (c3, _, cortesia3) = await RcmComandaAsync(client, t.Dono, pizza, agua, "Mesa 3");
        await OkAsync(client, $"/comandas/{c3}/itens/{cortesia3}/brinde", t.Dono, new { versao = await VersaoAsync(client, t.Dono, c3), motivo = "degustacao" });
        await OkAsync(client, $"/comandas/{c3}/cancelar", t.Dono, new { versao = await VersaoAsync(client, t.Dono, c3), motivo = "cliente-desistiu" });
        Assert.NotEqual(Guid.Empty, item2);

        // A loss of 200 g of cheese at 5 cents the gram, by the stock keeper.
        _ = await BaixarAsync(client, t.Estoquista, Perdas, new { insumoId = queijo, quantidade = 200m, motivo = "Vencimento", chave = Guid.NewGuid() });

        // The shift closes 100 cents short: expected 10000 float + 7150 cash received.
        using (var fechamento = await SendAsync(client, HttpMethod.Post, "/caixa/turnos/atual/fechar", t.Dono, new { contadoCentavos = 17_050 }))
        {
            Assert.Equal(HttpStatusCode.OK, fechamento.StatusCode);
        }

        await AguardarAsync(async () => (await RcmAsync<RcmCaixaLido>(client, t.Dono, RcmCaixa)).Turnos.Count == 1 && (await RcmAsync<RcmPerdasLido>(client, t.Dono, RcmPerdas)).TotalDePerdas == 1 && (await RcmAsync<RcmCmvLido>(client, t.Dono, RcmCmv)).Produtos.Count == 2);

        // The reads above already hold; wait until the read-model row counts stop moving (the cancelled courtesies may still be on their way).
        var (anterior, iguais) = ("", 0);
        await AguardarAsync(async () =>
        {
            var agora = string.Join(',', await QueryAsync("SELECT (SELECT count(*) FROM relatorio_cortesias WHERE cancelada) || '/' || (SELECT count(*) FROM relatorio_cortesias) || '/' || (SELECT count(*) FROM relatorio_itens_vendidos) || '/' || (SELECT count(*) FROM relatorio_perdas)", r => r.GetString(0)));
            iguais = agora == anterior ? iguais + 1 : 0;
            anterior = agora;
            return iguais >= 5;
        });

        // Cash: the closing as the Caixa module stored it.
        var caixa = await RcmAsync<RcmCaixaLido>(client, t.Dono, RcmCaixa);
        var original = (await QueryAsync("SELECT esperado_centavos, contado_centavos, diferenca_centavos FROM turnos_caixa", r => (r.GetInt64(0), r.GetInt64(1), r.GetInt64(2)))).Single();
        var turno = Assert.Single(caixa.Turnos);
        Assert.Equal(original, (turno.EsperadoCentavos, turno.ContadoCentavos, turno.DiferencaCentavos));
        Assert.Equal((17_150L, 17_050L, -100L, 10_000L, DonoA), (turno.EsperadoCentavos, turno.ContadoCentavos, turno.DiferencaCentavos, turno.FundoCentavos, turno.OperadorId));
        Assert.Equal((17_150L, 17_050L, -100L), (caixa.EsperadoCentavos, caixa.ContadoCentavos, caixa.DiferencaCentavos));
        Assert.Equal((DonoA, 1, -100L), (Assert.Single(caixa.PorOperador).OperadorId, caixa.PorOperador[0].Turnos, caixa.PorOperador[0].DiferencaCentavos));
        Assert.Empty((await RcmAsync<RcmCaixaLido>(client, t.Dono, $"{RcmCaixa}?operadorId={Estoquista:D}")).Turnos);

        // Courtesies: only the one of the closed comanda; losses with the item, reason and who wrote it off.
        var perdas = await RcmAsync<RcmPerdasLido>(client, t.Dono, RcmPerdas);
        var cortesiaLida = Assert.Single(perdas.Cortesias);
        Assert.Equal((1, 3000L, comanda, "cortesia", "Pizza", 1, "aniversario", DonoA), (perdas.TotalDeCortesias, perdas.ValorDeTabelaDasCortesiasCentavos, cortesiaLida.ComandaId, cortesiaLida.Tipo, cortesiaLida.ProdutoNome, cortesiaLida.Quantidade, cortesiaLida.Motivo, cortesiaLida.ResponsavelId));
        var perda = Assert.Single(perdas.Perdas);
        Assert.Equal((1, 1000L, "Queijo", "g", 200m, 1000L, "Vencimento", Estoquista), (perdas.TotalDePerdas, perdas.ValorDasPerdasCentavos, perda.InsumoNome, perda.UnidadeBase, perda.Quantidade, perda.ValorCentavos, perda.Motivo, perda.ResponsavelId));
        Assert.Empty((await RcmAsync<RcmPerdasLido>(client, t.Dono, $"{RcmPerdas}?responsavelId={DonoA:D}")).Perdas);

        // CMV: courtesies apart; the pizza costs 500 each (frozen), the water has no recipe so its cost is incomplete and shows no margin.
        var cmv = await RcmAsync<RcmCmvLido>(client, t.Dono, RcmCmv);
        var (primeiro, segundo) = (cmv.Produtos[0], cmv.Produtos[1]);
        Assert.Equal(("Pizza", 2L, 6000L, (long?)1000L, (long?)5000L, (long?)1667L, (bool?)true), (primeiro.ProdutoNome, primeiro.Quantidade, primeiro.ReceitaCentavos, primeiro.CustoCentavos, primeiro.MargemCentavos, primeiro.CmvPontosBase, primeiro.CustoCompleto));
        Assert.Equal(("Água", 1L, 500L, (long?)0L, (long?)null, (long?)null, (bool?)false), (segundo.ProdutoNome, segundo.Quantidade, segundo.ReceitaCentavos, segundo.CustoCentavos, segundo.MargemCentavos, segundo.CmvPontosBase, segundo.CustoCompleto));
        Assert.Equal((6500L, (long?)1000L, (long?)null, (long?)null), (cmv.ReceitaCentavos, cmv.CustoCentavos, cmv.MargemCentavos, cmv.CmvPontosBase));

        // The recipe changes and cheese gets dearer: what was sold keeps its frozen cost, also after the whole read model is rebuilt from the events.
        await GravarFichaAsync(client, HttpMethod.Put, $"{Fichas}/produtos/{pizza}", t.Dono, new { rendimento = 1m, versao = 1, itens = new[] { new { insumoId = queijo, quantidade = 400m } } });
        var antes = (await TextoAsync(client, t.Dono, RcmCmv), await TextoAsync(client, t.Dono, RcmCaixa), await TextoAsync(client, t.Dono, RcmPerdas));
        await AsOwnerAsync(OrgA, UnitA, async tx =>
        {
            await Exec(tx, "DELETE FROM relatorio_turnos_caixa");
            await Exec(tx, "DELETE FROM relatorio_cortesias");
            await Exec(tx, "DELETE FROM relatorio_perdas");
            await Exec(tx, "DELETE FROM relatorio_itens_vendidos");
        });
        Assert.Empty((await RcmAsync<RcmCmvLido>(client, t.Dono, RcmCmv)).Produtos);
        using (var reconstruir = await SendAsync(client, HttpMethod.Post, "/relatorios/reconstruir", t.Dono))
        {
            Assert.Equal(HttpStatusCode.OK, reconstruir.StatusCode);
        }

        Assert.Equal(antes, (await TextoAsync(client, t.Dono, RcmCmv), await TextoAsync(client, t.Dono, RcmCaixa), await TextoAsync(client, t.Dono, RcmPerdas)));
    }

    [Fact]
    public async Task Without_relatorio_ver_custos_the_http_answer_carries_no_cost_margin_or_cmv_and_the_routes_deny_and_isolate()
    {
        await using var api = new Api(_appConnection, "1");
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var (pizza, agua, _) = await CardapioAsync(client, t.Dono);
        var queijo = await InsumoComSaldoAsync(client, t.Dono, "Queijo", 1000m, 5000);
        await GravarFichaAsync(client, HttpMethod.Put, $"{Fichas}/produtos/{pizza}", t.Dono, new { rendimento = 1m, versao = 0, itens = new[] { new { insumoId = queijo, quantidade = 100m } } });
        await OkAsync(client, "/caixa/turnos", t.Dono, new { fundoCentavos = 0 });
        var (comanda, _, cortesia) = await RcmComandaAsync(client, t.Dono, pizza, agua, "Mesa 1");
        await OkAsync(client, $"/comandas/{comanda}/itens/{cortesia}/cortesia", t.Dono, new { versao = await VersaoAsync(client, t.Dono, comanda), motivo = "aniversario" });
        await OkAsync(client, $"/comandas/{comanda}/pagamentos", t.Dono, new { pagamentoId = Guid.NewGuid().ToString("D"), recebidoCentavos = 7150, versao = await VersaoAsync(client, t.Dono, comanda) });
        await OkAsync(client, $"/comandas/{comanda}/fechar", t.Dono, new { versao = await VersaoAsync(client, t.Dono, comanda) });
        _ = await BaixarAsync(client, t.Estoquista, Perdas, new { insumoId = queijo, quantidade = 200m, motivo = "Vencimento", chave = Guid.NewGuid() });
        await AguardarAsync(async () => (await RcmAsync<RcmPerdasLido>(client, t.Dono, RcmPerdas)).TotalDePerdas == 1 && (await RcmAsync<RcmCmvLido>(client, t.Dono, RcmCmv)).Produtos.Count == 2);
        var leitor = await LeitorDeRelatoriosAsync(api);

        // Allowed without the cost permission: quantities and revenue come, and the body holds no trace of a cost.
        var corpoCmv = await TextoAsync(client, leitor, RcmCmv);
        var corpoPerdas = await TextoAsync(client, leitor, RcmPerdas);
        foreach (var palavra in (string[])["custo", "margem", "cmv", "valorDasPerdas", "valorCentavos"])
        {
            Assert.DoesNotContain(palavra, corpoCmv, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(palavra, corpoPerdas, StringComparison.OrdinalIgnoreCase);
        }

        var cmv = await RcmAsync<RcmCmvLido>(client, leitor, RcmCmv);
        Assert.Equal((6500L, "Pizza", 2L, 6000L), (cmv.ReceitaCentavos, cmv.Produtos[0].ProdutoNome, cmv.Produtos[0].Quantidade, cmv.Produtos[0].ReceitaCentavos));
        var perdas = await RcmAsync<RcmPerdasLido>(client, leitor, RcmPerdas);
        Assert.Equal((1, "Queijo", 200m, (long?)null), (perdas.TotalDePerdas, perdas.Perdas[0].InsumoNome, perdas.Perdas[0].Quantidade, perdas.Perdas[0].ValorCentavos));
        Assert.Empty((await RcmAsync<RcmCaixaLido>(client, leitor, RcmCaixa)).Turnos);

        // The owner, with the permission, does get them.
        Assert.Equal((long?)1000L, (await RcmAsync<RcmCmvLido>(client, t.Dono, RcmCmv)).Produtos[0].CustoCentavos);
        Assert.Contains("custoCentavos", await TextoAsync(client, t.Dono, RcmCmv), StringComparison.Ordinal);

        // Denied (403 with no body) without each permission, 401 without a session; the stock keeper and the waiter hold none of the three.
        foreach (var path in (string[])[RcmCaixa, RcmPerdas, RcmCmv])
        {
            foreach (var token in (string[])[t.Garcom, t.Estoquista])
            {
                using var negado = await SendAsync(client, HttpMethod.Get, path, token);
                Assert.Equal(HttpStatusCode.Forbidden, negado.StatusCode);
                Assert.Empty(await negado.Content.ReadAsStringAsync());
            }

            using var anonimo = await SendAsync(client, HttpMethod.Get, path, null);
            Assert.Equal(HttpStatusCode.Unauthorized, anonimo.StatusCode);
        }

        // Another organization sees none of it.
        Assert.Empty((await RcmAsync<RcmCaixaLido>(client, t.DonoB, RcmCaixa)).Turnos);
        var outra = await RcmAsync<RcmPerdasLido>(client, t.DonoB, RcmPerdas);
        Assert.Equal((0, 0), (outra.TotalDeCortesias, outra.TotalDePerdas));
        Assert.Empty((await RcmAsync<RcmCmvLido>(client, t.DonoB, RcmCmv)).Produtos);

        // A period of more than 366 days or backwards is a 400.
        foreach (var query in (string[])["?de=2025-01-01&ate=2026-03-10", "?de=2026-03-10&ate=2026-03-09", "?de=ontem"])
        {
            foreach (var path in (string[])[RcmCaixa, RcmPerdas, RcmCmv])
            {
                using var invalida = await SendAsync(client, HttpMethod.Get, path + query, t.Dono);
                Assert.Equal(HttpStatusCode.BadRequest, invalida.StatusCode);
            }
        }
    }
}
