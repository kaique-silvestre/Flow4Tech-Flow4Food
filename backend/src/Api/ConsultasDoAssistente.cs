using System.Text.Json.Nodes;
using Flow4Tech.Assistente.Application;
using Flow4Tech.Caixa.Application;
using Flow4Tech.Caixa.Domain;
using Flow4Tech.Comandas.Application;
using Flow4Tech.Comandas.Domain;
using Flow4Tech.Compras.Application;
using Flow4Tech.Cozinha.Application;
using Flow4Tech.Cozinha.Domain;
using Flow4Tech.Estoque.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Relatorios.Application;

namespace Flow4Tech.Api;

internal static class ConsultasDoAssistente
{
    /// <summary>The questions the assistant may answer about the house. A new one is a class here and a line in this list; the architecture test checks what it declares.</summary>
    public static IServiceCollection AddConsultasDoAssistente(this IServiceCollection services)
    {
        services.AddSingleton<PecasDaConsulta>();
        services.AddSingleton<IFerramentaDoAssistente, ConsultarVendas>();
        services.AddSingleton<IFerramentaDoAssistente, ConsultarProdutosVendidos>();
        services.AddSingleton<IFerramentaDoAssistente, ConsultarComandasAbertas>();
        services.AddSingleton<IFerramentaDoAssistente, ConsultarCozinha>();
        services.AddSingleton<IFerramentaDoAssistente, ConsultarEstoqueBaixo>();
        services.AddSingleton<IFerramentaDoAssistente, ConsultarCompras>();
        services.AddSingleton<IFerramentaDoAssistente, ConsultarCaixa>();
        services.AddSingleton<IFerramentaDoAssistente, ConsultarContasAPagar>();
        services.AddSingleton<IFerramentaDoAssistente, ConsultarContasAReceber>();
        services.AddSingleton<IFerramentaDoAssistente, ConsultarDre>();
        services.AddSingleton<IFerramentaDoAssistente, ConsultarLucroPorProduto>();
        services.AddSingleton<IFerramentaDoAssistente, ConsultarAPedir>();
        services.AddSingleton<IFerramentaDoAssistente, ConsultarResultadoDeEventos>();
        return services;
    }

    /// <summary>Said together with a figure the report itself marks as not whole.</summary>
    internal static string? Aviso(OrigemDoPeriodo origem) =>
        origem.Completo ? null : "Parte deste período veio do sistema antigo ou está sem detalhe: o número pode estar incompleto.";
}

internal sealed class ConsultarVendas(PecasDaConsulta pecas, GestaoDeRelatorios relatorios) : ConsultaDaCasa(pecas)
{
    public override string Nome => "consultar_vendas";

    public override IReadOnlyList<string> Permissoes { get; } = [RelatoriosPermissions.VerVendas];

    public override CategoriaDeDados Categoria => CategoriasDeDados.Vendas;

    public override IReadOnlyList<string> Rotas { get; } = ["/relatorios/vendas-do-dia", "/relatorios/vendas-por-garcom"];

    public override string Caminho => "/gestao/relatorios";

    protected override string Descricao =>
        "Quanto a casa vendeu em um dia ou em um período, com a comparação já feita: um dia com o anterior e com o mesmo dia da semana passada; um período com o de mesmo tamanho logo antes. Sem datas, responde sobre hoje.";

    protected override IReadOnlyList<CampoDaConsulta> Campos => Periodo;

    protected override async Task<JsonObject?> ConsultarAsync(IRequestContext request, PedidoDaConsulta pedido, CancellationToken cancellationToken)
    {
        var (de, ate) = (pedido.De ?? pedido.Hoje, pedido.Ate ?? pedido.Hoje);
        return de == ate ? await DiaAsync(request, de, cancellationToken) : await PeriodoAsync(request, de, ate, pedido.Hoje, cancellationToken);
    }

