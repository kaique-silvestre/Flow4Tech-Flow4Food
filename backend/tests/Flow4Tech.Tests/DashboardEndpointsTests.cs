using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Authorization;
using Flow4Tech.Permissoes.Application;
using Flow4Tech.Permissoes.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0231: the dashboard through the real authenticated routes (real PostgreSQL, application credential with RLS, real sessions, the real outbox worker). The owner holds every permission; the "reader" holds the
/// dashboard and the sales report only, never the cost permission nor the permissions of stock, purchases, bills or commissions.
/// </summary>
public sealed partial class InsumosEndpointsTests
{
    private const string Dash = "/relatorios/dashboard";
    private const string DashWidgets = "/relatorios/dashboard/widgets";

    private sealed record DshPlacar(long HojeCentavos, long OntemCentavos, long MesCentavos, long MesAnteriorCentavos);

    private sealed record DshSaude(long LiquidoCentavos, int ComandasFechadas, long? TicketMedioCentavos, long? CustoCentavos, long? CmvPontosBase, long? LucroEstimadoCentavos, bool? CustoCompleto);

    private sealed record DshAberta(Guid ComandaId, int Numero, int MinutosAberta);

    private sealed record DshComandas(int Abertas, int FechadasHoje, List<DshAberta> MaisAntigas);

    private sealed record DshHora(int Hora, int Comandas, long TotalCentavos);

    private sealed record DshCelula(int DiaDaSemana, int Hora, int Comandas, long TotalCentavos);

    private sealed record DshForma(string Metodo, long AplicadoCentavos, long LiquidoCentavos);

    private sealed record DshGarcom(Guid GarcomId, int Comandas, long TotalCentavos);

    private sealed record DshGarcons(List<DshGarcom> DoDia, List<DshGarcom> TopDoMes);

    private sealed record DshProduto(string Nome, long Quantidade, long ReceitaCentavos, long? CmvPontosBase);

    private sealed record DshTotal(int Total);

    private sealed record DshCortesias(int Cortesias, long ValorDeTabelaDasCortesiasCentavos, int Perdas, long? ValorDasPerdasCentavos);

    private sealed record DshComissoes(long AbertaCentavos, int Garcons);

    private sealed record DshDia(string Dia, long LiquidoCentavos);

    private sealed record DshMes(int Mes, long LiquidoCentavos);

    private sealed record DshPendencia(string Tipo, int Quantidade, long? ValorCentavos, string Rota);

    private sealed record DshLido(
        string Hoje,
        List<string> Widgets,
        DshPlacar? Placar,
        DshSaude? SaudeDoDia,
        DshComandas? Comandas,
        List<DshHora>? PorHora,
        List<DshCelula>? MapaDeCalor,
        List<DshForma>? FormasDePagamento,
        DshGarcons? Garcons,
        List<DshProduto>? TopProdutos,
        DshTotal? EstoqueEmAtencao,
        DshTotal? ComprasAgendadas,
        DshCortesias? CortesiasEPerdas,
        DshComissoes? Comissoes,
        List<DshDia>? HistoricoDiario,
        List<DshMes>? ResumoAnual,
        List<DshPendencia> Pendencias);

    private sealed record DshTotaisDeVendas(long LiquidoCentavos);

    private sealed record DshVendas(DshTotaisDeVendas Totais);

    private sealed record DshCatalogo(string Id, string Permissao);

    private sealed record DshPorPerfil(Guid PerfilId, List<string> Widgets);

    private sealed record DshConfiguracao(List<DshCatalogo> Catalogo, List<DshPorPerfil> PorPerfil);

    private static readonly string[] ApenasContas = ["contas-atrasadas"];

    private static readonly string[] Repetidos = ["garcons", "placar", "garcons"];

    private static readonly string[] ComInventado = ["placar", "inventado"];

    private static readonly string[] SoPlacar = ["placar"];

