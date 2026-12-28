using System.Text.Json.Nodes;
using Flow4Tech.Assistente.Application;
using Flow4Tech.Calendario.Application;
using Flow4Tech.Calendario.Domain;
using Flow4Tech.Compras.Application;
using Flow4Tech.Estoque.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Organizacao.Application;
using Flow4Tech.Relatorios.Application;

namespace Flow4Tech.Api;

/// <summary>F4-0379: which products leave little. The figures are the ones of the tab "Lucro por produto"; a product whose cost is not known in full never gets a number.</summary>
internal sealed class ConsultarLucroPorProduto(PecasDaConsulta pecas, GestaoDeMargem margem) : ConsultaDaCasa(pecas)
{
    private const string Abaixo = "abaixo";
    private const string NoAlvo = "no-alvo";
    private const string SemCusto = "sem-custo";

    public override string Nome => "consultar_lucro_por_produto";

    public override IReadOnlyList<string> Permissoes { get; } = [MargemPermissions.Ver];

    public override CategoriaDeDados Categoria => CategoriasDeDados.Cardapio;

    public override IReadOnlyList<string> Rotas { get; } = ["/cardapio/margem"];

    public override string Caminho => "/salao/cardapio?aba=lucro";

    protected override string Descricao =>
        "Quanto cada produto do cardápio deixa de lucro por venda agora, nesta unidade: preço, custo, lucro, a parte do preço que sobra, o alvo e o insumo que mais pesa. Sem 'quais', vêm os que dão menos lucro do que deveriam, do pior para o melhor. Não diz quanto se ganhou em um período: para isso existe o DRE.";

    protected override IReadOnlyList<CampoDaConsulta> Campos { get; } =
    [
        new("quais", "'abaixo': dão menos lucro que o alvo. 'no-alvo': chegam ao alvo. 'sem-custo': falta algo para calcular o lucro.", [Abaixo, NoAlvo, SemCusto]),
    ];

    protected override async Task<JsonObject?> ConsultarAsync(IRequestContext request, PedidoDaConsulta pedido, CancellationToken cancellationToken)
    {
        var painel = MargemEndpoints.Dto(await margem.PainelAsync(request, cancellationToken));
        var grupos = painel.Produtos.ToLookup(p => p.Situacao is Abaixo or NoAlvo ? p.Situacao : SemCusto);
        var quais = pedido.Escolha("quais") ?? Abaixo;
        var escolhidos = grupos[quais].OrderByDescending(p => p.Alvo.Percentual - (p.MargemPercentual ?? p.Alvo.Percentual)).ThenBy(p => p.Nome, StringComparer.CurrentCultureIgnoreCase).ToList();
        return new JsonObject
        {
            ["produtosComMenosLucroDoQueDeveriam"] = grupos[Abaixo].Count(),
            ["produtosNoAlvo"] = grupos[NoAlvo].Count(),
            ["produtosSemCustoCompleto"] = grupos[SemCusto].Count(),
            ["alvoDaCasa"] = $"sobrar {painel.AlvoDaCasa}% do preço",
            ["quais"] = quais,
            ["produtos"] = new JsonArray([.. escolhidos.Take(MaximoDeLinhas).Select(p => new JsonObject
            {
                ["produto"] = p.Nome,
                ["preco"] = EmTexto.Dinheiro(p.PrecoCentavos),
                ["custo"] = EmTexto.Dinheiro(p.CustoCentavos),
                ["lucroPorVenda"] = EmTexto.Dinheiro(p.LucroCentavos),
                ["sobraDoPreco"] = p.MargemPercentual is { } sobra ? EmTexto.Percentual((long)(sobra * 100)) : null,
                ["alvo"] = $"{p.Alvo.Percentual}%",
                ["insumoQueMaisPesa"] = p.MaisPesa?.Nome,
                ["oQueFalta"] = p.Situacao switch { "sem-ficha" => "ficha técnica", "custo-incompleto" => "o custo de um insumo", "sem-preco" => "preço de venda", _ => null },
            })]),
            ["aviso"] = escolhidos.Count > MaximoDeLinhas ? $"A lista traz os {MaximoDeLinhas} primeiros; os outros estão na tela."
                : quais == Abaixo && grupos[SemCusto].Any() ? "Há produtos sem custo completo: deles não dá para dizer o lucro."
                : null,
        };
    }
}