    private async Task<JsonObject?> DiaAsync(IRequestContext request, DateOnly dia, CancellationToken cancellationToken)
    {
        var vendas = await LerAsync(request, dia, cancellationToken);
        if (vendas is null)
        {
            return null;
        }

        var comparacao = new JsonArray();
        foreach (var outro in new[] { dia.AddDays(-1), dia.AddDays(-7) })
        {
            if (await LerAsync(request, outro, cancellationToken) is { } antes)
            {
                comparacao.Add(new JsonObject
                {
                    ["dia"] = EmTexto.Periodo(outro, outro),
                    ["vendido"] = EmTexto.Dinheiro(antes.Totais.LiquidoCentavos),
                    ["variacao"] = EmTexto.Variacao(vendas.Totais.LiquidoCentavos, antes.Totais.LiquidoCentavos),
                });
            }
        }

        return new JsonObject
        {
            ["dia"] = EmTexto.Periodo(dia, dia),
            ["vendido"] = EmTexto.Dinheiro(vendas.Totais.LiquidoCentavos),
            ["oQueEVendido"] = "pagamentos recebidos no dia, já sem os estornos e sem as gorjetas",
            ["gorjetas"] = EmTexto.Dinheiro(vendas.Totais.GorjetaCentavos),
            ["comandasFechadas"] = vendas.Totais.ComandasFechadas,
            ["ticketMedio"] = EmTexto.Dinheiro(vendas.Totais.TicketMedioCentavos),
            ["porFormaDePagamento"] = new JsonArray([.. vendas.PorMetodo.Where(m => m.LiquidoCentavos != 0).OrderByDescending(m => m.LiquidoCentavos).Take(MaximoDeLinhas)
                .Select(m => new JsonObject { ["forma"] = m.Metodo, ["valor"] = EmTexto.Dinheiro(m.LiquidoCentavos) })]),
            ["comparacao"] = comparacao,
            ["aviso"] = vendas.Fechado ? ConsultasDoAssistente.Aviso(vendas.Origem) : "O dia ainda não terminou: o valor vai mudar.",
        };
    }

    private async Task<JsonObject?> PeriodoAsync(IRequestContext request, DateOnly de, DateOnly ate, DateOnly hoje, CancellationToken cancellationToken)
    {
        var r = await relatorios.VendasPorGarcomAsync(request, new ConsultaDeVendas(de, ate, null, null, null), cancellationToken);
        if (r.Relatorio is not { } vendas)
        {
            return null;
        }

        return new JsonObject
        {
            ["periodo"] = EmTexto.Periodo(de, ate),
            ["vendido"] = EmTexto.Dinheiro(vendas.TotalCentavos),
            ["oQueEVendido"] = "total das comandas fechadas no período",
            ["comandasFechadas"] = vendas.Comandas,
            ["ticketMedio"] = EmTexto.Dinheiro(vendas.TicketMedioCentavos),
            ["comparacao"] = new JsonObject
            {
                ["periodo"] = EmTexto.Periodo(vendas.Anterior.De, vendas.Anterior.Ate),
                ["vendido"] = EmTexto.Dinheiro(vendas.Anterior.TotalCentavos),
                ["variacao"] = EmTexto.Variacao(vendas.Anterior.VariacaoDoTotalPontosBase),
            },
            ["aviso"] = ate >= hoje ? "O período ainda não terminou: o valor vai mudar." : ConsultasDoAssistente.Aviso(vendas.Origem) ?? ConsultasDoAssistente.Aviso(vendas.Anterior.Origem),
        };
    }

    private async Task<VendasDoDia?> LerAsync(IRequestContext request, DateOnly dia, CancellationToken cancellationToken) =>
        (await relatorios.VendasDoDiaAsync(request, dia, null, null, cancellationToken)).Vendas;
}

internal sealed class ConsultarProdutosVendidos(PecasDaConsulta pecas, GestaoDeRelatorios relatorios) : ConsultaDaCasa(pecas)
{
    public override string Nome => "consultar_produtos_vendidos";

    public override IReadOnlyList<string> Permissoes { get; } = [RelatoriosPermissions.VerVendas];

    public override CategoriaDeDados Categoria => CategoriasDeDados.Vendas;