    private static readonly string[] ListaDeCamposDeSeguranca = ["custo", "cmv", "lucro", "margem", "estoqueEmAtencao", "comissoes", "cortesiasEPerdas", "valorDasPerdas"];

    private static readonly string[] WidgetsDeVendas = ["placar", "saude-do-dia", "comandas-abertas", "por-hora", "mapa-de-calor", "formas-de-pagamento", "garcons", "top-produtos", "historico-diario", "resumo-anual"];

    private static readonly string[] TodasAsPendencias = ["caixa-aberto-ha-muito-tempo", "comissoes-a-pagar", "compras-a-receber", "contas-atrasadas", "contas-vencendo", "divergencias-a-aprovar", "estoque-baixo"];

    private static readonly string[] AuditoriaDoDashboard = ["dashboard:widgets-definir", "dashboard:widgets-definir", "dashboard:widgets-definir", "dashboard:widgets-restaurar"];

    private static async Task<DshLido> DashAsync(HttpClient client, string token) => await RcmAsync<DshLido>(client, token, Dash);

    private async Task<(string Token, Guid PerfilId)> LeitorDoDashboardAsync(Api api, params string[] permissoes)
    {
        var perfis = api.Services.GetRequiredService<GestaoDePerfis>();
        var dono = new FakeRequest(DonoA, new OrganizationContext(OrgA, UnitA));
        var perfil = await perfis.CriarAsync(dono, $"Leitor do dashboard {Guid.NewGuid():N}", [.. permissoes.Select(p => new RegraDeAcesso(RuleEffect.Allow, p))]);
        Assert.Equal(ResultadoGestao.Ok, perfil.Resultado);
        Assert.Equal(ResultadoGestao.Ok, await perfis.AtribuirAsync(dono, SemCusto, perfil.Id!.Value));
        var versao = (await QueryAsync($"SELECT versao_credencial FROM contas WHERE id = '{SemCusto:D}'", r => r.GetInt32(0))).Single();
        var token = (await api.Services.GetRequiredService<Flow4Tech.Identidade.Application.Sessoes>().IniciarAsync(SemCusto, OrgA, versao, false, new Flow4Tech.Identidade.Application.ClienteDaSessao("127.0.0.1", "testes"))).AccessToken;
        return (token, perfil.Id!.Value);
    }

    private static async Task<long> VendasLiquidasAsync(HttpClient client, string token, DateOnly de, DateOnly ate)
    {
        var soma = 0L;
        for (var dia = de; dia <= ate; dia = dia.AddDays(1))
        {
            soma += (await RcmAsync<DshVendas>(client, token, $"/relatorios/vendas-do-dia?dia={dia:yyyy-MM-dd}")).Totais.LiquidoCentavos;
        }

        return soma;
    }

