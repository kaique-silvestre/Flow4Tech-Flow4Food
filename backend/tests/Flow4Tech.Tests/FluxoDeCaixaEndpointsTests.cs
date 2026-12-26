using System.Net;
using System.Net.Http.Json;
using Flow4Tech.Financeiro.Domain;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0303: the cash flow through the real route over PostgreSQL. Realized by the ledger, projected by open bills and receivables (late ones count today), opening balance = balance of the accounts on the day,
/// <c>financeiro:ver</c> asked, one organization never sees another's. Dates are relative to today so the test never ages.
/// </summary>
public sealed partial class InsumosEndpointsTests
{
    private const string Fluxo = "/financeiro/fluxo-de-caixa";

    private sealed record FxPeriodo(DateOnly Inicio, DateOnly Fim, long SaldoInicialCentavos, long RealizadoEntradasCentavos, long RealizadoSaidasCentavos, long ProjetadoEntradasCentavos, long ProjetadoSaidasCentavos, long SaldoFinalCentavos, bool DiaNegativo);

    private sealed record FxDia(DateOnly Data, long SaldoCentavos);

    private sealed record FxItem(DateOnly Data, long ValorCentavos, string Origem, Guid? OrigemId, string Descricao, bool Projetado);

    private sealed record FxFluxo(DateOnly De, DateOnly Ate, string Agrupar, long SaldoInicialCentavos, long SaldoFinalCentavos, bool ComProjecao, List<FxPeriodo> Periodos, List<FxDia> DiasNegativos, List<FxItem> Itens, bool ItensCortados);

    private static async Task<FxFluxo> FluxoAsync(HttpClient client, string token, string query)
    {
        using var response = await SendAsync(client, HttpMethod.Get, $"{Fluxo}?{query}", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<FxFluxo>())!;
    }

    [Fact]
    public async Task The_flow_adds_realized_and_projected_in_cents_starts_from_the_account_balance_flags_negative_days_and_keeps_scope_and_permission()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PessoasFinanceirasAsync(api);
        var hoje = RegrasDeContaAPagar.Hoje(DateTimeOffset.UtcNow);
        var query = $"de={hoje.AddDays(-7):yyyy-MM-dd}&ate={hoje.AddDays(14):yyyy-MM-dd}&agrupar=semana";
        var banco = await NovaContaFinanceiraAsync(client, p.Gerente, "Banco do fluxo", 100_000);
        var receita = await CategoriaDaReceitaAsync(client, p.Dono);

        // Realized: +5.000 three days ago, -2.000 two days ago. Before the range nothing moved: the opening balance is the account's.
        using var e1 = await SendAsync(client, HttpMethod.Post, $"{Contas}/{banco.Id:D}/lancamentos", p.Dono, new { sentido = "entrada", valorCentavos = 5_000, categoriaId = receita, motivo = "Rendimento", caixaEm = hoje.AddDays(-3) });
        Assert.Equal(HttpStatusCode.Created, e1.StatusCode);
        using var s1 = await SendAsync(client, HttpMethod.Post, $"{Contas}/{banco.Id:D}/lancamentos", p.Dono, new { sentido = "saida", valorCentavos = 2_000, categoriaId = receita, motivo = "Tarifa", caixaEm = hoje.AddDays(-2) });
        Assert.Equal(HttpStatusCode.Created, s1.StatusCode);

        // Projected: a late bill (expected today), a bill in 5 days and a receivable in 3 days.
        var atrasada = await UmaContaAsync(client, p.Dono, 10_000, hoje.AddDays(-2), "Imposto atrasado");
        _ = await UmaContaAsync(client, p.Dono, 30_000, hoje.AddDays(5), "Fornecedor");
        using var avulsa = await SendAsync(client, HttpMethod.Post, "/financeiro/contas-a-receber/avulsas", p.Dono, new { valorCentavos = 4_000, venceEm = hoje.AddDays(3), descricao = "Evento da firma", categoriaDeReceitaId = receita });
        Assert.Equal(HttpStatusCode.Created, avulsa.StatusCode);