/// <summary>F4-0379: what to order, as the tab "A pedir" shows it. No prices: the list has none.</summary>
internal sealed class ConsultarAPedir(PecasDaConsulta pecas, ListaAPedir lista, AgendaDaUnidade agenda) : ConsultaDaCasa(pecas)
{
    public override string Nome => "consultar_a_pedir";

    public override IReadOnlyList<string> Permissoes { get; } = [ComprasPermissions.Criar, ComprasPermissions.VerFornecedores, EstoquePermissions.Ver];

    public override IReadOnlyList<string> PermissoesDoServico { get; } = [EstoquePermissions.Ver];

    public override CategoriaDeDados Categoria => CategoriasDeDados.Estoque;

    /// <summary>The list, and the screen it is a tab of.</summary>
    public override IReadOnlyList<string> Rotas { get; } = ["/compras/a-pedir", "/compras"];

    public override string Caminho => "/gestao/compras?aba=a-pedir";

    protected override string Descricao =>
        "O que falta comprar agora: os insumos abaixo do mínimo, com a quantidade sugerida (já descontado o que está para chegar), de qual fornecedor, até quando pedir e quanto o estoque ainda dura. Mostra também o que já foi pedido e o que está em pedido por enviar.";

    protected override async Task<JsonObject?> ConsultarAsync(IRequestContext request, PedidoDaConsulta pedido, CancellationToken cancellationToken)
    {
        if (await lista.LerAsync(request, cancellationToken) is not { } itens)
        {
            return null;
        }

        var agora = Pecas.Agora;
        var daTela = ComprasEndpoints.Dto(itens, agora, await agenda.FusoAsync(request.Organization.OrganizationId, request.Organization.UnitId, agora, cancellationToken));
        var pedir = daTela.Fornecedores.SelectMany(f => f.Itens.Select(i => (Item: i, De: (APedirDoFornecedorDto?)f))).Concat(daTela.SemFornecedor.Select(i => (Item: i, De: (APedirDoFornecedorDto?)null))).ToList();
        return new JsonObject
        {
            ["insumosParaPedir"] = pedir.Count,
            ["paraPedir"] = new JsonArray([.. pedir.Take(MaximoDeLinhas).Select(p =>
            {
                var linha = Estoque(p.Item);
                linha["pedir"] = Sugestao(p.Item);
                linha["fornecedor"] = p.De?.Fornecedor ?? "falta escolher o fornecedor";
                linha["pedirAte"] = p.De?.ProximoPedido is { } prazo ? EmTexto.Periodo(prazo.PedirAte, prazo.PedirAte) + (prazo.HorarioLimite is { } hora ? $", {hora}" : "") : null;
                linha["entrega"] = p.De?.ProximoPedido is { } proximo ? EmTexto.Periodo(proximo.EntregaEm, proximo.EntregaEm) : null;
                linha["aChegar"] = AChegar(p.Item);
                return linha;
            })]),
            ["insumosQueNaoPrecisamDeOutroPedido"] = daTela.JaPedidos.Count,
            ["jaEmPedido"] = new JsonArray([.. daTela.JaPedidos.Take(MaximoDeLinhas).Select(i =>
            {
                var linha = Estoque(i);
                linha["aChegar"] = AChegar(i);
                return linha;
            })]),
            ["aviso"] = pedir.Count > MaximoDeLinhas || daTela.JaPedidos.Count > MaximoDeLinhas ? $"As listas trazem no máximo {MaximoDeLinhas} insumos cada; os outros estão na tela."
                : itens.Any(i => i.AChegar.Any(c => c.Rascunho)) ? "Há pedido em rascunho: ele ainda não foi enviado ao fornecedor."
                : pedir.Count == 0 ? "Só entram insumos com alerta de estoque definido."
                : null,
        };
    }

    private static JsonObject Estoque(ItemAPedirDto i) => new()
    {
        ["insumo"] = i.Insumo,
        ["resta"] = EmTexto.Quantidade(i.Disponivel, i.UnidadeBase),
        ["minimo"] = EmTexto.Quantidade(i.Minimo, i.UnidadeBase),
        ["dura"] = i.DuraDias switch { null => null, 0 => "menos de 1 dia", 1 => "1 dia", { } dias => $"{dias} dias" },
    };