    public override IReadOnlyList<string> Rotas { get; } = ["/relatorios/vendas-por-produto"];

    public override string Caminho => "/gestao/relatorios";

    protected override string Descricao => $"Os {MaximoDeLinhas} produtos mais vendidos em um dia ou período, por quantidade ou por receita. Sem datas, responde sobre hoje.";

    protected override IReadOnlyList<CampoDaConsulta> Campos { get; } = [.. Periodo, new("ordem", "O que conta como mais vendido. Sem ele, a quantidade.", ["quantidade", "receita"])];

    protected override async Task<JsonObject?> ConsultarAsync(IRequestContext request, PedidoDaConsulta pedido, CancellationToken cancellationToken)
    {
        var r = await relatorios.VendasPorProdutoAsync(request, new ConsultaDeVendas(pedido.De, pedido.Ate, null, null, null), pedido.Escolha("ordem"), MaximoDeLinhas, cancellationToken);
        return r.Relatorio is not { } vendas
            ? null
            : new JsonObject
            {
                ["periodo"] = EmTexto.Periodo(vendas.De, vendas.Ate),
                ["ordem"] = vendas.Ordem,
                ["produtosDiferentesVendidos"] = vendas.TotalDeProdutos,
                ["produtos"] = new JsonArray([.. vendas.Produtos.Select(p => new JsonObject
                {
                    ["produto"] = p.ProdutoNome,
                    ["quantidade"] = p.Quantidade,
                    ["receita"] = EmTexto.Dinheiro(p.ReceitaCentavos),
                    ["parteDaReceita"] = p.ParticipacaoPontosBase is { } parte ? EmTexto.Percentual(parte) : null,
                })]),
                ["aviso"] = ConsultasDoAssistente.Aviso(vendas.Origem),
            };
    }
}

/// <summary>The name of a comanda is often a customer's, so a comanda is told by its number and table. The table is only named to who may open the tables.</summary>
internal sealed class ConsultarComandasAbertas(PecasDaConsulta pecas, GestaoDeComandas comandas, GestaoDeMesas mesas, IPermissaoDoAssistente permissoes) : ConsultaDaCasa(pecas)
{
    public override string Nome => "consultar_comandas_abertas";

    public override IReadOnlyList<string> Permissoes { get; } = [ComandaPermissions.Ver];

    public override CategoriaDeDados Categoria => CategoriasDeDados.Vendas;

    public override IReadOnlyList<string> Rotas { get; } = ["/comandas/central"];

    public override string Caminho => "/salao";

    protected override string Descricao => "As comandas abertas agora (as que a pessoa pode ver), com mesa, consumo e há quanto tempo, e as mesas ocupadas, livres e pedindo a conta.";

