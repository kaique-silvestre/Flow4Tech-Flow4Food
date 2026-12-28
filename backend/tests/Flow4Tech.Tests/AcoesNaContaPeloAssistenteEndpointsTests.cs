using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Flow4Tech.Permissoes.Application;
using Flow4Tech.Permissoes.Domain;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Tests;

/// <summary>F4-0377: a discount and the cancellation of an item by the assistant, with the limit of who asks and the warning about the kitchen, on the same host and database as the other actions.</summary>
public sealed partial class AssistenteEndpointsTests
{
    private const string Negacoes = "SELECT usuario_id || ' ' || objeto_id || ' ' || (depois->>'permissao') FROM auditoria_registros WHERE acao = 'acesso:negar' AND resultado = 'negado' AND objeto_tipo = 'comanda'";

    private static readonly string[] VeASala = ["ia:usar", "comanda:ver", "comanda:ver-comandas-de-outros", "mesa:ver"];

    // ---- discount ----

    [Fact]
    public async Task A_discount_shows_the_bill_before_and_after_and_does_the_same_as_the_screen_once()
    {
        await using var api = Host();
        using var dono = await ClienteAsync(api, DonoA, OrgA, UnitA);
        var casa = await CasaAsync(dono);
        var daTela = await ComandaAsync(dono, casa.Mesa8, (casa.Chopp, 10));
        await EnviarAsync(dono, HttpMethod.Post, $"/comandas/{daTela:D}/descontos", new { versao = 2, percentual = 10, motivo = "Aniversário" });
        var comanda = await ComandaAsync(dono, casa.Mesa12, (casa.Chopp, 10));
        var antes = await FotoAsync();

        var cartao = await DescontarAsync(dono, new { mesa = "12", percentual = 10, motivo = "Aniversário" });
        Assert.Equal(("dar_desconto", "Dar desconto", comanda, "Aniversário"), (cartao.Acao, cartao.Titulo, cartao.ComandaId, cartao.Motivo));
        Assert.StartsWith("Mesa 12", cartao.Comanda, StringComparison.Ordinal);
        Assert.Equal([new LinhaBody(0, "Desconto de 10%", null, -1_000)], cartao.Itens);
        Assert.Equal((11_000, 9_900), (cartao.AntesCentavos, cartao.DepoisCentavos)); // with the 10% of service
        Assert.Equal(antes, await FotoAsync());

        Assert.All(await Task.WhenAll(TocarAsync(), TocarAsync(), TocarAsync()), s => Assert.Equal(HttpStatusCode.OK, s));
        Assert.Equal(9_900, await TotalAsync(dono, comanda));
        await EsperarFilaAsync();
        foreach (var igual in new[]
        {
            "SELECT forma || ' ' || percentual || ' ' || aplicado_centavos || ' ' || motivo || ' ' || criado_por FROM descontos_comanda WHERE comanda_id = '{0}'",
            "SELECT versao || ' ' || estado FROM comandas WHERE id = '{0}'",
            "SELECT tipo FROM outbox_eventos WHERE payload::text LIKE '%{0}%' ORDER BY tipo",
        })
        {
            var (tela, assistente) = (await ColunaAsync(string.Format(null, igual, daTela)), await ColunaAsync(string.Format(null, igual, comanda)));
            Assert.NotEmpty(tela);
            Assert.Equal(tela, assistente);
        }

        // Who and by which way, on the record the screen also writes.
        Assert.Equal([cartao.Id.ToString("D")], await ColunaAsync($"SELECT depois->'assistente'->>'proposta' FROM auditoria_registros WHERE acao = 'comanda:desconto' AND objeto_id = '{comanda:D}'"));

        async Task<HttpStatusCode> TocarAsync()
        {
            using var resposta = await dono.PostAsync(Rota(cartao, "confirmar"), null);
            return resposta.StatusCode;
        }
    }