    private static string? Sugestao(ItemAPedirDto i) =>
        i.QuantidadeNaBase is not { } naBase ? null
        : i.Medida is { } medida && medida != i.UnidadeBase ? $"{EmTexto.Quantidade(i.Quantidade!.Value, medida)} ({EmTexto.Quantidade(naBase, i.UnidadeBase)})"
        : EmTexto.Quantidade(naBase, i.UnidadeBase);

    private static JsonArray AChegar(ItemAPedirDto i) => new([.. i.AChegar.Take(MaximoDeLinhas).Select(c => new JsonObject
    {
        ["compra"] = c.Numero,
        ["quantidade"] = EmTexto.Quantidade(c.QuantidadeNaBase, i.UnidadeBase),
        ["situacao"] = c.Rascunho ? "rascunho, falta enviar ao fornecedor" : "já pedido",
        ["previstoPara"] = c is { Rascunho: false, PrevistoPara: { } quando } ? EmTexto.Dia(quando) : null,
    })]);
}

/// <summary>
/// F4-0379: was the event worth it. An event is told by its title, as on the calendar; its description, the names in its costs (who was paid) and the titles of the others at the same hour stay out, and so does a
/// personal event. A result that may still change carries that in its own words, not only beside it.
/// </summary>
internal sealed class ConsultarResultadoDeEventos(PecasDaConsulta pecas, GestaoDoCalendario calendario, GestaoDoResultadoDoEvento resultados) : ConsultaDaCasa(pecas)
{
    /// <summary>Without dates: today and the week before it, so the same weekday comes too.</summary>
    private const int DiasAntes = 7;

    public override string Nome => "consultar_resultado_de_eventos";

    public override IReadOnlyList<string> Permissoes { get; } = [CalendarioPermissions.Ver, EventoPermissions.VerResultado];

    public override CategoriaDeDados Categoria => CategoriasDeDados.Financeiro;

    public override IReadOnlyList<string> Rotas { get; } = ["/calendario", "/calendario/itens/{id:guid}/financeiro/resultado"];

    public override string Caminho => "/gestao/calendario";

    protected override string Descricao =>
        "Se cada evento da casa (show, pagode, jogo) valeu a pena: quanto sobrou ou faltou, com o consumo, o couvert, o custo do que foi vendido e os custos do evento, quanto vendeu a mais que em um dia comum e quanto precisa vender para empatar. Procure pelo dia em que o evento começou. Sem datas, vêm os de hoje e dos últimos 7 dias.";

    protected override IReadOnlyList<CampoDaConsulta> Campos => Periodo;

    protected override async Task<JsonObject?> ConsultarAsync(IRequestContext request, PedidoDaConsulta pedido, CancellationToken cancellationToken)
    {
        var (de, ate) = (pedido.De ?? pedido.Hoje.AddDays(-DiasAntes), pedido.Ate ?? pedido.Hoje);
        if (await calendario.ConsultarAsync(request, de, ate, true, null, RegrasDoCalendario.Evento, cancellationToken) is not { } agenda)
        {
            return null;
        }

        var eventos = agenda.Ocorrencias.Where(o => o.Visibilidade != RegrasDoCalendario.VisibilidadePessoal).Reverse().ToList();
        var linhas = new JsonArray();
        foreach (var evento in eventos.Take(MaximoDeLinhas))
        {
            var lido = await resultados.LerAsync(request, evento.ItemId, evento.Recorrente ? evento.DataOriginal : null, cancellationToken);
            linhas.Add(Linha(evento, lido));
        }

        return new JsonObject
        {
            ["periodo"] = EmTexto.Periodo(de, ate),
            ["quantosEventos"] = eventos.Count,
            ["eventos"] = linhas,
            ["aviso"] = eventos.Count > MaximoDeLinhas ? $"A lista traz os {MaximoDeLinhas} mais recentes do período; os outros estão na tela." : null,
        };
    }

