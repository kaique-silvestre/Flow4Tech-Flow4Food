using System.Net;
using System.Net.Http.Json;
using Flow4Tech.Comandas.Application;
using Flow4Tech.Kernel;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0323: the read contract the kitchen builds its orders from (<see cref="ILeituraParaPreparo"/>), against rounds launched through the real routes (same fixture as the comandas: real PostgreSQL,
/// application credential with RLS). Covers what an item carries, that nothing in it is money, cancelled items, items that a transfer moved to a copy of their round, and another unit or organization.
/// </summary>
public sealed partial class ComandasEndpointsTests
{
    private static Task<ComandaParaPreparo?> PreparoDaRodadaAsync(Api api, Guid org, Guid unidade, Guid rodada) =>
        api.Services.GetRequiredService<IUnitOfWork>().ExecuteAsync(new OrganizationContext(org, unidade), ct => api.Services.GetRequiredService<ILeituraParaPreparo>().DaRodadaAsync(org, unidade, rodada, ct));

    private static Task<ComandaParaPreparo?> PreparoDaComandaAsync(Api api, Guid org, Guid unidade, Guid comanda) =>
        api.Services.GetRequiredService<IUnitOfWork>().ExecuteAsync(new OrganizationContext(org, unidade), ct => api.Services.GetRequiredService<ILeituraParaPreparo>().DaComandaAsync(org, unidade, comanda, ct));

    [Fact]
    public async Task The_kitchen_reads_the_items_of_a_round_with_table_waiter_options_note_and_seat_and_only_from_its_own_unit()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var burger = await CreateProductAsync(client, t.Dono, "BURGER", "Hamburguer", 3000);
        var chopp = await CreateProductAsync(client, t.Dono, "CHOPP", "Chopp", 1000);
        var grupo = await CreateGroupAsync(client, t.Dono, "Adicionais", 0, 2, ("Bacon", 500), ("Sem cebola", 0));
        await LinkGroupsAsync(client, t.Dono, burger.Id, grupo.Id);
        var mesa = await CreateTableAsync(client, t.Dono, "12");
        var comanda = await OpenAsync(client, t.Garcom, new { mesaId = mesa.Id });
        using var response = await SendAsync(client, HttpMethod.Post, $"/comandas/{comanda.Id:D}/rodadas", t.Garcom, new
        {
            rodadaId = NewRoundId(),
            versao = comanda.Versao,
            itens = new object[]
            {
                new { produtoId = burger.Id, quantidade = 2, observacao = "ao ponto", assento = 3, opcaoIds = grupo.Opcoes.Select(o => o.Id).ToArray() },
                new { produtoId = chopp.Id, quantidade = 1 },
            },
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var rodada = (await response.Content.ReadFromJsonAsync<RodadaBody>())!;
        await LaunchOkAsync(client, t.Garcom, comanda.Id, rodada.ComandaVersao, chopp.Id);

        var lida = (await PreparoDaRodadaAsync(api, OrgA, UnitA, rodada.Id))!;

        Assert.Equal((comanda.Id, comanda.Numero, "12", mesa.Id, "12", Garcom, "Garcom"), (lida.Id, lida.Numero, lida.Identificacao, lida.MesaId!.Value, lida.MesaIdentificacao, lida.GarcomId, lida.GarcomNome));
        Assert.Equal(
            [(burger.Id, "Hamburguer", 2, "ao ponto", 3, "normal", false), (chopp.Id, "Chopp", 1, null, null, "normal", false)],
            lida.Itens.Select(i => (i.ProdutoId, i.ProdutoNome, i.Quantidade, i.Observacao, i.Assento, i.Tipo, i.Cancelado)).ToArray());
        Assert.Equal(["Bacon", "Sem cebola"], lida.Itens[0].Opcoes);
        Assert.Equal(rodada.Itens.Select(i => i.Id), lida.Itens.Select(i => i.Id));
        Assert.All(lida.Itens, i => Assert.Equal((rodada.Id, rodada.EnviadaEm), (i.RodadaId, i.EnviadaEm)));
        Assert.Equal(3, (await PreparoDaComandaAsync(api, OrgA, UnitA, comanda.Id))!.Itens.Count);

        // Another organization, and another unit of the same one, find nothing.
        Assert.Null(await PreparoDaRodadaAsync(api, OrgB, UnitB, rodada.Id));
        Assert.Null(await PreparoDaComandaAsync(api, OrgB, UnitB, comanda.Id));
        Assert.Null(await PreparoDaRodadaAsync(api, OrgA, UnitA2, rodada.Id));
        Assert.Null(await PreparoDaComandaAsync(api, OrgA, UnitA2, comanda.Id));
    }

    [Fact]
    public async Task The_kitchen_still_finds_an_item_that_was_cancelled_or_moved_to_another_comanda_before_it_read_the_round()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var par = await PairAsync(client, t, "PREP");
        var (movido, cancelado) = (par.ItensDeX[0], par.ItensDeX[1]);
        var antes = (await PreparoDaRodadaAsync(api, OrgA, UnitA, movido.RodadaId))!.Itens.Single();
        await BodyAsync<MovimentoBody>(await TransferAsync(client, t.Dono, par.X, par.VersaoX, par.Y, par.VersaoY, movido.Id), HttpStatusCode.OK);
        using var cancelar = await CancelAsync(client, t.Garcom, par.X, cancelado.Id, par.VersaoX + 1, "cliente-desistiu");
        Assert.Equal(HttpStatusCode.OK, cancelar.StatusCode);

        // The old round is empty; the destination has the same item, sent at the same time.
        Assert.Empty((await PreparoDaRodadaAsync(api, OrgA, UnitA, movido.RodadaId))!.Itens);
        var noDestino = (await PreparoDaComandaAsync(api, OrgA, UnitA, par.Y))!.Itens.Single();
        Assert.Equal((movido.Id, antes.EnviadaEm, false), (noDestino.Id, noDestino.EnviadaEm, noDestino.Cancelado));
        var riscado = (await PreparoDaRodadaAsync(api, OrgA, UnitA, cancelado.RodadaId))!.Itens.Single();
        Assert.Equal((cancelado.Id, true), (riscado.Id, riscado.Cancelado));
    }

    [Fact]
    public void Nothing_the_kitchen_reads_from_a_comanda_is_money() =>
        Assert.DoesNotContain(
            typeof(ItemParaPreparo).GetProperties().Concat(typeof(ComandaParaPreparo).GetProperties()),
            p => p.PropertyType == typeof(long) || p.PropertyType == typeof(decimal) || p.PropertyType == typeof(Money) || p.Name.Contains("Centavos", StringComparison.Ordinal) || p.Name.Contains("Preco", StringComparison.Ordinal));
}
