using System.Net;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0334, exit criterion of phase 9 (R12): what only shows when the tickets of the kitchen run together. The load tool (<c>backend/tools/Carga</c>, command <c>cozinha</c>) measures the times of a whole
/// service; these tests hold what must be true of every order.
/// </summary>
public sealed partial class ComandasEndpointsTests
{
    [Fact]
    public async Task R12_Pedidos_Rounds_launched_at_the_same_time_reach_three_stations_once_each_even_when_every_event_is_delivered_again()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PrepararCozinhaAsync(api, client);
        var copa = await CriarPracaAsync(client, p.T.Dono, "Copa");
        await DestinoAsync(client, p.T.Dono, $"produtos/{p.Agua.Id:D}", new { modo = "praca", pracaId = copa.Id });

        var rodadas = (await Task.WhenAll(Enumerable.Range(0, 6).Select(async _ =>
        {
            var comanda = await OpenAsync(client, p.T.Garcom);
            var versao = comanda.Versao;
            var feitas = new List<RodadaBody>();
            for (var r = 0; r < 4; r++)
            {
                feitas.Add(await RodadaAsync(client, p.T.Garcom, comanda.Id, versao, p.Prato.Id, p.Chopp.Id, p.Agua.Id));
                versao = feitas[^1].ComandaVersao;
            }

            return feitas;
        }))).SelectMany(r => r).ToList();

        // At least once is what the outbox promises: every event comes again twice, the second time as if the kitchen had never taken it.
        await EntregarParaACozinhaAsync(api);
        await SqlAsync(OrgA, UnitA, "UPDATE outbox_eventos SET processado_em = NULL WHERE tipo LIKE 'comanda.%'");
        await EntregarParaACozinhaAsync(api);
        await RunAsync("DELETE FROM outbox_consumos WHERE consumidor LIKE 'cozinha.%'");
        await SqlAsync(OrgA, UnitA, "UPDATE outbox_eventos SET processado_em = NULL WHERE tipo LIKE 'comanda.%'");
        await EntregarParaACozinhaAsync(api);

        foreach (var (praca, posicao) in new[] { (p.Cozinha.Id, 0), (p.Bar.Id, 1), (copa.Id, 2) })
        {
            var pedidos = (await FilaAsync(client, p.T.Dono, praca)).Pedidos;
            Assert.Equal(24, pedidos.Count);
            Assert.Equal(rodadas.Select(r => r.Itens[posicao].Id).Order(), pedidos.SelectMany(x => x.Itens).Select(i => i.Id).Order());
        }

        Assert.Equal((72L, 72L), (await CountAsync("pedidos_de_preparo"), await CountAsync("itens_de_preparo")));
    }

    [Fact]
    public async Task R12_Impressao_Two_stations_of_a_printer_that_drop_and_come_back_print_every_order_once()
    {
        await using var api = StreamApi();
        using var client = api.CreateClient();
        ImpressoraBody impressora = null!;
        var (p, rodada, comanda) = await PedidoAutomaticoAsync(api, client, async x => impressora = await CriarImpressoraAsync(client, x.T.Dono, "Quente", x.Cozinha.Id));
        var versao = rodada.ComandaVersao;
        for (var i = 0; i < 7; i++)
        {
            versao = (await RodadaAsync(client, p.T.Garcom, comanda.Id, versao, p.Prato.Id)).ComandaVersao;
        }

        // The events come twice, the second time as if the kitchen had never taken them: still one paper per order.
        await EntregarParaACozinhaAsync(api);
        await RunAsync("DELETE FROM outbox_consumos WHERE consumidor LIKE 'cozinha.%'");
        await SqlAsync(OrgA, UnitA, "UPDATE outbox_eventos SET processado_em = NULL WHERE tipo LIKE 'comanda.%'");
        await EntregarParaACozinhaAsync(api);
        Assert.Equal(8, (await TrabalhosNoBancoAsync()).Count);

        // Each connection takes what it is offered, confirms half of it and falls; the station remembers what it already printed.
        var impressos = new System.Collections.Concurrent.ConcurrentBag<Guid>();
        async Task EstacaoQueCaiAsync()
        {
            var estacao = Guid.CreateVersion7();
            var jaSairam = new HashSet<Guid>();
            for (var conexao = 0; conexao < 6; conexao++)
            {
                using var aberta = await EstacaoAsync(client, p.T.Garcom, impressora.Id, estacao);
                foreach (var (trabalho, i) in Trabalhos(aberta.Resync.Json).Select((t, i) => (t.Id, i)))
                {
                    using var retirada = await RetirarAsync(client, p.T.Garcom, trabalho, estacao);
                    if (retirada.StatusCode != HttpStatusCode.OK)
                    {
                        Assert.Equal(HttpStatusCode.Conflict, retirada.StatusCode);
                        continue;
                    }

                    if (jaSairam.Add(trabalho))
                    {
                        impressos.Add(trabalho);
                    }

                    if (i % 2 == 0)
                    {
                        Assert.Equal(HttpStatusCode.NoContent, await ConfirmarAsync(client, p.T.Garcom, trabalho, estacao));
                    }
                }
            }
        }

        await Task.WhenAll(EstacaoQueCaiAsync(), EstacaoQueCaiAsync());
        var trabalhos = await TrabalhosNoBancoAsync();
        Assert.Equal(trabalhos.Select(t => t.Id).Order(), impressos.Order());
        Assert.All(trabalhos, t => Assert.Equal(("confirmado", 1), (t.Estado, t.Tentativa)));
    }
}