    protected override async Task<JsonObject?> ConsultarAsync(IRequestContext request, PedidoDaConsulta pedido, CancellationToken cancellationToken)
    {
        var central = await comandas.ConsultarCentralAsync(request, new FiltroDaCentral(), cancellationToken);
        var telas = await Pecas.Telas.ListarAsync(request, cancellationToken);
        var daCasa = telas.Any(t => t.Caminho == "/salao/mesas") ? await mesas.ListarAsync(request, cancellationToken) : [];
        var nomes = daCasa.ToDictionary(m => m.Mesa.Id, m => m.Mesa.Identificacao);
        var agora = Pecas.Agora;
        var resposta = new JsonObject
        {
            ["comandasAbertas"] = central.Total,
            ["quais"] = await permissoes.PodeAsync(request, ComandaPermissions.VerComandasDeOutros, cancellationToken) ? "todas as da unidade" : "só as desta pessoa",
            ["consumoSomado"] = central.Total == central.Comandas.Count ? EmTexto.Dinheiro(central.Comandas.Sum(c => c.Resumo.ConsumoCentavos)) : null,
            ["comandas"] = new JsonArray([.. central.Comandas.OrderBy(c => c.Comanda.AbertaEm).Take(MaximoDeLinhas).Select(c => new JsonObject
            {
                ["numero"] = c.Comanda.Numero,
                ["mesa"] = c.Comanda.MesaId is { } mesa ? nomes.GetValueOrDefault(mesa) : null,
                ["abertaHa"] = EmTexto.Duracao(agora - c.Comanda.AbertaEm),
                ["semPedidoHa"] = EmTexto.Duracao(agora - c.Resumo.UltimaAtividadeEm),
                ["itens"] = c.Resumo.QuantidadeDeItens,
                ["consumo"] = EmTexto.Dinheiro(c.Resumo.ConsumoCentavos),
            })]),
            ["aviso"] = central.Total > MaximoDeLinhas ? $"A lista traz as {MaximoDeLinhas} abertas há mais tempo; as outras estão na tela." : null,
        };
        if (daCasa.Count > 0)
        {
            resposta["mesas"] = new JsonObject
            {
                ["ocupadas"] = Com(StatusDaMesa.Ocupada),
                ["pedindoAConta"] = Com(StatusDaMesa.AguardandoConta),
                ["reservadas"] = Com(StatusDaMesa.Reservada),
                ["livres"] = daCasa.Count(m => m.Status == StatusDaMesa.Livre),
            };
        }

        return resposta;

        JsonObject Com(StatusDaMesa status)
        {
            var quais = daCasa.Where(m => m.Status == status).Select(m => m.Mesa.Identificacao).ToList();
            return new JsonObject { ["quantas"] = quais.Count, ["quais"] = new JsonArray([.. quais.Take(MaximoDeLinhas).Select(n => (JsonNode)n)]) };
        }
    }
}

/// <summary>What is waiting in the kitchen and at the bar. The notes of the items and the name of the comanda stay out.</summary>
internal sealed class ConsultarCozinha(PecasDaConsulta pecas, FilaDePreparo fila) : ConsultaDaCasa(pecas)
{
    public override string Nome => "consultar_cozinha";

    public override IReadOnlyList<string> Permissoes { get; } = [CozinhaPermissions.VerFila];

    public override CategoriaDeDados Categoria => CategoriasDeDados.Cozinha;

    public override IReadOnlyList<string> Rotas { get; } = ["/cozinha/fila"];

    public override string Caminho => "/gestao/cozinha";

    protected override string Descricao => "A fila da cozinha e do bar agora: quantos pedidos esperam em cada praça, os atrasados e os que esperam há mais tempo.";

    protected override async Task<JsonObject?> ConsultarAsync(IRequestContext request, PedidoDaConsulta pedido, CancellationToken cancellationToken)
    {
        var atual = await fila.LerAsync(request, null, cancellationToken);
        var pracas = atual.Pracas.ToDictionary(p => p.Id, p => p.Nome);
        var pendentes = atual.Pedidos
            .Select(p => (Pedido: p, Itens: p.Itens.Where(i => i.Etapa is EtapaDoItem.Novo or EtapaDoItem.EmPreparo).ToList(), Espera: atual.Agora - p.EnviadoEm))
            .Where(p => p.Itens.Count > 0)
            .OrderByDescending(p => p.Espera)
            .ToList();
        var atrasados = pendentes.Count(p => p.Espera > TimeSpan.FromMinutes(atual.TempoAlvoMinutos));
        return new JsonObject
        {
            ["pedidosEsperando"] = pendentes.Count,
            ["atrasados"] = atrasados,
            ["tempoAlvo"] = $"{atual.TempoAlvoMinutos} min",
            ["itensProntosParaEntregar"] = atual.Pedidos.SelectMany(p => p.Itens).Where(i => i.Etapa == EtapaDoItem.Pronto).Sum(i => i.Quantidade),
            ["porPraca"] = new JsonArray([.. pendentes.GroupBy(p => Praca(p.Pedido)).Select(g => new JsonObject { ["praca"] = g.Key, ["pedidosEsperando"] = g.Count() })]),
            ["esperandoHaMaisTempo"] = new JsonArray([.. pendentes.Take(MaximoDeLinhas).Select(p => new JsonObject
            {
                ["comanda"] = atual.Comandas[p.Pedido.ComandaId].Numero,
                ["mesa"] = atual.Comandas[p.Pedido.ComandaId].MesaIdentificacao,
                ["praca"] = Praca(p.Pedido),
                ["esperando"] = EmTexto.Duracao(p.Espera),
                ["itens"] = new JsonArray([.. p.Itens.Take(MaximoDeLinhas).Select(i => (JsonNode)$"{i.Quantidade}x {i.ProdutoNome}")]),
            })]),
            ["aviso"] = atual.UsaFila ? (atual.TemMais ? "Há mais pedidos do que estes números contam." : null) : "Esta unidade não usa a fila de preparo.",
        };

        string? Praca(PedidoNaFila p) => p.PracaId is { } id ? pracas.GetValueOrDefault(id) : null;
    }
}

