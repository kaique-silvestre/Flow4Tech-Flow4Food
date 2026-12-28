using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Flow4Tech.Kernel.Plataforma;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0379: which products leave little, what to order and whether the event was worth it, asked to the assistant. Each figure the provider received is compared with the one of the route behind the screen, on the same
/// host, database and simulated provider as the other questions.
/// </summary>
public sealed partial class AssistenteEndpointsTests
{
    private const string Musico = "Joaquim do Cavaco";

    private static string Reais(JsonElement centavos) => string.Create(CultureInfo.GetCultureInfo("pt-BR"), $"R$ {centavos.GetInt64() / 100m:N2}");

    private async Task<JsonElement> PerguntarSobreAsync(HttpClient pessoa, string consulta, object entrada)
    {
        Responder(Pede(consulta, entrada), Fala("ok"));
        await PerguntarAsync(pessoa, null, consulta);
        return Recebido();
    }

    private Task FecharComandasAsync() => GravarAsync(OrgA, UnitA, tx => ExecAsync(tx, "UPDATE comandas SET estado = 'fechada', fechada_em = now() WHERE estado = 'aberta'"));

    [Fact]
    public async Task Products_that_leave_little_come_with_the_figures_of_the_screen_and_the_ones_without_cost_have_none()
    {
        await using var api = Host();
        using var dono = await ClienteAsync(api, DonoA, OrgA, UnitA);
        await SalvaAsync(dono, Chave);
        var categoria = await CriarAsync(dono, "/cardapio/categorias", new { nome = "Drinques" });
        var cachaca = await CriarAsync(dono, "/estoque/insumos", new { nome = "Cachaça", categoria = "bebidas", unidadeBase = "ml", controlaEstoque = true });
        var fornecedor = await CriarAsync(dono, "/compras/fornecedores", new { nome = "Alambique", cnpj = (string?)null, insumoIds = new[] { cachaca } });
        await CriarAsync(dono, "/compras", new { fornecedorId = fornecedor, chave = Guid.CreateVersion7(), itens = new[] { new { insumoId = cachaca, quantidade = 1_000m, valorTotalCentavos = 10_000L } } });
        foreach (var (codigo, nome, preco, ml) in new[] { ("C1", "Caipirinha", 1_000, 90m), ("C2", "Batida", 1_000, 95m), ("C3", "Dose", 5_000, 50m), ("C4", "Porção", 3_000, 0m) })
        {
            var produto = await CriarAsync(dono, "/cardapio/produtos", new { codigo, nome, precoCentavos = preco, categoriaId = categoria });
            if (ml > 0)
            {
                await EnviarAsync(dono, HttpMethod.Put, $"/estoque/fichas/produtos/{produto}", new { rendimento = 1m, versao = 0, itens = new[] { new { insumoId = cachaca, quantidade = ml } } });
            }
        }

        var tela = await dono.GetFromJsonAsync<JsonElement>("/cardapio/margem");
        var daTela = tela.GetProperty("produtos").EnumerateArray().ToDictionary(p => p.GetProperty("nome").GetString()!);

        Responder(Pede("consultar_lucro_por_produto", new { }), Fala("ok"));
        var eventos = await PerguntarAsync(dono, null, "que produtos dão pouco lucro?");
        Assert.Equal("/salao/cardapio?aba=lucro", Campo(eventos.Single(e => e.Nome == "tela"), "caminho"));
        var dados = Recebido();
        Assert.Equal((2, 1, 1), (dados.GetProperty("produtosComMenosLucroDoQueDeveriam").GetInt32(), dados.GetProperty("produtosNoAlvo").GetInt32(), dados.GetProperty("produtosSemCustoCompleto").GetInt32()));

        // The farthest from the target first, each with the numbers of the screen.
        var produtos = dados.GetProperty("produtos").EnumerateArray().ToList();
        Assert.Equal(["Batida", "Caipirinha"], produtos.Select(p => p.GetProperty("produto").GetString()));
        Assert.All(produtos, p =>
        {
            var igual = daTela[p.GetProperty("produto").GetString()!];
            Assert.Equal("abaixo", igual.GetProperty("situacao").GetString());
            Assert.Equal(Reais(igual.GetProperty("precoCentavos")), p.GetProperty("preco").GetString());
            Assert.Equal(Reais(igual.GetProperty("custoCentavos")), p.GetProperty("custo").GetString());
            Assert.Equal(Reais(igual.GetProperty("lucroCentavos")), p.GetProperty("lucroPorVenda").GetString());
            Assert.Equal("Cachaça", p.GetProperty("insumoQueMaisPesa").GetString());
        });
        Assert.Equal(("R$ 0,50", "5%"), (produtos[0].GetProperty("lucroPorVenda").GetString(), produtos[0].GetProperty("sobraDoPreco").GetString()));
        Assert.Contains("sem custo completo", dados.GetProperty("aviso").GetString(), StringComparison.Ordinal);

        var semCusto = Assert.Single((await PerguntarSobreAsync(dono, "consultar_lucro_por_produto", new { quais = "sem-custo" })).GetProperty("produtos").EnumerateArray());
        Assert.Equal(("Porção", "ficha técnica"), (semCusto.GetProperty("produto").GetString(), semCusto.GetProperty("oQueFalta").GetString()));
        Assert.Equal((JsonValueKind.Null, JsonValueKind.Null), (semCusto.GetProperty("custo").ValueKind, semCusto.GetProperty("lucroPorVenda").ValueKind));
        Assert.Equal("Dose", Assert.Single((await PerguntarSobreAsync(dono, "consultar_lucro_por_produto", new { quais = "no-alvo" })).GetProperty("produtos").EnumerateArray()).GetProperty("produto").GetString());
    }