    [Fact]
    public async Task A_discount_in_money_on_one_item_takes_from_that_line_alone()
    {
        await using var api = Host();
        using var dono = await ClienteAsync(api, DonoA, OrgA, UnitA);
        var casa = await CasaAsync(dono);
        var comanda = await ComandaAsync(dono, casa.Mesa7, (casa.Chopp, 2), (casa.Caipirinha, 1));

        var cartao = await DescontarAsync(dono, new { mesa = "7", valor = 5.5, item = "caipirinha", motivo = "Erro de atendimento" });
        Assert.Equal([new LinhaBody(0, "Desconto em 1x Caipirinha", null, -550)], cartao.Itens);
        await ConfirmarAsync(dono, cartao);
        Assert.Equal(["Caipirinha 550"], await ColunaAsync($"SELECT i.produto_nome || ' ' || d.aplicado_centavos FROM descontos_comanda d JOIN itens_comanda i ON i.id = d.item_id WHERE d.comanda_id = '{comanda:D}'"));
        Assert.Equal(cartao.DepoisCentavos, await TotalAsync(dono, comanda));
    }

    [Fact]
    public async Task Beyond_the_limit_there_is_no_card_and_the_person_hears_what_theirs_is()
    {
        await using var api = Host();
        using var dono = await ClienteAsync(api, DonoA, OrgA, UnitA);
        var casa = await CasaAsync(dono);
        var comanda = await ComandaAsync(dono, casa.Mesa7, (casa.Chopp, 10));
        await GerenteAsync(api, 20m, 1_500);
        using var gerente = await ClienteAsync(api, Garcom, OrgA, UnitA);
        var antes = await FotoAsync();

        foreach (var (pedido, vezes) in new (object, int)[]
        {
            (new { mesa = "7", percentual = 21, motivo = "Aniversário" }, 1), // beyond the percent
            (new { mesa = "7", percentual = 18 }, 2), // beyond the value, told before asking for the reason
        })
        {
            var ouviu = await SemCartaoAsync(gerente, "dar_desconto", pedido);
            Assert.Contains("passa do limite desta pessoa", ouviu, StringComparison.Ordinal);
            Assert.Contains("até 20% de desconto na comanda, somando os que ela já tem, até R$ 15,00 de desconto na comanda, somando os que ela já tem", ouviu, StringComparison.Ordinal);

            // As on the screen, a refused discount leaves a record.
            Assert.Equal(Enumerable.Repeat($"{Garcom:D} {comanda:D} comanda:desconto", vezes), await ColunaAsync(Negacoes));
        }

        Assert.Equal(antes, await FotoAsync());
        await ConfirmarAsync(gerente, await DescontarAsync(gerente, new { mesa = "7", percentual = 15, motivo = "Aniversário" }));
    }

    [Fact]
    public async Task The_daily_limit_is_checked_again_on_confirming_with_what_was_given_meanwhile()
    {
        await using var api = Host();
        using var dono = await ClienteAsync(api, DonoA, OrgA, UnitA);
        var casa = await CasaAsync(dono);
        var (sete, oito) = (await ComandaAsync(dono, casa.Mesa7, (casa.Chopp, 10)), await ComandaAsync(dono, casa.Mesa8, (casa.Chopp, 10)));
        await GerenteAsync(api, null, null, 1_500);
        using var gerente = await ClienteAsync(api, Garcom, OrgA, UnitA);

        // Each fits alone. A card reserves nothing.
        var primeiro = await DescontarAsync(gerente, new { mesa = "7", valor = 10, motivo = "Aniversário" });
        var segundo = await DescontarAsync(gerente, new { mesa = "8", valor = 10, motivo = "Aniversário" });
        Assert.Empty(await ColunaAsync("SELECT consumido_centavos::text FROM limites_consumo"));

        await ConfirmarAsync(gerente, primeiro);
        var antes = await FotoAsync();
        await NegadaAsync(gerente, segundo, HttpStatusCode.Conflict, "acima-do-limite");
        Assert.Equal(antes, await FotoAsync());
        Assert.Equal((9_900, 11_000), (await TotalAsync(gerente, sete), await TotalAsync(gerente, oito)));
        Assert.Equal([$"{Garcom:D} {oito:D} comanda:desconto"], await ColunaAsync(Negacoes));
        Assert.Equal(["1000"], await ColunaAsync("SELECT consumido_centavos::text FROM limites_consumo"));

        Assert.Contains("até R$ 15,00 no dia, somando o que já deu hoje", await SemCartaoAsync(gerente, "dar_desconto", new { mesa = "8", valor = 10, motivo = "Aniversário" }), StringComparison.Ordinal);
        Assert.Equal(-500, (await DescontarAsync(gerente, new { mesa = "8", valor = 5, motivo = "Aniversário" })).TotalCentavos);
    }