    private static JsonObject Linha(OcorrenciaDoCalendario o, RespostaDoResultado lido)
    {
        var linha = new JsonObject
        {
            ["evento"] = o.Titulo,
            ["dia"] = EmTexto.Periodo(o.Data, o.Data),
            ["horario"] = o is { HoraInicio: { } inicio, HoraFim: { } fim } ? $"{inicio:HH\\:mm} às {fim:HH\\:mm}" : null,
        };
        if (lido.Evento is not { } e)
        {
            linha["situacao"] = lido.Motivo == RegrasDoFinanceiroDoEvento.SemHorario
                ? "sem resultado: falta a hora de início e de fim do evento"
                : "sem resultado: o evento não é só desta unidade";
            return linha;
        }

        var provisorio = e.Estado == EstadoDoResultado.Provisorio;
        linha["situacao"] = e.Estado switch
        {
            EstadoDoResultado.NaoComecou => "ainda não começou, então não há resultado",
            EstadoDoResultado.MesArquivado => "as vendas daquele mês já foram arquivadas, então não dá mais para calcular o resultado",
            EstadoDoResultado.Fechado => "resultado fechado",
            _ when e.ComandasAbertas > 0 => $"resultado provisório: comandas do evento ainda abertas e fora da conta: {e.ComandasAbertas}",
            _ => "resultado provisório: o evento ainda não acabou",
        };
        linha["resultado"] = e.ResultadoCentavos is { } valor ? (provisorio ? "provisório, por enquanto " : "") + Frase(valor) : null;
        if (e.Vendas is { } v)
        {
            linha["consumo"] = EmTexto.Dinheiro(v.ConsumoCentavos);
            linha["couvert"] = v.CouvertQuantidade > 0 ? EmTexto.Dinheiro(v.CouvertCentavos) : null;
            linha["custoDoQueFoiVendido"] = EmTexto.Dinheiro(v.CustoDoVendidoCentavos);
        }

        linha["custosDoEvento"] = EmTexto.Dinheiro(e.Custos.ValorCentavos);
        linha["custosPrevistos"] = EmTexto.Dinheiro(e.Custos.PrevistoCentavos);
        linha["vendasParaEmpatar"] = e.Empate.VendasCentavos is { } empate ? EmTexto.Dinheiro(empate) : e.Empate.FaltaCusto ? "não dá para saber: falta o custo de algum produto" : null;
        linha["comparacao"] = e.Comparacao is { } c
            ? new JsonObject
            {
                ["diasComuns"] = new JsonArray([.. c.Datas.Select(d => (JsonNode)EmTexto.Periodo(d, d))]),
                ["vendaMediaNelesNoMesmoHorario"] = EmTexto.Dinheiro(c.VendasMediaCentavos),
                ["vendasDoEvento"] = AMais(c.VendasAMaisCentavos),
                ["sobrouJaPagosOsCustosDoEvento"] = AMais(c.ResultadoAMaisCentavos),
            }
            : null;
        string?[] avisos =
        [
            provisorio ? "O resultado é provisório e ainda vai mudar." : null,
            e.Vendas is not null && e.Custos.SemReal > 0 ? $"Custos do evento sem valor real, contados pelo previsto: {e.Custos.SemReal}." : null,
            e.Vendas is { ProdutosSemCusto: > 0 } ? $"Produtos vendidos sem custo completo: {e.Vendas.ProdutosSemCusto}. Sobrou menos do que aparece." : null,
            e.Vendas is not null && e.NaMesmaHora.Count > 0 ? "Houve outro evento na mesma hora, e as vendas desse horário contam inteiras em cada um." : null,
        ];
        linha["aviso"] = avisos.Any(a => a is not null) ? string.Join(' ', avisos.OfType<string>()) : null;
        return linha;
    }

    /// <summary>Against an ordinary day; null while the event is not final.</summary>
    private static string? AMais(long? centavos) => centavos switch
    {
        null => null,
        0 => "o mesmo",
        { } valor => $"{EmTexto.Dinheiro(Math.Abs(valor))} a {(valor > 0 ? "mais" : "menos")}",
    };

    private static string Frase(long centavos) => centavos switch
    {
        0 => "empatou",
        > 0 => $"sobrou {EmTexto.Dinheiro(centavos)}",
        _ => $"faltou {EmTexto.Dinheiro(-centavos)}",
    };
}