internal sealed class ConsultarEstoqueBaixo(PecasDaConsulta pecas, GestaoDeAlertas alertas) : ConsultaDaCasa(pecas)
{
    public override string Nome => "consultar_estoque_baixo";

    public override IReadOnlyList<string> Permissoes { get; } = [AlertaPermissions.Receber];

    public override CategoriaDeDados Categoria => CategoriasDeDados.Estoque;

    public override IReadOnlyList<string> Rotas { get; } = ["/estoque/alertas"];

    public override string Caminho => "/gestao/estoque";

    protected override string Descricao => "O que está acabando: os insumos que chegaram ao limite de alerta, com quanto resta.";

    protected override async Task<JsonObject?> ConsultarAsync(IRequestContext request, PedidoDaConsulta pedido, CancellationToken cancellationToken)
    {
        var avisos = await alertas.AvisosAsync(request, cancellationToken);
        return new JsonObject
        {
            ["insumosAcabando"] = avisos.Count,
            ["insumos"] = new JsonArray([.. avisos.OrderBy(a => a.Limite == 0 ? 0 : a.Disponivel / a.Limite).Take(MaximoDeLinhas).Select(a => new JsonObject
            {
                ["insumo"] = a.Nome,
                ["resta"] = EmTexto.Quantidade(a.Disponivel, a.UnidadeBase),
                ["limiteDoAlerta"] = EmTexto.Quantidade(a.Limite, a.UnidadeBase),
            })]),
            ["aviso"] = avisos.Count > MaximoDeLinhas ? $"A lista traz os {MaximoDeLinhas} mais críticos; os outros estão na tela." : "Só entram insumos com alerta de estoque definido.",
        };
    }
}

/// <summary>Values only go to who may see prices, like on the screen. Reasons and notes stay out.</summary>
internal sealed class ConsultarCompras(PecasDaConsulta pecas, GestaoDeCompras compras) : ConsultaDaCasa(pecas)
{
    public override string Nome => "consultar_compras";

    public override IReadOnlyList<string> Permissoes { get; } = [ComprasPermissions.VerFornecedores];

    public override CategoriaDeDados Categoria => CategoriasDeDados.Estoque;

    public override IReadOnlyList<string> Rotas { get; } = ["/compras"];

    public override string Caminho => "/gestao/compras";

    protected override string Descricao => "As compras mais recentes da unidade: o que ainda falta chegar primeiro, depois as outras, com fornecedor, itens e situação, e em que pé está cada pedido ao fornecedor (rascunho por enviar, enviado ou confirmado).";