    [Fact]
    public async Task Who_may_not_give_a_discount_or_cancel_is_not_offered_it_and_a_model_that_insists_gets_no_card()
    {
        await using var api = Host();
        using var dono = await ClienteAsync(api, DonoA, OrgA, UnitA);
        var casa = await CasaAsync(dono);
        await DarAsync(api, Garcom, "Garcom com assistente", "ia:usar", "comanda:ver", "comanda:ver-comandas-de-outros", "mesa:ver");
        await ComandaAsync(dono, casa.Mesa7, (casa.Chopp, 1));
        using var garcom = await ClienteAsync(api, Garcom, OrgA, UnitA);
        var antes = await FotoAsync();

        Assert.Contains("não pode dar desconto", await SemCartaoAsync(garcom, "dar_desconto", new { mesa = "7", percentual = 5, motivo = "Aniversário" }), StringComparison.Ordinal);
        await SemCartaoAsync(garcom, "cancelar_item", new { mesa = "7", item = "chopp", motivo = "cliente-desistiu" });
        Assert.True(Recebidos(Conversas()[^1]).Single().Erro);
        Assert.DoesNotContain(Oferecidas(Conversas()[^1]), n => n is "dar_desconto" or "cancelar_item");
        Assert.Equal(antes, await FotoAsync());
    }

    // ---- cancelling ----

    [Fact]
    public async Task The_last_drink_is_cancelled_with_a_reason_and_stays_crossed_out_in_the_kitchen_until_acknowledged()
    {
        await using var api = Host();
        using var dono = await ClienteAsync(api, DonoA, OrgA, UnitA);
        var casa = await CasaAsync(dono);
        var comanda = await ComandaAsync(dono, casa.Mesa7, (casa.Caipirinha, 1));
        await RodadaAsync(dono, comanda, 2, (casa.Chopp, 1), (casa.Caipirinha, 1));
        await EsperarFilaAsync();
        var ultima = (await ColunaAsync($"SELECT i.id::text FROM itens_comanda i JOIN rodadas r ON r.id = i.rodada_id WHERE i.comanda_id = '{comanda:D}' AND produto_nome = 'Caipirinha' ORDER BY r.enviada_em DESC LIMIT 1")).Single();
        var antes = await FotoAsync();

        var cartao = await CancelarAsync(dono, new { mesa = "7", item = "caipirinha", ultimo = true, quantidade = 1, motivo = "cliente-desistiu" });
        Assert.Equal(("cancelar_item", "Cancelar item", "cliente desistiu"), (cartao.Acao, cartao.Titulo, cartao.Motivo));
        Assert.Equal([new LinhaBody(1, "Caipirinha", "Limão", -2_000)], cartao.Itens);
        Assert.Equal((5_500, 3_300), (cartao.AntesCentavos, cartao.DepoisCentavos));
        Assert.Equal(["Este item já foi enviado para a cozinha ou o bar."], cartao.Avisos);
        Assert.Equal(antes, await FotoAsync());

        await ConfirmarAsync(dono, cartao);
        await EsperarFilaAsync();
        Assert.Equal([$"{ultima} cliente desistiu"], await ColunaAsync("SELECT id || ' ' || motivo_cancelamento FROM itens_comanda WHERE estado = 'cancelado'"));
        Assert.Equal(3_300, await TotalAsync(dono, comanda));
        Assert.Equal([cartao.Id.ToString("D")], await ColunaAsync($"SELECT depois->'assistente'->>'proposta' FROM auditoria_registros WHERE acao = 'comanda:cancelar-item' AND objeto_id = '{ultima}'"));

        // Crossed out on the board until somebody there says they saw it.
        var riscado = Assert.Single(await NaCozinhaAsync(dono), i => i.Etapa == "cancelado");
        await EnviarAsync(dono, HttpMethod.Post, $"/cozinha/itens/{riscado.Id:D}/ciente", new { });
        Assert.DoesNotContain(await NaCozinhaAsync(dono), i => i is { Etapa: "cancelado", Ciente: not true });
    }