    [Fact]
    public async Task What_to_order_is_the_list_of_the_screen_and_a_draft_is_said_to_be_still_unsent()
    {
        await using var api = Host();
        using var dono = await ClienteAsync(api, DonoA, OrgA, UnitA);
        await SalvaAsync(dono, Chave);
        var agua = await CriarAsync(dono, "/estoque/insumos", new { nome = "Água", categoria = "bebidas", unidadeBase = "un", controlaEstoque = true, embalagens = new[] { new { nome = "Caixa", quantidade = 12m } } });
        var sal = await CriarAsync(dono, "/estoque/insumos", new { nome = "Sal", categoria = "secos", unidadeBase = "g", controlaEstoque = true });
        var fornecedor = await CriarAsync(dono, "/compras/fornecedores", new { nome = "Zé das Bebidas", insumoIds = new[] { agua }, rotina = new { diasDeEntrega = Enumerable.Range(0, 7).ToArray(), antecedenciaDias = 1, horarioLimite = (string?)null } });
        foreach (var insumo in new[] { agua, sal })
        {
            await EnviarAsync(dono, HttpMethod.Put, $"/estoque/insumos/{insumo}/alerta", new { tipo = "fixo", valor = 10m, versao = 0 });
        }

        var tela = await dono.GetFromJsonAsync<JsonElement>("/compras/a-pedir");
        var daAgua = tela.GetProperty("fornecedores")[0].GetProperty("itens")[0];
        Responder(Pede("consultar_a_pedir", new { }), Fala("ok"));
        var eventos = await PerguntarAsync(dono, null, "o que preciso pedir?");
        Assert.Equal("/gestao/compras?aba=a-pedir", Campo(eventos.Single(e => e.Nome == "tela"), "caminho"));
        var dados = Recebido();
        Assert.Equal((2, 0), (dados.GetProperty("insumosParaPedir").GetInt32(), dados.GetProperty("insumosQueNaoPrecisamDeOutroPedido").GetInt32()));
        var (primeira, segunda) = (dados.GetProperty("paraPedir")[0], dados.GetProperty("paraPedir")[1]);
        Assert.Equal(
            ("Água", "0 un", "Zé das Bebidas", $"{daAgua.GetProperty("quantidade").GetDecimal():0} Caixa ({daAgua.GetProperty("quantidadeNaBase").GetDecimal():0} un)"),
            (primeira.GetProperty("insumo").GetString(), primeira.GetProperty("resta").GetString(), primeira.GetProperty("fornecedor").GetString(), primeira.GetProperty("pedir").GetString()));
        var ate = DateOnly.Parse(tela.GetProperty("fornecedores")[0].GetProperty("proximoPedido").GetProperty("pedirAte").GetString()!, CultureInfo.InvariantCulture);
        Assert.Contains(ate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), primeira.GetProperty("pedirAte").GetString(), StringComparison.Ordinal);
        Assert.Equal(("Sal", "falta escolher o fornecedor", JsonValueKind.Null), (segunda.GetProperty("insumo").GetString(), segunda.GetProperty("fornecedor").GetString(), segunda.GetProperty("pedirAte").ValueKind));