        var f = await FluxoAsync(client, p.Dono, query);
        Assert.Equal((100_000L, 67_000L, true), (f.SaldoInicialCentavos, f.SaldoFinalCentavos, f.ComProjecao));
        Assert.Equal((5_000L, 2_000L, 4_000L, 40_000L), (f.Periodos.Sum(x => x.RealizadoEntradasCentavos), f.Periodos.Sum(x => x.RealizadoSaidasCentavos), f.Periodos.Sum(x => x.ProjetadoEntradasCentavos), f.Periodos.Sum(x => x.ProjetadoSaidasCentavos)));
        Assert.Empty(f.DiasNegativos);
        Assert.Equal(hoje.AddDays(-7), f.Periodos[0].Inicio);
        Assert.Equal(hoje.AddDays(14), f.Periodos[^1].Fim);
        Assert.All(f.Periodos.Zip(f.Periodos.Skip(1)), par => Assert.Equal(par.First.SaldoFinalCentavos, par.Second.SaldoInicialCentavos));

        // Each line names its origin; the late bill sits on today.
        var imposto = f.Itens.Single(i => i.OrigemId == atrasada.Id);
        Assert.Equal(("conta-pagar", hoje, -10_000L, true), (imposto.Origem, imposto.Data, imposto.ValorCentavos, imposto.Projetado));
        Assert.Equal(("avulsa", 4_000L), (f.Itens.Single(i => i.Descricao == "Evento da firma").Origem, f.Itens.Single(i => i.Descricao == "Evento da firma").ValorCentavos));
        Assert.Equal(2, f.Itens.Count(i => !i.Projetado));

        // A big bill makes a day negative (67.000 - 90.000), with the word of the day and of its period.
        _ = await UmaContaAsync(client, p.Dono, 90_000, hoje.AddDays(6), "Reforma");
        var negativo = await FluxoAsync(client, p.Dono, query);
        Assert.Equal([new FxDia(hoje.AddDays(6), -23_000)], negativo.DiasNegativos.Take(1));
        Assert.Contains(negativo.Periodos, x => x.DiaNegativo && x.Inicio <= hoje.AddDays(6) && hoje.AddDays(6) <= x.Fim);

        // One account asked: realized only (bills have no account), month grouping works.
        var soConta = await FluxoAsync(client, p.Dono, $"{query}&contaFinanceiraId={banco.Id:D}");
        Assert.Equal((false, 103_000L, 100_000L), (soConta.ComProjecao, soConta.SaldoFinalCentavos, soConta.SaldoInicialCentavos));
        Assert.Empty(soConta.DiasNegativos);
        var mensal = await FluxoAsync(client, p.Dono, $"de={hoje.AddDays(-7):yyyy-MM-dd}&ate={hoje.AddDays(14):yyyy-MM-dd}&agrupar=mes");
        Assert.Equal(negativo.SaldoFinalCentavos, mensal.SaldoFinalCentavos);
        Assert.All(mensal.Periodos, x => Assert.True(x.Inicio.Day == 1 || x.Inicio == hoje.AddDays(-7)));

        // Permission, bad input and another organization.
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(client, HttpMethod.Get, $"{Fluxo}?{query}", p.Leitor)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(client, HttpMethod.Get, $"{Fluxo}?de={hoje:yyyy-MM-dd}&ate={hoje.AddDays(-1):yyyy-MM-dd}", p.Dono)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(client, HttpMethod.Get, $"{Fluxo}?{query}&agrupar=ano", p.Dono)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, HttpMethod.Get, $"{Fluxo}?{query}&contaFinanceiraId={banco.Id:D}", p.DonoB)).StatusCode);
        var deB = await FluxoAsync(client, p.DonoB, query);
        Assert.Equal((0L, 0L), (deB.SaldoInicialCentavos, deB.SaldoFinalCentavos));
        Assert.Empty(deB.Itens);
    }
}