    [Fact]
    public async Task Preparation_that_began_is_told_and_one_that_begins_after_the_card_ends_it()
    {
        await using var api = Host();
        using var dono = await ClienteAsync(api, DonoA, OrgA, UnitA);
        var casa = await CasaAsync(dono);
        await ComandaAsync(dono, casa.Mesa7, (casa.Caipirinha, 2));
        await EsperarFilaAsync();
        var pedido = new { mesa = "7", item = "caipirinha", motivo = "outro", motivo_texto = "caiu no chão" };
        var cedo = await CancelarAsync(dono, pedido);
        Assert.Contains("As 2 unidades desta linha são canceladas.", cedo.Avisos);

        var naFila = Assert.Single(await NaCozinhaAsync(dono));
        await EnviarAsync(dono, HttpMethod.Post, $"/cozinha/itens/{naFila.Id:D}/comecar", new { acaoId = Guid.CreateVersion7(), de = "novo" });
        await NegadaAsync(dono, cedo, HttpStatusCode.Conflict, "mudou");

        var agora = await CancelarAsync(dono, pedido);
        Assert.Contains("Este item já está em preparo na cozinha ou no bar.", agora.Avisos);
        Assert.Equal("caiu no chão", agora.Motivo);
        await ConfirmarAsync(dono, agora);
        Assert.Equal(["caiu no chão"], await ColunaAsync("SELECT motivo_cancelamento FROM itens_comanda WHERE estado = 'cancelado'"));
    }

    // ---- in doubt, too late ----