        // The whole need goes into a draft: nothing else to order of it, but nobody was told yet.
        await CriarAsync(dono, "/compras/pedidos", new { fornecedorId = fornecedor, chave = Guid.CreateVersion7(), observacao = $"falar com {Cliente}", itens = new[] { new { insumoId = agua, quantidade = 50m, valorTotalCentavos = 5_000L } } });
        dados = await PerguntarSobreAsync(dono, "consultar_a_pedir", new { });
        Assert.Equal(1, dados.GetProperty("insumosParaPedir").GetInt32());
        var aChegar = Assert.Single(Assert.Single(dados.GetProperty("jaEmPedido").EnumerateArray()).GetProperty("aChegar").EnumerateArray());
        Assert.Equal(("50 un", "rascunho, falta enviar ao fornecedor"), (aChegar.GetProperty("quantidade").GetString(), aChegar.GetProperty("situacao").GetString()));
        Assert.Contains("ainda não foi enviado", dados.GetProperty("aviso").GetString(), StringComparison.Ordinal);
        var compras = await PerguntarSobreAsync(dono, "consultar_compras", new { });
        Assert.Equal((0, 1, "rascunho"), (compras.GetProperty("faltaChegar").GetInt32(), compras.GetProperty("pedidosPorEnviar").GetInt32(), compras.GetProperty("compras")[0].GetProperty("pedidoAoFornecedor").GetString()));
        Assert.All(_provedor.Pedidos, p => Assert.DoesNotContain(Cliente, p.Corpo, StringComparison.Ordinal));

