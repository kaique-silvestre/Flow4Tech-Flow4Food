using System.Net;
using Flow4Tech.Permissoes.Domain;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0333: the report of kitchen times through the real routes, over rounds that reached the kitchen by the real outbox (same fixture as the comandas: real PostgreSQL, application credential with RLS). The instants are then
/// moved in the database, so the times are exact.
/// </summary>
public sealed partial class ComandasEndpointsTests
{
    private const string Tempos = "/relatorios/tempos-da-cozinha";

    private sealed record EstatisticaBody(int Medidos, long MediaSegundos, long P90Segundos);

    private sealed record ResumoDeTemposBody(int Pedidos, int Itens, int SemPronto, EstatisticaBody? Espera, EstatisticaBody? Preparo, EstatisticaBody? Entrega, int Avaliados, int NoAlvo, long? NoAlvoPontosBase);

    private sealed record TemposDaPracaBody(Guid? PracaId, string? Nome, ResumoDeTemposBody Tempos);

    private sealed record TemposDoProdutoBody(Guid ProdutoId, string Nome, ResumoDeTemposBody Tempos);

    private sealed record TemposDaHoraBody(int Hora, ResumoDeTemposBody Tempos);

    private sealed record TemposBody(DateOnly De, DateOnly Ate, Guid UnidadeId, List<int> AlvosMinutos, ResumoDeTemposBody Total, List<TemposDaPracaBody> Pracas, List<TemposDoProdutoBody> Produtos, List<TemposDaHoraBody> Horas);

    private static async Task<TemposBody> TemposAsync(HttpClient client, string token, string periodo) =>
        await BodyAsync<TemposBody>(await SendAsync(client, HttpMethod.Get, Tempos + periodo, token), HttpStatusCode.OK);