    [Fact]
    public async Task Paid_cancelled_and_ambiguous_are_explained_and_a_missing_reason_is_asked_for()
    {
        await using var api = Host();
        using var dono = await ClienteAsync(api, DonoA, OrgA, UnitA);
        var casa = await CasaAsync(dono);
        await EnviarAsync(dono, HttpMethod.Post, "/caixa/turnos", new { fundoCentavos = 0 });

        // Table 7: two rounds, a cancelled line and two lines alike. Table 8: partly paid. Table 12: paid and closed.
        var sete = await ComandaAsync(dono, casa.Mesa7, (casa.Chopp, 1), (casa.Caipirinha, 1));
        await RodadaAsync(dono, sete, 2, (casa.Chopp, 3));
        var caipirinha = (await ColunaAsync("SELECT id::text FROM itens_comanda WHERE produto_nome = 'Caipirinha'")).Single();
        await EnviarAsync(dono, HttpMethod.Post, $"/comandas/{sete:D}/itens/{caipirinha}/cancelar", new { versao = 3, motivo = "cliente-desistiu" });
        var oito = await ComandaAsync(dono, casa.Mesa8, (casa.Chopp, 1));
        await EnviarAsync(dono, HttpMethod.Post, $"/comandas/{oito:D}/pagamentos", new { pagamentoId = Guid.CreateVersion7(), recebidoCentavos = 1_050, versao = 2 });
        var doze = await ComandaAsync(dono, casa.Mesa12, (casa.Chopp, 1));
        await EnviarAsync(dono, HttpMethod.Post, $"/comandas/{doze:D}/pagamentos", new { pagamentoId = Guid.CreateVersion7(), recebidoCentavos = 1_100, versao = 2 });
        if ((await ColunaAsync($"SELECT estado || ' ' || versao FROM comandas WHERE id = '{doze:D}'")).Single().Split(' ') is ["aberta", var versao])
        {
            await EnviarAsync(dono, HttpMethod.Post, $"/comandas/{doze:D}/fechar", new { versao = int.Parse(versao, null) });
        }

        var antes = await FotoAsync();
        const string Desistiu = "cliente-desistiu";
        foreach (var (ferramenta, entrada, espera) in new (string, object, string[])[]
        {
            ("cancelar_item", new { mesa = "12", item = "chopp", motivo = Desistiu }, ["não tem comanda aberta", "já foi paga e fechada"]),
            ("dar_desconto", new { comanda = 3, percentual = 10, motivo = "Aniversário" }, ["Não há comanda aberta assim", "já foi paga e fechada"]),
            ("cancelar_item", new { mesa = "8", item = "chopp", motivo = Desistiu }, ["já foi paga", "estornar"]),
            ("dar_desconto", new { mesa = "8", percentual = 10, motivo = "Aniversário" }, ["já foi paga", "estornar"]),
            ("cancelar_item", new { mesa = "7", item = "caipirinha", motivo = Desistiu }, ["já foi cancelado"]),
            ("cancelar_item", new { mesa = "7", item = "chopp", motivo = Desistiu }, ["mais de uma linha", "\"linha\":1", "1x Chopp 300ml", "\"linha\":3", "3x Chopp 300ml"]),
            ("cancelar_item", new { mesa = "7", item = "lasanha", motivo = Desistiu }, ["Não há esse item", "\"linha\":3"]),
            ("cancelar_item", new { mesa = "7", linha = 3, quantidade = 1, motivo = Desistiu }, ["só é cancelada inteira"]),
            ("cancelar_item", new { mesa = "7", motivo = Desistiu }, ["Falta o item"]),
            ("cancelar_item", new { mesa = "7", linha = 3 }, ["Falta o motivo"]),
            ("cancelar_item", new { mesa = "7", linha = 3, motivo = "outro" }, ["Falta o motivo"]),
            ("cancelar_item", new { item = "chopp", motivo = Desistiu }, ["de um jeito só"]),
            ("dar_desconto", new { mesa = "7", percentual = 10 }, ["Falta o motivo"]),
            ("dar_desconto", new { mesa = "7", percentual = 101, motivo = "x" }, ["até 100"]),
            ("dar_desconto", new { mesa = "7", valor = 0, motivo = "x" }, ["maior que zero"]),
            ("dar_desconto", new { mesa = "7", valor = 500, motivo = "x" }, ["maior do que o que há para cobrar"]),
            ("dar_desconto", new { mesa = "7", percentual = 10, item = "caipirinha", motivo = "x" }, ["já foi cancelado"]),
        })
        {
            var ouviu = await SemCartaoAsync(dono, ferramenta, entrada);
            Assert.All(espera, e => Assert.Contains(e, ouviu, StringComparison.Ordinal));
        }

        foreach (var entrada in new object[] { new { mesa = "7", motivo = "x" }, new { mesa = "7", percentual = 1, valor = 1, motivo = "x" }, new { mesa = "7", percentual = 1, motivo = "x", limite = 100 } })
        {
            await SemCartaoAsync(dono, "dar_desconto", entrada);
            Assert.True(Recebidos(Conversas()[^1]).Single().Erro);
        }

        Assert.Equal(antes, await FotoAsync());
        Assert.Equal(3, Assert.Single((await CancelarAsync(dono, new { mesa = "7", linha = 3, quantidade = 3, motivo = Desistiu })).Itens).Quantidade);
    }

    [Theory]
    [InlineData("dar_desconto")]
    [InlineData("cancelar_item")]
    public async Task What_changed_on_the_bill_since_ends_the_card(string ferramenta)
    {
        await using var api = Host();
        using var dono = await ClienteAsync(api, DonoA, OrgA, UnitA);
        var casa = await CasaAsync(dono);
        var comanda = await ComandaAsync(dono, casa.Mesa7, (casa.Chopp, 1));
        var cartao = ferramenta == "dar_desconto"
            ? await DescontarAsync(dono, new { mesa = "7", percentual = 10, motivo = "Aniversário" })
            : await CancelarAsync(dono, new { mesa = "7", item = "chopp", motivo = "erro-de-lancamento" });
        await RodadaAsync(dono, comanda, 2, (casa.Chopp, 1));
        var antes = await FotoAsync();

        await NegadaAsync(dono, cartao, HttpStatusCode.Conflict, "mudou");
        await NegadaAsync(dono, cartao, HttpStatusCode.Conflict, "vencida");
        Assert.Equal(antes, await FotoAsync());
    }

