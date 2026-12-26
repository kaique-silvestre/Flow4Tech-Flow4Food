using System.Net;
using Flow4Tech.Permissoes.Application;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0330: the kitchen seen from the floor, through the real routes and the real outbox (same fixture as the comandas: real PostgreSQL, application credential with RLS). Covers the badge as the items
/// advance, the counters, what leaves them, the unit without the queue, the permission and another organization.
/// </summary>
public sealed partial class ComandasEndpointsTests
{
    private sealed record EtapaNoResumoBody(Guid ItemId, string Etapa);

    private sealed record ComandaNoResumoBody(Guid ComandaId, string? Etapa, List<EtapaNoResumoBody> Itens);

    private sealed record ResumoDaCozinhaBody(bool UsaFila, long Versao, int TempoAlvoMinutos, DateTimeOffset Agora, List<DateTimeOffset> NaoProntos, int Prontos, List<ComandaNoResumoBody> Comandas);

    private static async Task<ResumoDaCozinhaBody> ResumoDaCozinhaAsync(HttpClient client, string token) =>
        await BodyAsync<ResumoDaCozinhaBody>(await SendAsync(client, HttpMethod.Get, "/cozinha/resumo", token), HttpStatusCode.OK);

    [Fact]
    public async Task The_badge_follows_the_item_furthest_behind_and_the_counters_follow_the_orders()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PrepararCozinhaAsync(api, client);
        var comanda = await OpenAsync(client, p.T.Garcom);
        var soAgua = await OpenAsync(client, p.T.Garcom);
        var rodada = await RodadaAsync(client, p.T.Garcom, comanda.Id, comanda.Versao, p.Prato.Id, p.Chopp.Id, p.Agua.Id);
        await RodadaAsync(client, p.T.Garcom, soAgua.Id, soAgua.Versao, p.Agua.Id);
        await EntregarParaACozinhaAsync(api);
        var (prato, chopp) = (rodada.Itens[0].Id, rodada.Itens[1].Id);

        async Task<ResumoDaCozinhaBody> EsperarAsync(string? selo, string? doPrato, string? doChopp, int naoProntos, int prontos)
        {
            var r = await ResumoDaCozinhaAsync(client, p.T.Dono);
            Assert.Equal((naoProntos, prontos), (r.NaoProntos.Count, r.Prontos));
            // The water passes by no station: it is in no badge, and a comanda with only water has none.
            var c = Assert.Single(r.Comandas);
            Assert.Equal((comanda.Id, selo), (c.ComandaId, c.Etapa));
            Assert.Equal(
                new[] { (prato, doPrato), (chopp, doChopp) }.Where(i => i.Item2 is not null).Order(),
                c.Itens.Select(i => (i.ItemId, (string?)i.Etapa)).Order());
            return r;
        }

        var novo = await EsperarAsync("novo", "novo", "novo", 2, 0);
        Assert.Equal((true, 15, (await FilaAsync(client, p.T.Dono)).Versao), (novo.UsaFila, novo.TempoAlvoMinutos, novo.Versao));
        Assert.All(novo.NaoProntos, em => Assert.Equal(rodada.EnviadaEm, em));

        await MudarAsync(client, p.T.Dono, $"itens/{chopp:D}", "comecar", "novo");
        await EsperarAsync("novo", "novo", "em-preparo", 2, 0);
        await MudarAsync(client, p.T.Dono, $"itens/{chopp:D}", "pronto", "em-preparo");
        await MudarAsync(client, p.T.Dono, $"itens/{prato:D}", "comecar", "novo");
        await EsperarAsync("em-preparo", "em-preparo", "pronto", 1, 1);
        await MudarAsync(client, p.T.Dono, $"itens/{chopp:D}", "entregue", "pronto");
        Assert.True((await EsperarAsync("em-preparo", "em-preparo", "entregue", 1, 0)).Versao > novo.Versao);

        // The dish is cancelled: it leaves the badge at once, though the station still has to see it.
        using var cancelar = await CancelAsync(client, p.T.Garcom, comanda.Id, prato, await VersionOfAsync(comanda.Id), "cliente-desistiu");
        Assert.Equal(HttpStatusCode.OK, cancelar.StatusCode);
        await EntregarParaACozinhaAsync(api);
        await EsperarAsync("entregue", null, "entregue", 0, 0);

        // A comanda that is not open has no badge, but what it still has to receive counts.
        await MudarAsync(client, p.T.Dono, $"itens/{chopp:D}", "voltar", "entregue");
        await SqlAsync(OrgA, UnitA, $"UPDATE comandas SET estado = 'fechada', fechada_em = now() WHERE id = '{comanda.Id:D}'");
        var fechada = await ResumoDaCozinhaAsync(client, p.T.Dono);
        Assert.Equal((0, 0, 1), (fechada.Comandas.Count, fechada.NaoProntos.Count, fechada.Prontos));
    }

    [Fact]
    public async Task The_summary_needs_the_queue_its_permission_and_the_organization()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var (p, pedido, _) = await PedidoDeDoisPratosAsync(api, client);
        var modelo = ModelosDePerfil.Todos.Single(m => m.Chave == "garcom");
        var garcom = await GivePermissionsAsync(api, Mudo, modelo.Nome, [.. ModelosDePerfil.Regras(modelo)]);

        Assert.Equal(pedido.ComandaId, Assert.Single((await ResumoDaCozinhaAsync(client, garcom)).Comandas).ComandaId);
        using var semPermissao = await SendAsync(client, HttpMethod.Get, "/cozinha/resumo", p.T.Supervisor);
        using var semSessao = await SendAsync(client, HttpMethod.Get, "/cozinha/resumo", null);
        Assert.Equal((HttpStatusCode.Forbidden, HttpStatusCode.Unauthorized), (semPermissao.StatusCode, semSessao.StatusCode));

        await SetOptionAsync(client, p.T.DonoB, "cozinha.fila-de-preparo", "true");
        var deB = await ResumoDaCozinhaAsync(client, p.T.DonoB);
        Assert.Equal((true, 0, 0, 0), (deB.UsaFila, deB.Comandas.Count, deB.NaoProntos.Count, deB.Prontos));

        await SetOptionAsync(client, p.T.Dono, "cozinha.fila-de-preparo", "false");
        var desligada = await ResumoDaCozinhaAsync(client, p.T.Dono);
        Assert.Equal((false, 0, 0, 0), (desligada.UsaFila, desligada.Comandas.Count, desligada.NaoProntos.Count, desligada.Prontos));
    }
}