        // The service behind the route also asks to see the stock: without it the tool is not there, as the route answers 403.
        await DarAsync(api, Garcom, "Compra sem ver o estoque", "ia:usar", "compra:criar", "fornecedor:ver");
        using var comprador = await ClienteAsync(api, Garcom, OrgA, UnitA);
        Responder(Pede("consultar_a_pedir", new { }), Fala("Não vejo isso."));
        await PerguntarAsync(comprador, null, "o que preciso pedir?");
        Assert.DoesNotContain("consultar_a_pedir", Oferecidas(Conversas()[^1]));
        var (recusa, erro) = Recebidos(Conversas()[^1]).Single();
        Assert.True(erro);
        Assert.Contains("não tem permissão", recusa.GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_event_is_told_as_provisional_until_the_comandas_close_and_then_with_the_result_of_the_screen()
    {
        await using var api = Host();
        using var dono = await ClienteAsync(api, DonoA, OrgA, UnitA);
        await SalvaAsync(dono, Chave);
        await SemearCasaAsync(dono);
        var dia = (await HojeAsync(dono)).AddDays(-2);
        object Evento(string titulo, DateOnly quando, string? visibilidade = null, bool diaInteiro = false) =>
            new { tipo = "evento", titulo, data = quando, descricao = $"reserva da {Cliente}", diaInteiro, horaInicio = diaInteiro ? null : "20:00", horaFim = diaInteiro ? null : "02:00", visibilidade };
        var pagode = await CriarAsync(dono, "/calendario/itens", Evento("Pagode de sexta", dia));
        await CriarAsync(dono, "/calendario/itens", Evento($"Jantar com {Cliente}", dia, "pessoal"));
        await CriarAsync(dono, "/calendario/itens", Evento("Feriado", dia.AddDays(1), diaInteiro: true));
        await CriarAsync(dono, "/calendario/itens", Evento("Samba de amanhã", dia.AddDays(3)));
        await EnviarAsync(dono, HttpMethod.Put, $"/calendario/itens/{pagode}/financeiro", new { atracao = Musico, custos = new object[] { new { descricao = $"Cachê {Musico}", previstoCentavos = 700, realCentavos = 900 }, new { descricao = "Som", previstoCentavos = 300 } }, versao = 0 });

        // What was launched goes to 21:00 of the event, on the clock of the house.
        var lancado = new DateTimeOffset(dia.ToDateTime(new TimeOnly(21, 0)), TimeSpan.FromHours(-3)).ToUniversalTime();
        await GravarAsync(OrgA, UnitA, tx => ExecAsync(tx, "UPDATE rodadas SET enviada_em = @q", ("q", lancado)));
        var rota = $"/calendario/itens/{pagode}/financeiro/resultado";
        var noDia = new { de = $"{dia:yyyy-MM-dd}" };

        Responder(Pede("consultar_resultado_de_eventos", noDia), Fala("ok"));
        var eventos = await PerguntarAsync(dono, null, "o pagode de sexta valeu?");
        Assert.Equal("/gestao/calendario", Campo(eventos.Single(e => e.Nome == "tela"), "caminho"));
        var provisorio = Assert.Single(Recebido().GetProperty("eventos").EnumerateArray());
        Assert.Equal("provisorio", (await dono.GetFromJsonAsync<JsonElement>(rota)).GetProperty("estado").GetString());
        Assert.Equal(("Pagode de sexta", "provisório, por enquanto faltou R$ 12,00"), (provisorio.GetProperty("evento").GetString(), provisorio.GetProperty("resultado").GetString()));
        Assert.StartsWith("resultado provisório: comandas do evento ainda abertas", provisorio.GetProperty("situacao").GetString(), StringComparison.Ordinal);
        Assert.Contains("ainda vai mudar", provisorio.GetProperty("aviso").GetString(), StringComparison.Ordinal);

        // Two ordinary dates with the house open, when nothing was sold at these hours.
        await VendasAsync(OrgA, UnitA, DonoA, dia.AddDays(-7), 5_000, 1);
        await VendasAsync(OrgA, UnitA, DonoA, dia.AddDays(-14), 5_000, 1);
        await FecharComandasAsync();
        var fechado = Assert.Single((await PerguntarSobreAsync(dono, "consultar_resultado_de_eventos", noDia)).GetProperty("eventos").EnumerateArray());
        var daTela = await dono.GetFromJsonAsync<JsonElement>(rota);
        Assert.Equal(("fechado", 800L), (daTela.GetProperty("estado").GetString(), daTela.GetProperty("resultadoCentavos").GetInt64()));
        Assert.Equal(("resultado fechado", $"sobrou {Reais(daTela.GetProperty("resultadoCentavos"))}"), (fechado.GetProperty("situacao").GetString(), fechado.GetProperty("resultado").GetString()));
        Assert.Equal(
            (Reais(daTela.GetProperty("vendas").GetProperty("consumoCentavos")), Reais(daTela.GetProperty("custos").GetProperty("usadoCentavos"))),
            (fechado.GetProperty("consumo").GetString(), fechado.GetProperty("custosDoEvento").GetString()));
        var comparacao = daTela.GetProperty("comparacao");
        Assert.Equal(2, comparacao.GetProperty("datas").GetArrayLength());
        Assert.Equal($"{Reais(comparacao.GetProperty("vendasAMaisCentavos"))} a mais", fechado.GetProperty("comparacao").GetProperty("vendasDoEvento").GetString());
        Assert.True(daTela.GetProperty("empateFaltaCusto").GetBoolean());
        Assert.Contains("falta o custo", fechado.GetProperty("vendasParaEmpatar").GetString(), StringComparison.Ordinal);
        Assert.DoesNotContain("provisório", fechado.GetRawText(), StringComparison.Ordinal);
        Assert.Contains("contados pelo previsto: 1", fechado.GetProperty("aviso").GetString(), StringComparison.Ordinal);

        // Without dates: the last days, the newest first. An event without hours says why it has no result; one that did not start has none.
        var ultimos = (await PerguntarSobreAsync(dono, "consultar_resultado_de_eventos", new { })).GetProperty("eventos").EnumerateArray().ToList();
        Assert.Equal(["Feriado", "Pagode de sexta"], ultimos.Select(e => e.GetProperty("evento").GetString()));
        Assert.Contains("falta a hora", ultimos[0].GetProperty("situacao").GetString(), StringComparison.Ordinal);
        var amanha = Assert.Single((await PerguntarSobreAsync(dono, "consultar_resultado_de_eventos", new { de = $"{dia.AddDays(3):yyyy-MM-dd}" })).GetProperty("eventos").EnumerateArray());
        Assert.Equal(("ainda não começou, então não há resultado", JsonValueKind.Null), (amanha.GetProperty("situacao").GetString(), amanha.GetProperty("resultado").ValueKind));

        // Nothing of the customer, of the personal event or of who was paid reached the provider.
        Assert.All(_provedor.Pedidos, p =>
        {
            Assert.DoesNotContain(Cliente, p.Corpo, StringComparison.Ordinal);
            Assert.DoesNotContain(Musico, p.Corpo, StringComparison.Ordinal);
        });

        // In the other unit there is no such event.
        using var naPraia = await ClienteAsync(api, DonoA, OrgA, UnitA2);
        Assert.Equal(0, (await PerguntarSobreAsync(naPraia, "consultar_resultado_de_eventos", noDia)).GetProperty("quantosEventos").GetInt32());
    }

    [Theory]
    [InlineData("consultar_lucro_por_produto", "margem")]
    [InlineData("consultar_a_pedir", "compras")]
    [InlineData("consultar_resultado_de_eventos", "calendario", "resultado-de-evento")]
    public async Task Each_question_is_there_only_while_every_area_of_its_screen_is_on(string consulta, params string[] areas)
    {
        ArgumentNullException.ThrowIfNull(areas);
        foreach (var ligadas in areas.Select(fora => areas.Where(a => a != fora).ToArray()).Append(areas))
        {
            await ConferirAreasAsync(consulta, ligadas, ligadas.Length == areas.Length);
        }
    }

    private async Task ConferirAreasAsync(string consulta, string[] ligadas, bool existe)
    {
        var funcionalidades = new SoAlgumasAreas(["assistente", .. ligadas]);
        await using var api = Host(s => s.Replace(ServiceDescriptor.Singleton<IFuncionalidades>(funcionalidades)));
        using var dono = await ClienteAsync(api, DonoA, OrgA, UnitA);
        _provedor.Roteiro = null;
        await SalvaAsync(dono, Chave);
        Responder(Pede(consulta, new { }), Fala("ok"));
        await PerguntarAsync(dono, null, consulta);
        Assert.Equal(existe, Oferecidas(Conversas()[^1]).Contains(consulta));
        Assert.Equal(!existe, Recebidos(Conversas()[^1]).Single().Erro);
    }
}