    protected override async Task<JsonObject?> ConsultarAsync(IRequestContext request, PedidoDaConsulta pedido, CancellationToken cancellationToken)
    {
        var lista = await compras.ListarAsync(request, null, null, cancellationToken);
        var faltam = lista.Itens.Count(Falta);
        return new JsonObject
        {
            ["faltaChegar"] = faltam,
            ["pedidosPorEnviar"] = lista.Itens.Count(c => c.Situacao == Compra.Rascunho),
            ["compras"] = new JsonArray([.. lista.Itens.OrderByDescending(Falta).ThenByDescending(c => c.Numero).Take(MaximoDeLinhas).Select(c => new JsonObject
            {
                ["numero"] = c.Numero,
                ["fornecedor"] = lista.Fornecedores.GetValueOrDefault(c.FornecedorId),
                ["situacao"] = c.Situacao,
                ["pedidoAoFornecedor"] = c.Pedido,
                ["registradaEm"] = EmTexto.Dia(c.CriadaEm),
                ["previstaPara"] = Falta(c) && c.PrevistoPara is { } p ? EmTexto.Dia(p) : null,
                ["recebidaEm"] = c.RecebidaEm is { } r ? EmTexto.Dia(r) : null,
                ["itens"] = new JsonArray([.. c.Itens.Take(MaximoDeLinhas).Select(i => (JsonNode?)lista.Insumos.GetValueOrDefault(i.InsumoId)?.Nome).OfType<JsonNode>()]),
                ["total"] = lista.VePrecos ? EmTexto.Dinheiro(c.TotalCentavos) : null,
            })]),
            ["aviso"] = lista.Proxima is not null ? $"Estes números olham só as {GestaoDeCompras.PorPagina} compras mais recentes." : null,
        };

        static bool Falta(CompraRegistrada c) => c.Situacao is Compra.Aguardando or Compra.Parcial;
    }
}

/// <summary>The shifts the person may see. While they close their own shift blind, the money received stays hidden here as on the screen. Nobody is named.</summary>
internal sealed class ConsultarCaixa(PecasDaConsulta pecas, GestaoDoCaixa caixa, IPermissaoDoAssistente permissoes) : ConsultaDaCasa(pecas)
{
    public override string Nome => "consultar_caixa";

    public override IReadOnlyList<string> Permissoes { get; } = [CaixaPermissions.Ver];

    public override CategoriaDeDados Categoria => CategoriasDeDados.Caixa;

    public override IReadOnlyList<string> Rotas { get; } = ["/caixa/turnos"];

    public override string Caminho => "/salao/caixa";

    protected override string Descricao => "A situação do caixa: os turnos abertos agora e os últimos fechados, com fundo, dinheiro recebido, contado e diferença.";

    protected override async Task<JsonObject?> ConsultarAsync(IRequestContext request, PedidoDaConsulta pedido, CancellationToken cancellationToken)
    {
        const int Fechados = 5;
        var turnos = await caixa.ListarAsync(request, cancellationToken);
        var abertos = turnos.Where(t => t.FechadoEm is null).ToList();
        var agora = Pecas.Agora;
        return new JsonObject
        {
            ["quais"] = await permissoes.PodeAsync(request, CaixaPermissions.VerTodos, cancellationToken) ? "todos os da unidade" : "só os desta pessoa",
            ["caixasAbertos"] = abertos.Count,
            ["abertos"] = new JsonArray([.. abertos.Take(MaximoDeLinhas).Select(t => new JsonObject
            {
                ["destaPessoa"] = t.OperadorId == request.UserId,
                ["abertoHa"] = EmTexto.Duracao(agora - t.AbertoEm),
                ["fundo"] = EmTexto.Dinheiro(t.FundoCentavos),
                ["recebidoEmDinheiro"] = t.EsperadoOculto ? "escondido até a contagem" : EmTexto.Dinheiro(t.RecebidoDinheiroCentavos),
            })]),
            ["ultimosFechados"] = new JsonArray([.. turnos.Where(t => t.FechadoEm is not null).OrderByDescending(t => t.FechadoEm).Take(Fechados).Select(t => new JsonObject
            {
                ["destaPessoa"] = t.OperadorId == request.UserId,
                ["fechadoHa"] = EmTexto.Duracao(agora - t.FechadoEm!.Value),
                ["esperado"] = EmTexto.Dinheiro(t.EsperadoCentavos),
                ["contado"] = EmTexto.Dinheiro(t.ContadoCentavos),
                ["diferenca"] = EmTexto.Dinheiro(t.DiferencaCentavos),
                ["conferencia"] = t.Situacao switch { SituacaoDaConferencia.Pendente => "esperando aprovação", SituacaoDaConferencia.Aprovada => "diferença aprovada", _ => "concluída" },
            })]),
        };
    }
}