    [Fact]
    public async Task The_dashboard_agrees_with_the_reports_and_lists_only_what_the_owner_may_solve_with_the_screen_to_go_to()
    {
        await using var api = new Api(_appConnection, "1");
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var (pizza, agua, _) = await CardapioAsync(client, t.Dono);
        var queijo = await InsumoComSaldoAsync(client, t.Dono, "Queijo", 1000m, 5000);
        await GravarFichaAsync(client, HttpMethod.Put, $"{Fichas}/produtos/{pizza}", t.Dono, new { rendimento = 1m, versao = 0, itens = new[] { new { insumoId = queijo, quantidade = 100m } } });
        await OkAsync(client, "/caixa/turnos", t.Dono, new { fundoCentavos = 10_000 });

        // One comanda sold, paid in cash and closed (2 pizzas and a water charged, a pizza as a courtesy); another stays open.
        var (comanda, _, cortesia) = await RcmComandaAsync(client, t.Dono, pizza, agua, "Mesa 1");
        await OkAsync(client, $"/comandas/{comanda}/itens/{cortesia}/cortesia", t.Dono, new { versao = await VersaoAsync(client, t.Dono, comanda), motivo = "aniversario" });
        await OkAsync(client, $"/comandas/{comanda}/pagamentos", t.Dono, new { pagamentoId = Guid.NewGuid().ToString("D"), recebidoCentavos = 7150, versao = (await ContaAsync(client, t.Dono, comanda)).Versao });
        await OkAsync(client, $"/comandas/{comanda}/fechar", t.Dono, new { versao = await VersaoAsync(client, t.Dono, comanda) });
        _ = await RcmComandaAsync(client, t.Dono, pizza, agua, "Mesa 2");
        _ = await BaixarAsync(client, t.Estoquista, Perdas, new { insumoId = queijo, quantidade = 200m, motivo = "Vencimento", chave = Guid.NewGuid() });

        // Stock under its limit, a purchase waiting, a bill overdue and another due soon.
        using (var regra = await SendAsync(client, HttpMethod.Put, $"{Rota}/{queijo}/alerta", t.Estoquista, new { tipo = "fixo", valor = 900m, versao = 0 }))
        {
            Assert.Equal(HttpStatusCode.NoContent, regra.StatusCode);
        }

        var fornecedor = await FornecedorAsync(client, t.Estoquista, new { nome = "Alvorada" });
        _ = await ComprarAsync(client, t.Estoquista, Agendada(fornecedor.Id, queijo, 10m, 500));
        _ = await UmaContaAsync(client, t.Dono, 10_000, DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-3), "Aluguel atrasado");
        _ = await UmaContaAsync(client, t.Dono, 5_000, DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1), "Luz");

        await AguardarAsync(async () =>
        {
            var d = await DashAsync(client, t.Dono);
            return d.Placar?.HojeCentavos == 7150 && d.Comandas is { Abertas: 1, FechadasHoje: 1 } && d.CortesiasEPerdas is { Perdas: 1, Cortesias: 1 } && d.TopProdutos?.Count == 2 && d.EstoqueEmAtencao?.Total == 1;
        });

        // Yesterday, last month and the other things the sales events cannot give here: rows of the read model, a commission owed, a shift open for too long and a closed one waiting for approval.
        var hoje = DateOnly.Parse((await DashAsync(client, t.Dono)).Hoje, CultureInfo.InvariantCulture);
        var ontem = hoje.AddDays(-1);
        var mesPassado = new DateOnly(hoje.Year, hoje.Month, 1).AddDays(-1);
        await AsOwnerAsync(OrgA, UnitA, async tx =>
        {
            foreach (var (dia, valor) in new[] { (ontem, 1000L), (mesPassado, 2500L) })
            {
                await Exec(tx, "INSERT INTO relatorio_vendas_dia (organizacao_id, unidade_id, dia, operador_id, metodo, pagamentos, aplicado_centavos) VALUES (@o, @u, @d, @op, 'pix', 1, @v) ON CONFLICT (organizacao_id, unidade_id, dia, operador_id, metodo) DO UPDATE SET aplicado_centavos = relatorio_vendas_dia.aplicado_centavos + EXCLUDED.aplicado_centavos", ("o", OrgA), ("u", UnitA), ("d", dia), ("op", DonoA), ("v", valor));
            }

            await Exec(tx, "UPDATE relatorio_turnos_caixa SET aberto_em = now() - interval '13 hours' WHERE fechado_em IS NULL");
            await Exec(tx, "INSERT INTO relatorio_turnos_caixa (organizacao_id, turno_id, unidade_id, operador_id, dia, aberto_em, fechado_em, esperado_centavos, contado_centavos, diferenca_centavos, situacao) VALUES (@o, @t, @u, @op, @d, now() - interval '20 hours', now() - interval '15 hours', 5000, 4000, -1000, 'pendente')", ("o", OrgA), ("t", Guid.NewGuid()), ("u", UnitA), ("op", Estoquista), ("d", ontem));
            await Exec(tx, "INSERT INTO comissoes_lancamentos (id, organizacao_id, unidade_id, comanda_id, comanda_numero, garcom_id, tipo, total_centavos, base_centavos, percentual, inclui_taxa_servico, abate_descontos, valor_original_centavos, valor_centavos, situacao, evento_id, fechada_em, criado_em, atualizado_em) VALUES (@i, @o, @u, @c, 77, @g, 'venda', 15000, 15000, 10, false, true, 1500, 1500, 'aberta', @e, now(), now(), now())", ("i", Guid.NewGuid()), ("o", OrgA), ("u", UnitA), ("c", Guid.NewGuid()), ("g", DonoA), ("e", Guid.NewGuid()));
        });

        var dash = await DashAsync(client, t.Dono);

        // The scoreboard is the sales report of those days, summed.
        var p = dash.Placar!;
        var janelas = (MesDe: new DateOnly(hoje.Year, hoje.Month, 1), AnteriorDe: new DateOnly(hoje.Year, hoje.Month, 1).AddMonths(-1), AnteriorAte: mesPassado);
        Assert.Equal(await VendasLiquidasAsync(client, t.Dono, hoje, hoje), p.HojeCentavos);
        Assert.Equal(7150L, p.HojeCentavos);
        Assert.Equal(await VendasLiquidasAsync(client, t.Dono, ontem, ontem), p.OntemCentavos);
        Assert.Equal(1000L, p.OntemCentavos);
        Assert.Equal(await VendasLiquidasAsync(client, t.Dono, janelas.MesDe, hoje), p.MesCentavos);
        Assert.Equal(await VendasLiquidasAsync(client, t.Dono, janelas.AnteriorDe, janelas.AnteriorAte), p.MesAnteriorCentavos);
        Assert.Equal(ontem.Month == hoje.Month ? 8150L : 7150L, p.MesCentavos);

        // The health of the day: the cost is the one frozen at the sale, and incomplete (the water has no recipe) so no CMV and no profit.
        Assert.Equal((7150L, 1, (long?)7150L, (long?)1000L, (long?)null, (long?)null, (bool?)false), (dash.SaudeDoDia!.LiquidoCentavos, dash.SaudeDoDia.ComandasFechadas, dash.SaudeDoDia.TicketMedioCentavos, dash.SaudeDoDia.CustoCentavos, dash.SaudeDoDia.CmvPontosBase, dash.SaudeDoDia.LucroEstimadoCentavos, dash.SaudeDoDia.CustoCompleto));
        Assert.Equal((1, 1), (dash.Comandas!.Abertas, dash.Comandas.FechadasHoje));
        Assert.True(Assert.Single(dash.Comandas.MaisAntigas).MinutosAberta >= 0);
        var forma = Assert.Single(dash.FormasDePagamento!);
        Assert.Equal((7150L, 7150L), (forma.AplicadoCentavos, forma.LiquidoCentavos));
        var hora = Assert.Single(dash.PorHora!);
        var celula = Assert.Single(dash.MapaDeCalor!);
        Assert.Equal((1, 7150L, 1, 7150L), (hora.Comandas, hora.TotalCentavos, celula.Comandas, celula.TotalCentavos));
        Assert.Equal(hora.Hora, celula.Hora);
        var garcom = Assert.Single(dash.Garcons!.DoDia);
        Assert.Equal((DonoA, 1, 7150L), (garcom.GarcomId, garcom.Comandas, garcom.TotalCentavos));
        Assert.Equal(DonoA, Assert.Single(dash.Garcons.TopDoMes).GarcomId);
        var primeiro = dash.TopProdutos![0];
        Assert.Equal(("Pizza", 2L, 6000L, (long?)1667L), (primeiro.Nome, primeiro.Quantidade, primeiro.ReceitaCentavos, primeiro.CmvPontosBase));
        Assert.Null(dash.TopProdutos[1].CmvPontosBase);
        var cp = dash.CortesiasEPerdas!;
        Assert.Equal((1, 3000L, 1, (long?)1000L), (cp.Cortesias, cp.ValorDeTabelaDasCortesiasCentavos, cp.Perdas, cp.ValorDasPerdasCentavos));
        Assert.Equal((1, 1), (dash.EstoqueEmAtencao!.Total, dash.ComprasAgendadas!.Total));
        Assert.Equal((1500L, 1), (dash.Comissoes!.AbertaCentavos, dash.Comissoes.Garcons));
        var historico = dash.HistoricoDiario!;
        Assert.Equal((30, 7150L, 1000L), (historico.Count, historico[^1].LiquidoCentavos, historico[^2].LiquidoCentavos));
        Assert.Equal((12, 7150L + (ontem.Year == hoje.Year ? 1000L : 0) + (mesPassado.Year == hoje.Year ? 2500L : 0)), (dash.ResumoAnual!.Count, dash.ResumoAnual.Sum(m => m.LiquidoCentavos)));

        // The to-do list: each item with its screen. A shift still open (13 h) and one waiting for approval.
        var pendencias = dash.Pendencias.ToDictionary(x => x.Tipo);
        Assert.Equal(
            TodasAsPendencias,
            pendencias.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(("/gestao/estoque", "/gestao/financeiro", "/gestao/financeiro", "/salao/caixa", "/salao/caixa", "/gestao/compras", "/gestao/equipe"), (pendencias["estoque-baixo"].Rota, pendencias["contas-atrasadas"].Rota, pendencias["contas-vencendo"].Rota, pendencias["caixa-aberto-ha-muito-tempo"].Rota, pendencias["divergencias-a-aprovar"].Rota, pendencias["compras-a-receber"].Rota, pendencias["comissoes-a-pagar"].Rota));
        Assert.Equal((1, (long?)10_000L, (long?)5_000L, (long?)1_000L, (long?)1_500L), (pendencias["caixa-aberto-ha-muito-tempo"].Quantidade, pendencias["contas-atrasadas"].ValorCentavos, pendencias["contas-vencendo"].ValorCentavos, pendencias["divergencias-a-aprovar"].ValorCentavos, pendencias["comissoes-a-pagar"].ValorCentavos));
    }

    [Fact]
    public async Task Someone_without_the_permission_of_a_widget_or_of_a_to_do_item_never_gets_it_and_without_the_cost_permission_no_cost_leaves_the_server()
    {
        await using var api = new Api(_appConnection, "1");
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var (pizza, agua, _) = await CardapioAsync(client, t.Dono);
        var queijo = await InsumoComSaldoAsync(client, t.Dono, "Queijo", 1000m, 5000);
        await GravarFichaAsync(client, HttpMethod.Put, $"{Fichas}/produtos/{pizza}", t.Dono, new { rendimento = 1m, versao = 0, itens = new[] { new { insumoId = queijo, quantidade = 100m } } });
        await OkAsync(client, "/caixa/turnos", t.Dono, new { fundoCentavos = 0 });
        var (comanda, _, _) = await RcmComandaAsync(client, t.Dono, pizza, agua, "Mesa 1");
        await OkAsync(client, $"/comandas/{comanda}/pagamentos", t.Dono, new { pagamentoId = Guid.NewGuid().ToString("D"), recebidoCentavos = 10_450, versao = (await ContaAsync(client, t.Dono, comanda)).Versao });
        await OkAsync(client, $"/comandas/{comanda}/fechar", t.Dono, new { versao = await VersaoAsync(client, t.Dono, comanda) });
        _ = await UmaContaAsync(client, t.Dono, 10_000, DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-3), "Aluguel atrasado");
        _ = await BaixarAsync(client, t.Estoquista, Perdas, new { insumoId = queijo, quantidade = 200m, motivo = "Vencimento", chave = Guid.NewGuid() });
        await AguardarAsync(async () => (await DashAsync(client, t.Dono)) is { Placar.HojeCentavos: > 0, CortesiasEPerdas.Perdas: 1 });
        var (leitor, _) = await LeitorDoDashboardAsync(api, "dashboard:ver", "relatorio:ver-vendas");

        // Allowed: the sales widgets come, the ones of stock, purchases, losses and commissions do not, and the to-do list is empty (the reader can solve none of it).
        var corpo = await TextoAsync(client, leitor, Dash);
        var dash = await DashAsync(client, leitor);
        Assert.Equal(10_450L, dash.Placar!.HojeCentavos);
        Assert.Equal(WidgetsDeVendas, dash.Widgets);
        Assert.Null(dash.EstoqueEmAtencao);
        Assert.Null(dash.ComprasAgendadas);
        Assert.Null(dash.CortesiasEPerdas);
        Assert.Null(dash.Comissoes);
        Assert.Empty(dash.Pendencias);
        foreach (var palavra in ListaDeCamposDeSeguranca)
        {
            Assert.DoesNotContain(palavra, corpo, StringComparison.OrdinalIgnoreCase);
        }

        // The owner sees the costs.
        Assert.NotNull((await DashAsync(client, t.Dono)).SaudeDoDia!.CustoCentavos);

        // Denied: no permission (403 with no body), no session (401); and the configuration routes need their own permission.
        foreach (var (metodo, caminho) in new[] { (HttpMethod.Get, Dash), (HttpMethod.Get, DashWidgets), (HttpMethod.Put, $"{DashWidgets}/{Guid.NewGuid():D}"), (HttpMethod.Delete, $"{DashWidgets}/{Guid.NewGuid():D}") })
        {
            using var garcom = await SendAsync(client, metodo, caminho, t.Garcom, metodo == HttpMethod.Put ? new { widgets = Array.Empty<string>() } : null);
            using var anonimo = await SendAsync(client, metodo, caminho, null, metodo == HttpMethod.Put ? new { widgets = Array.Empty<string>() } : null);
            Assert.Equal((HttpStatusCode.Forbidden, HttpStatusCode.Unauthorized), (garcom.StatusCode, anonimo.StatusCode));
            Assert.Empty(await garcom.Content.ReadAsStringAsync());
        }

        foreach (var (metodo, caminho) in new[] { (HttpMethod.Get, DashWidgets), (HttpMethod.Put, $"{DashWidgets}/{Guid.NewGuid():D}") })
        {
            using var semConfigurar = await SendAsync(client, metodo, caminho, leitor, metodo == HttpMethod.Put ? new { widgets = Array.Empty<string>() } : null);
            Assert.Equal(HttpStatusCode.Forbidden, semConfigurar.StatusCode);
        }

        // Another organization's owner holds every permission and still sees none of ours.
        var outra = await DashAsync(client, t.DonoB);
        Assert.Equal((0L, 0L, 0L), (outra.Placar!.HojeCentavos, outra.Placar.MesCentavos, outra.SaudeDoDia!.LiquidoCentavos));
        Assert.Equal(0, outra.Comandas!.Abertas);
        Assert.Empty(outra.Pendencias);
        Assert.Equal(0, outra.CortesiasEPerdas!.Perdas);

        // A reader who may also see bills gets exactly that to-do item (and still no cost).
        var (contas, _) = await LeitorDoDashboardAsync(api, "dashboard:ver", "relatorio:ver-vendas", "conta-pagar:ver");
        Assert.Equal(ApenasContas, (await DashAsync(client, contas)).Pendencias.Select(x => x.Tipo));
    }

    [Fact]
    public async Task The_owner_chooses_the_widgets_of_each_profile_with_audit_and_the_choice_changes_what_that_profiles_people_get()
    {
        await using var api = new Api(_appConnection, "1");
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var (leitor, perfil) = await LeitorDoDashboardAsync(api, "dashboard:ver", "relatorio:ver-vendas");
        Assert.Equal(10, (await DashAsync(client, leitor)).Widgets.Count);

        using (var ok = await SendAsync(client, HttpMethod.Put, $"{DashWidgets}/{perfil:D}", t.Dono, new { widgets = Repetidos }))
        {
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        }

        // The person also holds the "Consulta" profile, which has no choice stored (the default: everything), so narrowing one profile narrows nothing.
        Assert.Equal(10, (await DashAsync(client, leitor)).Widgets.Count);
        var consulta = (await QueryAsync("SELECT id FROM perfis WHERE nome = 'Consulta'", r => r.GetGuid(0))).Single();
        using (var estreito = await SendAsync(client, HttpMethod.Put, $"{DashWidgets}/{consulta:D}", t.Dono, new { widgets = SoPlacar }))
        {
            Assert.Equal(HttpStatusCode.OK, estreito.StatusCode);
        }

        var escolhido = await DashAsync(client, leitor);
        Assert.Equal(["placar", "garcons"], escolhido.Widgets);
        Assert.NotNull(escolhido.Garcons);
        Assert.Null(escolhido.SaudeDoDia);
        Assert.DoesNotContain("saudeDoDia", await TextoAsync(client, leitor, Dash), StringComparison.Ordinal);
        var configuracao = await RcmAsync<DshConfiguracao>(client, t.Dono, DashWidgets);
        Assert.Equal(14, configuracao.Catalogo.Count);
        Assert.Equal(2, configuracao.PorPerfil.Count);
        Assert.Equal(["placar", "garcons"], configuracao.PorPerfil.Single(c => c.PerfilId == perfil).Widgets);

        // Nothing at all is a choice too; an unknown widget is refused; a profile of nobody is not found; another organization cannot touch ours.
        using (var nenhum = await SendAsync(client, HttpMethod.Put, $"{DashWidgets}/{perfil:D}", t.Dono, new { widgets = Array.Empty<string>() }))
        {
            Assert.Equal(HttpStatusCode.OK, nenhum.StatusCode);
        }

        Assert.Equal(SoPlacar, (await DashAsync(client, leitor)).Widgets);
        using (var invalido = await SendAsync(client, HttpMethod.Put, $"{DashWidgets}/{perfil:D}", t.Dono, new { widgets = ComInventado }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, invalido.StatusCode);
            Assert.Equal("invalido", (await invalido.Content.ReadFromJsonAsync<Erro>())!.Codigo);
        }

        using (var semPerfil = await SendAsync(client, HttpMethod.Put, $"{DashWidgets}/{Guid.NewGuid():D}", t.Dono, new { widgets = SoPlacar }))
        {
            Assert.Equal(HttpStatusCode.NotFound, semPerfil.StatusCode);
        }

        using (var deOutra = await SendAsync(client, HttpMethod.Put, $"{DashWidgets}/{perfil:D}", t.DonoB, new { widgets = SoPlacar }))
        {
            Assert.Equal(HttpStatusCode.NotFound, deOutra.StatusCode);
        }

        Assert.Empty((await RcmAsync<DshConfiguracao>(client, t.DonoB, DashWidgets)).PorPerfil);

        // Back to the default.
        using (var restaurar = await SendAsync(client, HttpMethod.Delete, $"{DashWidgets}/{perfil:D}", t.Dono))
        {
            Assert.Equal(HttpStatusCode.NoContent, restaurar.StatusCode);
        }

        using (var denovo = await SendAsync(client, HttpMethod.Delete, $"{DashWidgets}/{perfil:D}", t.Dono))
        {
            Assert.Equal(HttpStatusCode.NotFound, denovo.StatusCode);
        }

        Assert.Equal(10, (await DashAsync(client, leitor)).Widgets.Count);
        Assert.Contains("\"widgets\"", (await QueryAsync("SELECT antes::text FROM auditoria_registros WHERE acao = 'dashboard:widgets-restaurar'", r => r.GetString(0))).Single(), StringComparison.Ordinal);
        Assert.Equal(AuditoriaDoDashboard, await QueryAsync("SELECT acao FROM auditoria_registros WHERE acao LIKE 'dashboard:%' ORDER BY sequencia", r => r.GetString(0)));
    }
}
