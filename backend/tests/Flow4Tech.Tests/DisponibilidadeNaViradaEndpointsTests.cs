using System.Net;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0256: what the stock rule of F4-0204 does right after a load, through the real routes. It documents the CURRENT behaviour (it does not change the rule): a supply loaded with exactly one portion sells once and
/// stops; a supply loaded without a balance (never moved) takes nothing off until its first movement; a count or turning the control off puts the product back.
/// </summary>
public sealed partial class InsumosEndpointsTests
{
    [Fact]
    public async Task After_a_load_a_supply_with_exactly_one_portion_sells_once_and_one_without_a_balance_is_never_blocked_until_it_moves_and_a_count_or_no_control_sells_again()
    {
        await using var api = new Api(_appConnection, intervalo: null);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var (pizza, agua, _) = await CardapioAsync(client, tokens.Dono);
        var manteiga = await InsumoComSaldoAsync(client, tokens.Dono, "Manteiga", 1m, 100);
        var farinha = await CreateAsync(client, tokens.Dono, Novo("Farinha"));
        await GravarFichaAsync(client, HttpMethod.Put, $"{Fichas}/produtos/{pizza}", tokens.Dono, new { rendimento = 1m, versao = 0, itens = new[] { new { insumoId = manteiga, quantidade = 1m } } });
        await GravarFichaAsync(client, HttpMethod.Put, $"{Fichas}/produtos/{agua}", tokens.Dono, new { rendimento = 1m, versao = 0, itens = new[] { new { insumoId = farinha.Id, quantidade = 1m } } });
        await OkAsync(client, "/caixa/turnos", tokens.Dono, new { fundoCentavos = 0 });

        // Right after the load nothing is marked: neither supply has moved in the unit.
        Assert.Equal((false, false), (await SemEstoqueAsync(client, tokens.Dono, pizza), await SemEstoqueAsync(client, tokens.Dono, agua)));

        // (a) exactly one portion: the first sale reserves it, the product is marked at once and the second sale is refused (409 produto-inativo).
        var comanda = await AbrirAsync(client, tokens.Dono, "Mesa 1");
        _ = await LancadaAsync(client, tokens.Dono, comanda, new { produtoId = pizza, quantidade = 1 });
        await EsperarAsync(() => SemEstoqueAsync(client, tokens.Dono, pizza));
        await AssertErrorAsync(client, HttpMethod.Post, $"/comandas/{comanda}/rodadas", tokens.Dono, new { rodadaId = Guid.CreateVersion7(), versao = await VersaoAsync(client, tokens.Dono, comanda), itens = new[] { new { produtoId = pizza, quantidade = 1 } } }, HttpStatusCode.Conflict, "produto-inativo");

        // (b) no balance: a reservation is not a movement, so any number of sales go through and the product is never marked while the comanda is open.
        _ = await LancadaAsync(client, tokens.Dono, comanda, new { produtoId = agua, quantidade = 1 });
        _ = await LancadaAsync(client, tokens.Dono, comanda, new { produtoId = agua, quantidade = 1 });
        await Task.Delay(2000);
        Assert.False(await SemEstoqueAsync(client, tokens.Dono, agua));
        Assert.Empty((await ExtratoAsync(client, tokens.Dono, farinha.Id)).Movimentos);

        // Closing the comanda is the first movement: the balance of the supply that had none goes BELOW zero and the product is marked from then on.
        var conta = await ContaAsync(client, tokens.Dono, comanda);
        await OkAsync(client, $"/comandas/{comanda}/pagamentos", tokens.Dono, new { pagamentoId = Guid.CreateVersion7(), recebidoCentavos = conta.SaldoCentavos, versao = conta.Versao });
        await OkAsync(client, $"/comandas/{comanda}/fechar", tokens.Dono, new { versao = await VersaoAsync(client, tokens.Dono, comanda) });
        Assert.Equal(-2m, (await ListAsync(client, tokens.Dono)).Single(i => i.Id == farinha.Id).Saldo!.Quantidade);
        await EsperarAsync(() => SemEstoqueAsync(client, tokens.Dono, agua));
        var outra = await AbrirAsync(client, tokens.Dono, "Mesa 2");
        await AssertErrorAsync(client, HttpMethod.Post, $"/comandas/{outra}/rodadas", tokens.Dono, new { rodadaId = Guid.CreateVersion7(), versao = await VersaoAsync(client, tokens.Dono, outra), itens = new[] { new { produtoId = agua, quantidade = 1 } } }, HttpStatusCode.Conflict, "produto-inativo");

        // Turning the stock control of the supply off sells again (and turning it on again blocks again while the balance is negative).
        var lida = (await ListAsync(client, tokens.Dono)).Single(i => i.Id == farinha.Id);
        await ControlarAsync(client, tokens.Dono, farinha.Id, false, lida.Versao);
        Assert.False(await SemEstoqueAsync(client, tokens.Dono, agua));
        await ControlarAsync(client, tokens.Dono, farinha.Id, true, lida.Versao + 1);
        Assert.True(await SemEstoqueAsync(client, tokens.Dono, agua));

        // An approved stock count of both supplies puts both products back.
        var contagem = await AbrirAsync(client, tokens.Estoquista);
        await ContarAsync(client, tokens.Estoquista, contagem, farinha.Id, 5m);
        await ContarAsync(client, tokens.Estoquista, contagem, manteiga, 5m);
        await FazerAsync(client, tokens.Estoquista, $"{Contagens}/{contagem}/enviar", new { });
        await FazerAsync(client, tokens.Dono, $"{Contagens}/{contagem}/aprovar", new { motivo = "Contagem da virada" });
        await EsperarAsync(async () => !await SemEstoqueAsync(client, tokens.Dono, agua) && !await SemEstoqueAsync(client, tokens.Dono, pizza));
        _ = await LancadaAsync(client, tokens.Dono, outra, new { produtoId = agua, quantidade = 1 }, new { produtoId = pizza, quantidade = 1 });
    }
}