    // ---- support ----

    private sealed record ItemNaCozinhaBody(Guid Id, string Etapa, bool? Ciente);

    private async Task<CartaoBody> DescontarAsync(HttpClient cliente, object entrada) => await UmCartaoAsync(cliente, "dar_desconto", entrada);

    private async Task<CartaoBody> CancelarAsync(HttpClient cliente, object entrada) => await UmCartaoAsync(cliente, "cancelar_item", entrada);

    /// <summary>What the model heard, when there must be no card.</summary>
    private async Task<string> SemCartaoAsync(HttpClient cliente, string ferramenta, object entrada)
    {
        Responder(Pede(ferramenta, entrada), Fala("Não deu."));
        Assert.Empty(Cartoes(await PerguntarAsync(cliente, null, "faça")));
        return JsonSerializer.Serialize(Recebidos(Conversas()[^1]).Single().Dados, Claro);
    }

    private static async Task<Guid> ComandaAsync(HttpClient cliente, Guid mesa, params (Guid Produto, int Quantidade)[] itens)
    {
        var comanda = await CriarAsync(cliente, "/comandas", new { mesaId = mesa });
        await RodadaAsync(cliente, comanda, 1, itens);
        return comanda;
    }

    /// <summary>A drink that asks for a fruit goes with lime.</summary>
    private static async Task RodadaAsync(HttpClient cliente, Guid comanda, int versao, params (Guid Produto, int Quantidade)[] itens)
    {
        var grupos = await cliente.GetFromJsonAsync<JsonElement>("/cardapio/grupos-opcao");
        var lista = grupos.ValueKind == JsonValueKind.Array ? grupos : grupos.EnumerateObject().First(p => p.Value.ValueKind == JsonValueKind.Array).Value;
        var limao = lista[0].GetProperty("opcoes")[0].GetProperty("id").GetGuid();
        var corpo = new List<object>();
        foreach (var (produto, quantidade) in itens)
        {
            var doProduto = await cliente.GetStringAsync(new Uri($"/cardapio/produtos/{produto:D}/grupos-opcao", UriKind.Relative));
            corpo.Add(new { produtoId = produto, quantidade, opcaoIds = doProduto.Contains(limao.ToString("D"), StringComparison.Ordinal) ? [limao] : Array.Empty<Guid>() });
        }

        await EnviarAsync(cliente, HttpMethod.Post, $"/comandas/{comanda:D}/rodadas", new { rodadaId = Guid.CreateVersion7(), versao, itens = corpo });
    }

    private static async Task<long> TotalAsync(HttpClient cliente, Guid comanda) => (await cliente.GetFromJsonAsync<JsonElement>($"/comandas/{comanda:D}/conta")).GetProperty("totalCentavos").GetInt64();

    private static async Task<List<ItemNaCozinhaBody>> NaCozinhaAsync(HttpClient cliente) =>
        [.. (await cliente.GetFromJsonAsync<JsonElement>("/cozinha/fila")).GetProperty("pedidos").EnumerateArray().SelectMany(p => p.GetProperty("itens").Deserialize<List<ItemNaCozinhaBody>>(JsonSerializerOptions.Web)!)];

    /// <summary>Somebody who may give discounts up to a limit, on any comanda.</summary>
    private static async Task GerenteAsync(WebApplicationFactory<Program> api, decimal? percentual, long? valor, long? noDia = null)
    {
        var perfis = api.Services.GetRequiredService<GestaoDePerfis>();
        var pedido = new Pedinte(DonoA, OrgA, UnitA);
        var regras = VeASala.Select(p => new RegraDeAcesso(RuleEffect.Allow, p));
        var criado = await perfis.CriarAsync(pedido, "Gerente com limite", [.. regras, new RegraDeAcesso(RuleEffect.Allow, "comanda:desconto", null, percentual, valor, noDia)]);
        Assert.Equal(ResultadoGestao.Ok, criado.Resultado);
        Assert.Equal(ResultadoGestao.Ok, await perfis.AtribuirAsync(pedido, Garcom, criado.Id!.Value));
    }
}