    /// <summary>Puts one item (and its order) at exact instants, in minutes after it was sent.</summary>
    private Task MarcarTemposAsync(Guid itemId, string enviadoEm, double? comecou, double? pronto, double? entregue)
    {
        static string Em(string enviado, double? minutos) => minutos is { } m ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"timestamptz '{enviado}' + interval '{m} minutes'") : "NULL";
        return SqlAsync(
            OrgA,
            UnitA,
            $"""
            UPDATE pedidos_de_preparo SET enviado_em = '{enviadoEm}' WHERE id = (SELECT pedido_id FROM itens_de_preparo WHERE item_id = '{itemId:D}');
            UPDATE itens_de_preparo SET enviado_em = '{enviadoEm}', iniciado_em = {Em(enviadoEm, comecou)}, pronto_em = {Em(enviadoEm, pronto)}, entregue_em = {Em(enviadoEm, entregue)},
              etapa = '{(entregue is not null ? "entregue" : pronto is not null ? "pronto" : comecou is not null ? "em-preparo" : "novo")}' WHERE item_id = '{itemId:D}'
            """);
    }

    /// <summary>Two rounds of 2026-11-10: at 20:00 two dishes and a chopp, at 01:00 (still the same operating day) one dish; and a cancelled dish and a water that never count.</summary>
    private async Task<Preparo> ServicoDeUmDiaAsync(Api api, HttpClient client, string nomeDoPrato = "Prato")
    {
        var p = await PrepararCozinhaAsync(api, client);
        var prato = nomeDoPrato == "Prato" ? p.Prato : await CreateProductAsync(client, p.T.Dono, "PRATO2", nomeDoPrato, 3000);
        var comanda = await OpenAsync(client, p.T.Garcom);
        var cedo = await RodadaAsync(client, p.T.Garcom, comanda.Id, comanda.Versao, prato.Id, prato.Id, p.Chopp.Id, p.Agua.Id);
        var tarde = await RodadaAsync(client, p.T.Garcom, comanda.Id, cedo.ComandaVersao, prato.Id);
        var cancelada = await RodadaAsync(client, p.T.Garcom, comanda.Id, tarde.ComandaVersao, prato.Id);
        await EntregarParaACozinhaAsync(api);
        const string As20 = "2026-11-10T23:00:00Z";
        await MarcarTemposAsync(cedo.Itens[0].Id, As20, 2, 10, 13);
        await MarcarTemposAsync(cedo.Itens[1].Id, As20, 4, 20, 21);
        await MarcarTemposAsync(cedo.Itens[2].Id, As20, null, 3, 4);
        await SqlAsync(OrgA, UnitA, $"UPDATE itens_de_preparo SET enviado_em = '{As20}' WHERE item_id = '{cedo.Itens[3].Id:D}'");
        await MarcarTemposAsync(tarde.Itens[0].Id, "2026-11-11T04:00:00Z", 1, 6, null);
        await MarcarTemposAsync(cancelada.Itens[0].Id, As20, 1, 50, null);
        using var cancelar = await CancelAsync(client, p.T.Garcom, comanda.Id, cancelada.Itens[0].Id, await VersionOfAsync(comanda.Id), "cliente-desistiu");
        Assert.Equal(HttpStatusCode.OK, cancelar.StatusCode);
        await EntregarParaACozinhaAsync(api);
        return p;
    }

    [Fact]
    public async Task The_times_come_by_station_product_and_hour_of_the_operating_day()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await ServicoDeUmDiaAsync(api, client);

        var r = await TemposAsync(client, p.T.Dono, "?de=2026-11-10&ate=2026-11-10");

        Assert.Equal((new DateOnly(2026, 11, 10), new DateOnly(2026, 11, 10), UnitA), (r.De, r.Ate, r.UnidadeId));
        Assert.Equal([15], r.AlvosMinutos);
        // The order of 20:00 in the kitchen took 20 minutes (its last dish), past the 15 of the target; the chopp and the dish of 01:00 were in time.
        Assert.Equal(
            new ResumoDeTemposBody(3, 4, 0, new(3, 140, 240), new(4, 585, 1200), new(3, 100, 180), 3, 2, 6667),
            r.Total);
        Assert.Equal([(p.Cozinha.Id, "Cozinha", 2, 720L, 5000L), (p.Bar.Id, "Bar", 1, 180L, 10_000L)], r.Pracas.Select(x => (x.PracaId!.Value, x.Nome!, x.Tempos.Pedidos, x.Tempos.Preparo!.MediaSegundos, x.Tempos.NoAlvoPontosBase!.Value)).ToArray());
        Assert.Null(r.Pracas[1].Tempos.Espera);
        // By product the share counts the dishes: two of three in time.
        Assert.Equal([("Prato", 3, 6667L), ("Chopp", 1, 10_000L)], r.Produtos.Select(x => (x.Nome, x.Tempos.Avaliados, x.Tempos.NoAlvoPontosBase!.Value)).ToArray());
        Assert.Equal([(20, 2), (1, 1)], r.Horas.Select(h => (h.Hora, h.Tempos.Pedidos)).ToArray());

        var outroDia = await TemposAsync(client, p.T.Dono, "?de=2026-11-11&ate=2026-11-11");
        Assert.Equal((0, 0, null), (outroDia.Total.Itens, outroDia.Pracas.Count, outroDia.Total.NoAlvoPontosBase));
    }

    [Fact]
    public async Task Each_order_is_judged_by_the_target_in_force_when_it_was_sent()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await ServicoDeUmDiaAsync(api, client);

        // Raised now: what was late in November stays late, and the order sent from now on has the new target.
        await SetOptionAsync(client, p.T.Dono, "cozinha.tempo-alvo-minutos", "25");
        Assert.Equal((6667L, 15), ((await TemposAsync(client, p.T.Dono, "?de=2026-11-10&ate=2026-11-10")) is var antes ? (antes.Total.NoAlvoPontosBase!.Value, antes.AlvosMinutos.Single()) : default));

        var comanda = await OpenAsync(client, p.T.Garcom);
        await RodadaAsync(client, p.T.Garcom, comanda.Id, comanda.Versao, p.Prato.Id);
        await EntregarParaACozinhaAsync(api);
        await SqlAsync(OrgA, UnitA, "UPDATE itens_de_preparo SET pronto_em = enviado_em + interval '20 minutes', etapa = 'pronto' WHERE enviado_em > '2026-11-12'");
        var hoje = await TemposAsync(client, p.T.Dono, string.Empty);
        Assert.Equal((25, 10_000L), (hoje.AlvosMinutos.Single(), hoje.Total.NoAlvoPontosBase));
    }

    [Fact]
    public async Task The_period_is_limited_and_only_who_may_see_the_kitchen_report_sees_it()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await ServicoDeUmDiaAsync(api, client);
        const string Periodo = "?de=2026-11-10&ate=2026-11-10";

        foreach (var invalido in new[] { "?de=2026-08-01&ate=2026-11-01", "?de=2026-11-10&ate=2026-11-09" })
        {
            using var r = await SendAsync(client, HttpMethod.Get, Tempos + invalido, p.T.Dono);
            Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
            using var csv = await SendAsync(client, HttpMethod.Get, "/relatorios/exportar" + invalido + "&relatorio=tempos-da-cozinha", p.T.Dono);
            Assert.Equal(HttpStatusCode.BadRequest, csv.StatusCode);
        }

        Assert.Equal(4, (await TemposAsync(client, p.T.Dono, "?de=2026-08-11&ate=2026-11-10")).Total.Itens);

        using var semSessao = await SendAsync(client, HttpMethod.Get, Tempos + Periodo, null);
        Assert.Equal(HttpStatusCode.Unauthorized, semSessao.StatusCode);
        // Seeing the queue, exporting and seeing the sales do not open it.
        var outros = await GivePermissionsAsync(api, Mudo, "Sem cozinha", new RegraDeAcesso(RuleEffect.Allow, "cozinha:ver-fila"), new RegraDeAcesso(RuleEffect.Allow, "relatorio:exportar"), new RegraDeAcesso(RuleEffect.Allow, "relatorio:ver-vendas"));
        foreach (var rota in new[] { Tempos + Periodo, "/relatorios/exportar" + Periodo + "&relatorio=tempos-da-cozinha" })
        {
            using var negado = await SendAsync(client, HttpMethod.Get, rota, outros);
            Assert.Equal(HttpStatusCode.Forbidden, negado.StatusCode);
        }

        // Another organization asks for the same period and has nothing in it.
        var deB = await TemposAsync(client, p.T.DonoB, Periodo);
        Assert.Equal((UnitB, 0, 0, 0), (deB.UnidadeId, deB.Total.Itens, deB.Pracas.Count, deB.Produtos.Count));
    }

    [Fact]
    public async Task The_csv_carries_the_three_views_defuses_formulas_and_is_audited()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await ServicoDeUmDiaAsync(api, client, "=HYPERLINK(1)");

        using var r = await SendAsync(client, HttpMethod.Get, "/relatorios/exportar?relatorio=tempos-da-cozinha&de=2026-11-10&ate=2026-11-10", p.T.Dono);

        Assert.Equal((HttpStatusCode.OK, "tempos-da-cozinha_2026-11-10_2026-11-10.csv"), (r.StatusCode, r.Content.Headers.ContentDisposition?.FileName));
        var linhas = (await r.Content.ReadAsStringAsync()).TrimStart('\uFEFF').Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(
            [
                "Total;;3;4;2,33;4,00;9,75;20,00;1,67;3,00;66,67;0",
                "Praca;Cozinha;2;3;2,33;4,00;12,00;20,00;2,00;3,00;50,00;0",
                "Praca;Bar;1;1;;;3,00;3,00;1,00;1,00;100,00;0",
                "Horario;20h;2;3;3,00;4,00;11,00;20,00;1,67;3,00;50,00;0",
                "Horario;01h;1;1;1,00;1,00;6,00;6,00;;;100,00;0",
                "Produto;'=HYPERLINK(1);2;3;2,33;4,00;12,00;20,00;2,00;3,00;66,67;0",
                "Produto;Chopp;1;1;;;3,00;3,00;1,00;1,00;100,00;0",
            ],
            linhas.Skip(1));
        Assert.Equal(["tempos-da-cozinha"], await QueryAsync(OrgA, UnitA, "SELECT depois->>'relatorio' FROM auditoria_registros WHERE acao = 'relatorio:exportar'", x => x.GetString(0)));
    }
}
