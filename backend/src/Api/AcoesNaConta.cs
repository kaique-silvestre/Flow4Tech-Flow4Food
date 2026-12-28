using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Flow4Tech.Assistente.Application;
using Flow4Tech.Assistente.Domain;
using Flow4Tech.Comandas.Application;
using Flow4Tech.Comandas.Domain;
using Flow4Tech.Cozinha.Application;
using Flow4Tech.Cozinha.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Authorization;
using Flow4Tech.Permissoes.Application;
using Flow4Tech.Permissoes.Domain;

namespace Flow4Tech.Api;

/// <summary>What this person may give as a discount in the active unit, in words. Only to explain: the engine decides, with the numbers of the comanda.</summary>
internal sealed class LimiteDeDesconto(IPolicySource politicas, IPerfisDoUsuario perfis)
{
    /// <summary>Null when they may not give any.</summary>
    public async Task<string?> EmPalavrasAsync(IRequestContext request, CancellationToken cancellationToken)
    {
        var organizacao = request.Organization;
        var pessoa = new Subject(request.UserId, await perfis.ListarAsync(organizacao, request.UserId, cancellationToken));
        var regras = PolicyEvaluator.AllowingRules(await politicas.ObterAsync(organizacao.OrganizationId, cancellationToken), pessoa, ComandaPermissions.Desconto, new Scope(organizacao.OrganizationId, organizacao.UnitId));
        return regras.Count == 0 ? null : string.Join("; ou ", regras.Select(EmPalavras).Distinct());
    }

    private static string EmPalavras(Rule regra)
    {
        string?[] partes =
        [
            regra.MaxPercent is { } percentual ? $"até {EmTexto.PorCento(percentual)} de desconto na comanda, somando os que ela já tem" : null,
            regra.MaxValueCents is { } valor ? $"até {EmTexto.Dinheiro(valor)} de desconto na comanda, somando os que ela já tem" : null,
            regra.DailyCapCents is { } dia ? $"até {EmTexto.Dinheiro(dia)} no dia, somando o que já deu hoje" : null,
        ];
        var ditas = partes.OfType<string>().ToList();
        return ditas.Count == 0 ? "sem limite" : string.Join(", ", ditas);
    }
}

/// <summary>How far the kitchen or the bar is with an item: what the person should know before cancelling it.</summary>
internal sealed class PreparoDoItem(ResumoDaCozinha cozinha, IPermissaoDaCozinha permissao)
{
    /// <summary><c>Comecou</c>: somebody already worked on it. <c>Aviso</c>: null when it never went to a station.</summary>
    public async Task<(bool Comecou, string? Aviso)> VerAsync(IRequestContext request, Guid itemId, CancellationToken cancellationToken)
    {
        if ((await cozinha.LerAsync(request, cancellationToken)).Comandas.SelectMany(c => c.Itens).FirstOrDefault(i => i.ItemId == itemId) is not { } item)
        {
            return (false, null);
        }

        // Whoever launches knows that it went there; how far it is, only who may see the queue.
        var etapa = await permissao.PodeAsync(request, CozinhaPermissions.VerFila, cancellationToken) ? item.Etapa : EtapaDoItem.Novo;
        return (item.Etapa != EtapaDoItem.Novo, etapa switch
        {
            EtapaDoItem.EmPreparo => "Este item já está em preparo na cozinha ou no bar.",
            EtapaDoItem.Pronto => "Este item já está pronto na cozinha ou no bar.",
            EtapaDoItem.Entregue => "Este item já foi entregue.",
            EtapaDoItem.Recusado => "A cozinha ou o bar já recusou este item.",
            _ => "Este item já foi enviado para a cozinha ou o bar.",
        });
    }
}

/// <summary>An action on what is already on the bill of an open comanda (F4-0377).</summary>
internal abstract class AcaoNaConta(PecasDaAcao pecas, GestaoDeComandas comandas, GestaoDeRodadas rodadas, GestaoDoRecebimento recebimento) : AcaoEmComanda(pecas, comandas)
{
    /// <summary>Stands for the reason in a rehearsal, so a refusal is told before asking for one. Never kept: a rehearsal is always undone, and there is no card without the real one.</summary>
    protected const string MotivoDoEnsaio = "a perguntar";

    protected const string FaltaMotivo = "Falta o motivo. Pergunte à pessoa e chame de novo com ele.";

    protected const string JaRecebido = "Parte desta conta já foi paga, e ela ficaria menor do que o valor recebido. Antes é preciso estornar o pagamento, o que a própria pessoa faz na tela da comanda.";

    /// <summary>How to say which comanda, for the schema of every action here.</summary>
    protected const string CamposDaComanda = """
            "comanda": { "type": "integer", "description": "O número da comanda. Diga a comanda de um jeito só: número, mesa ou nome." },
            "mesa": { "type": "string", "description": "A mesa, como a pessoa disse." },
            "nome": { "type": "string", "description": "O nome da comanda, como a pessoa disse." },
        """;

    protected const string CamposDoItem = """
            "linha": { "type": "integer", "description": "O número da linha, quando esta ferramenta deu as opções e a pessoa escolheu uma." },
            "ultimo": { "type": "boolean", "description": "true só se a pessoa disse que é o último: vale o lançado por último." },
        """;

    protected async Task<(ComandaAchada? Comanda, ResultadoDaFerramenta? Duvida)> ComandaAsync(IRequestContext request, int? numero, string? mesaDita, string? nome, CancellationToken cancellationToken)
    {
        if (new object?[] { numero, mesaDita, nome }.Count(d => d is not null) != 1)
        {
            return (null, Falta("Diga a comanda de um jeito só: número, mesa ou nome. Se a pessoa não disse qual é, pergunte."));
        }

        var mesas = await Pecas.MesasAsync(request, cancellationToken);
        MesaNoMapa? mesa = null;
        if (mesaDita is not null)
        {
            var achadas = Achar(mesas, mesaDita);
            if (achadas.Count != 1)
            {
                return (null, QualMesa(mesas, achadas));
            }

            mesa = achadas[0];
        }

        const string SePaga = " Se ela já foi paga e fechada, não dá mais para mudar a conta dela.";
        return await AbertasAsync(request, mesa, numero, nome, cancellationToken) switch
        {
            [] => (null, NenhumaAberta(mesa, "Essa mesa não tem comanda aberta." + SePaga, "Não há comanda aberta assim entre as que esta pessoa pode ver." + SePaga)),
            [var so] => (Achada(so, mesas), null),
            var varias => (null, QualComanda(varias, mesas)),
        };
    }

    /// <summary>The line of the bill the person means, or the lines to choose from. They are numbered in the order they were launched, cancelled ones included, so a number keeps meaning the same line.</summary>
    protected async Task<(ItemDaComanda? Item, ResultadoDaFerramenta? Duvida)> ItemAsync(IRequestContext request, Guid comandaId, string? dito, int? linha, bool ultimo, CancellationToken cancellationToken)
    {
        var todas = (await rodadas.ItensAsync(request, comandaId, cancellationToken) ?? []).Select((item, n) => (Item: item, Linha: n + 1)).ToList();
        var ditas = (dito is null ? todas : Mais(todas, l => l.Item.ProdutoNome, dito)).Where(l => linha is null || l.Linha == linha).ToList();
        var vivas = ditas.Where(l => l.Item.Estado == EstadoDoItem.Lancado).ToList();
        if (ditas.Count > 0 && vivas.Count == 0)
        {
            return (null, Falta("Esse item já foi cancelado nesta comanda."));
        }

        // Two lines launched together are both the last: still a choice for the person.
        var certas = ultimo && vivas.Count > 0 ? vivas.Where(l => l.Item.RodadaId == vivas[^1].Item.RodadaId).ToList() : vivas;
        if (certas is [var so])
        {
            return (so.Item, null);
        }

        var opcoes = certas.Count > 0 ? certas : todas.Where(l => l.Item.Estado == EstadoDoItem.Lancado).ToList();
        return (null, opcoes.Count == 0
            ? Falta("Esta comanda não tem nenhum item.")
            : Escolher(
                certas.Count > 0 ? "Há mais de uma linha assim. Pergunte qual. A de número maior foi lançada por último." : "Não há esse item nesta comanda. Pergunte se é um destes.",
                [.. opcoes.TakeLast(MaximoDeOpcoes).Select(l => (JsonNode)new JsonObject { ["linha"] = l.Linha, ["item"] = Nome(l.Item), ["valor"] = EmTexto.Dinheiro(l.Item.TotalCentavos) })]));

        static string Nome(ItemDaComanda i) => i.Opcoes.Count == 0 ? $"{i.Quantidade}x {i.ProdutoNome}" : $"{i.Quantidade}x {i.ProdutoNome} ({string.Join(", ", i.Opcoes.Select(o => o.Nome))})";
    }

    /// <summary>Does it for real and undoes it: what it answered and the bill before and after.</summary>
    protected Task<(T Feito, long? Antes, long? Depois)> EnsaiarNaContaAsync<T>(IRequestContext request, Guid comandaId, Func<CancellationToken, Task<T>> acao, CancellationToken cancellationToken) =>
        Pecas.EnsaiarAsync(
            request,
            async ct =>
            {
                var antes = await TotalAsync(request, comandaId, ct);
                var feito = await acao(ct);
                return (feito, antes, await TotalAsync(request, comandaId, ct));
            },
            cancellationToken);

    private async Task<long?> TotalAsync(IRequestContext request, Guid comandaId, CancellationToken cancellationToken) => (await recebimento.ContaAsync(request, comandaId, cancellationToken)).Conta?.TotalCentavos;
}

internal sealed record DescontoPedido(int? Comanda = null, string? Mesa = null, string? Nome = null, decimal? Percentual = null, decimal? Valor = null, string? Item = null, int? Linha = null, bool Ultimo = false, string? Motivo = null);

internal sealed record DadosDoDesconto(Guid? ItemId, decimal? Percentual, long? ValorCentavos, string Motivo);

internal sealed class DarDescontoPeloAssistente(PecasDaAcao pecas, GestaoDeComandas comandas, GestaoDeRodadas rodadas, GestaoDoRecebimento recebimento, GestaoDeDescontos descontos, LimiteDeDesconto limite)
    : AcaoNaConta(pecas, comandas, rodadas, recebimento)
{
    /// <summary>Far above any bill; keeps the cents within their type.</summary>
    private const decimal ValorMaximo = 1_000_000m;

    public override string Nome => "dar_desconto";

    /// <summary>As on the route: the discount itself has a limit, and the service asks the engine with the numbers of the comanda.</summary>
    public override IReadOnlyList<string> Permissoes { get; } = [ComandaPermissions.Ver];

    public override IReadOnlyList<string> Rotas { get; } = ["POST /comandas/{comandaId:guid}/descontos", "GET /comandas/{comandaId:guid}/itens", "GET /comandas/{comandaId:guid}/conta"];

    protected override string Descricao =>
        "Prepara um desconto em uma comanda aberta, ou em um item dela, e mostra um cartão com a conta antes e depois para a pessoa confirmar. Não grava nada. Diga percentual ou valor, nunca os dois. Sem item, o desconto é na comanda inteira.";

    protected override string Esquema => $$"""
        {
          "type": "object",
          "properties": {
        {{CamposDaComanda}}
            "percentual": { "type": "number", "description": "A porcentagem, como a pessoa disse: 10 para 10%." },
            "valor": { "type": "number", "description": "O valor do desconto em reais, só se a pessoa disse um valor: 15.5 para R$ 15,50." },
            "item": { "type": "string", "description": "O produto que ganha o desconto, no singular, só se a pessoa pediu desconto em um item." },
        {{CamposDoItem}}
            "motivo": { "type": "string", "description": "O motivo que a pessoa deu, como: cliente frequente, reclamação do cliente, erro de atendimento, aniversário, decisão da gerência. Deixe de fora se ela não disse." }
          },
          "additionalProperties": false
        }
        """;

    /// <summary>Who may give none does not have it.</summary>
    public override async Task<FerramentaOferecida?> DescreverAsync(IRequestContext request, CancellationToken cancellationToken) =>
        await limite.EmPalavrasAsync(request, cancellationToken) is null ? null : await base.DescreverAsync(request, cancellationToken);

    public override async Task<ResultadoDaFerramenta> ProporAsync(IRequestContext request, JsonElement entrada, IReadOnlyList<Proposta> daConversa, CancellationToken cancellationToken)
    {
        if (Ler<DescontoPedido>(entrada) is not { } pedido || pedido.Percentual is null == pedido.Valor is null)
        {
            return new ResultadoDaFerramenta(PedidoInvalido + " Diga o percentual ou o valor, um só.", Permitida: false);
        }

        if (pedido.Percentual is { } p ? !RegrasDeDesconto.PercentualValido(p) : pedido.Valor is not (> 0m and <= ValorMaximo) || decimal.Round(pedido.Valor.Value, 2) != pedido.Valor)
        {
            return Falta("O percentual vai até 100, e o valor é em reais, maior que zero; os dois com até duas casas.");
        }

        var (comanda, qual) = await ComandaAsync(request, pedido.Comanda, Dito(pedido.Mesa), Dito(pedido.Nome), cancellationToken);
        if (comanda is null)
        {
            return qual!;
        }

        ItemDaComanda? item = null;
        if (Dito(pedido.Item) is not null || pedido.Linha is not null || pedido.Ultimo)
        {
            (item, var duvida) = await ItemAsync(request, comanda.Id, Dito(pedido.Item), pedido.Linha, pedido.Ultimo, cancellationToken);
            if (item is null)
            {
                return duvida!;
            }
        }

        var motivo = Dito(pedido.Motivo);
        var dados = new DadosDoDesconto(item?.Id, pedido.Percentual, (long?)(pedido.Valor * 100m), motivo ?? MotivoDoEnsaio);
        ResultadoDeDescontoDaComanda feito;
        long? antes, depois;
        try
        {
            (feito, antes, depois) = await EnsaiarNaContaAsync(request, comanda.Id, ct => AplicarAsync(request, comanda.Id, comanda.Versao, dados, ct), cancellationToken);
        }
        catch (DecisaoDeDescontoNegadaException)
        {
            await descontos.RegistrarNegacaoAsync(request, comanda.Id, cancellationToken);
            return Falta(await limite.EmPalavrasAsync(request, cancellationToken) is { } ate ? $"Esse desconto passa do limite desta pessoa. O limite dela é: {ate}." : "Esta pessoa não pode dar desconto.");
        }

        switch (feito.Resultado)
        {
            case ResultadoDoDesconto.Ok:
                break;
            case ResultadoDoDesconto.Invalido:
                return Falta($"O motivo precisa ter até {RegrasDeRodada.TextoMaximo} letras, em uma linha só.");
            case ResultadoDoDesconto.DescontoExcede:
                return Falta("O desconto é maior do que o que há para cobrar, ou não há nada para cobrar ali.");
            case ResultadoDoDesconto.ValorJaRecebido:
                return Falta(JaRecebido);
            default:
                return Recusado(RecusaDaProposta.Mudou);
        }

        if (motivo is null)
        {
            return Falta(FaltaMotivo);
        }

        var tira = -feito.Desconto!.AplicadoCentavos;
        var titulo = dados.Percentual is { } porCento ? $"Desconto de {EmTexto.PorCento(porCento)}" : "Desconto";
        var cartao = new CartaoDaAcao(
            "Dar desconto",
            comanda.Qual,
            [new ItemDoCartao(null, item is null ? titulo : $"{titulo} em {item.Quantidade}x {item.ProdutoNome}", null, tira)],
            tira,
            antes,
            depois,
            comanda.ContaPedida ? [AvisoDeContaPedida] : [],
            motivo);
        return Cartao(new PropostaNova(EntityId.New().Value, Nome, comanda.Id, comanda.Versao, null, JsonSerializer.SerializeToNode(dados, JsonSerializerOptions.Web)!.AsObject(), cartao));
    }

    public override async Task<string?> ConfirmarAsync(IRequestContext request, Proposta proposta, CancellationToken cancellationToken)
    {
        try
        {
            var dados = proposta.Dados.Deserialize<DadosDoDesconto>(JsonSerializerOptions.Web)!;
            return (await AplicarAsync(request, proposta.ComandaId, proposta.Versao!.Value, dados, cancellationToken)).Resultado == ResultadoDoDesconto.Ok ? null : RecusaDaProposta.Mudou;
        }
        catch (DecisaoDeDescontoNegadaException)
        {
            return RecusaDaProposta.AcimaDoLimite;
        }
    }

    /// <summary>The same record the screen leaves of a discount that was refused.</summary>
    public override Task DepoisDaRecusaAsync(IRequestContext request, Proposta proposta, string recusa, CancellationToken cancellationToken) =>
        recusa == RecusaDaProposta.AcimaDoLimite ? descontos.RegistrarNegacaoAsync(request, proposta.ComandaId, cancellationToken) : Task.CompletedTask;

    private Task<ResultadoDeDescontoDaComanda> AplicarAsync(IRequestContext request, Guid comandaId, int versao, DadosDoDesconto dados, CancellationToken cancellationToken) =>
        descontos.AplicarNaUnidadeAsync(request, comandaId, versao, dados.ItemId, dados.Percentual, dados.ValorCentavos, dados.Motivo, cancellationToken);
}

internal sealed record CancelamentoPedido(
    int? Comanda = null,
    string? Mesa = null,
    string? Nome = null,
    string? Item = null,
    int? Linha = null,
    bool Ultimo = false,
    int? Quantidade = null,
    string? Motivo = null,
    [property: JsonPropertyName("motivo_texto")] string? MotivoTexto = null);

/// <summary>What the card of a cancellation keeps. <c>Comecou</c>: whether the kitchen or the bar had already worked on it then.</summary>
internal sealed record DadosDoCancelamento(Guid ItemId, string Motivo, string? Texto, bool Comecou);

internal sealed class CancelarItemPeloAssistente(PecasDaAcao pecas, GestaoDeComandas comandas, GestaoDeRodadas rodadas, GestaoDoRecebimento recebimento, PreparoDoItem preparo)
    : AcaoNaConta(pecas, comandas, rodadas, recebimento)
{
    private readonly GestaoDeRodadas _rodadas = rodadas;

    public override string Nome => "cancelar_item";

    public override IReadOnlyList<string> Permissoes { get; } = [ComandaPermissions.CancelarItem, ComandaPermissions.Ver];

    public override IReadOnlyList<string> Rotas { get; } = ["POST /comandas/{comandaId:guid}/itens/{itemId:guid}/cancelar", "GET /comandas/{comandaId:guid}/itens", "GET /comandas/{comandaId:guid}/conta"];

    protected override string Descricao =>
        "Prepara o cancelamento de um item já lançado em uma comanda aberta e mostra um cartão com a conta antes e depois para a pessoa confirmar. Não grava nada. Cancela uma linha inteira da comanda; use uma vez para cada linha.";

    protected override string Esquema => $$"""
        {
          "type": "object",
          "properties": {
        {{CamposDaComanda}}
            "item": { "type": "string", "description": "O produto a cancelar, no singular." },
        {{CamposDoItem}}
            "quantidade": { "type": "integer", "description": "Quantas unidades a pessoa quer cancelar, só se ela disse: \"a última caipirinha\" é 1, \"as caipirinhas\" não diz." },
            "motivo": { "type": "string", "enum": ["cliente-desistiu", "erro-de-lancamento", "item-indisponivel", "outro"], "description": "O motivo que a pessoa deu. Deixe de fora se ela não disse." },
            "motivo_texto": { "type": "string", "description": "O motivo nas palavras da pessoa, só com outro." }
          },
          "additionalProperties": false
        }
        """;

    public override async Task<ResultadoDaFerramenta> ProporAsync(IRequestContext request, JsonElement entrada, IReadOnlyList<Proposta> daConversa, CancellationToken cancellationToken)
    {
        if (Ler<CancelamentoPedido>(entrada) is not { } pedido)
        {
            return Invalido();
        }

        var dito = Dito(pedido.Item);
        if (dito is null && pedido.Linha is null && !pedido.Ultimo)
        {
            return Falta("Falta o item. Pergunte qual cancelar.");
        }

        var (comanda, qual) = await ComandaAsync(request, pedido.Comanda, Dito(pedido.Mesa), Dito(pedido.Nome), cancellationToken);
        if (comanda is null)
        {
            return qual!;
        }

        var (item, duvida) = await ItemAsync(request, comanda.Id, dito, pedido.Linha, pedido.Ultimo, cancellationToken);
        if (item is null)
        {
            return duvida!;
        }

        if (pedido.Quantidade is { } quantas && quantas != item.Quantidade)
        {
            return Falta($"Essa linha tem {item.Quantidade}x {item.ProdutoNome}, e por aqui ela só é cancelada inteira. Para tirar uma parte, a própria pessoa muda a quantidade na tela da comanda. Pergunte se ela quer cancelar a linha inteira.");
        }

        var (codigo, texto) = (Dito(pedido.Motivo), Dito(pedido.MotivoTexto));
        var motivo = RegrasDeRodada.MotivoDeItem(codigo, texto);
        var (comecou, aviso) = await preparo.VerAsync(request, item.Id, cancellationToken);
        var dados = motivo is null ? new DadosDoCancelamento(item.Id, RegrasDeRodada.Outro, MotivoDoEnsaio, comecou) : new DadosDoCancelamento(item.Id, codigo!, texto, comecou);
        var (feito, antes, depois) = await EnsaiarNaContaAsync(request, comanda.Id, ct => CancelarAsync(request, comanda.Id, comanda.Versao, dados, ct), cancellationToken);
        if (feito.Resultado != ResultadoDeRodada.Ok)
        {
            return feito.Resultado == ResultadoDeRodada.ValorJaRecebido ? Falta(JaRecebido) : Recusado(RecusaDaProposta.Mudou);
        }

        if (motivo is null)
        {
            return Falta(FaltaMotivo);
        }

        // What the bill really loses, once discounts and promotions of the line go with it, is in the bill before and after.
        var detalhe = string.Join(" · ", item.Opcoes.Select(o => o.Nome).Append(item.Observacao).OfType<string>());
        string?[] avisos = [aviso, item.Quantidade > 1 && pedido.Quantidade is null ? $"As {item.Quantidade} unidades desta linha são canceladas." : null, comanda.ContaPedida ? AvisoDeContaPedida : null];
        var cartao = new CartaoDaAcao(
            "Cancelar item",
            comanda.Qual,
            [new ItemDoCartao(item.Quantidade, item.ProdutoNome, detalhe.Length > 0 ? detalhe : null, item.PromocaoCentavos - item.TotalCentavos)],
            item.PromocaoCentavos - item.TotalCentavos,
            antes,
            depois,
            [.. avisos.OfType<string>()],
            motivo);
        return Cartao(new PropostaNova(EntityId.New().Value, Nome, comanda.Id, comanda.Versao, null, JsonSerializer.SerializeToNode(dados, JsonSerializerOptions.Web)!.AsObject(), cartao));
    }

    public override async Task<string?> ConfirmarAsync(IRequestContext request, Proposta proposta, CancellationToken cancellationToken)
    {
        var dados = proposta.Dados.Deserialize<DadosDoCancelamento>(JsonSerializerOptions.Web)!;

        // The preparation began since: the card did not say so, and what is thrown away is another thing.
        if (!dados.Comecou && (await preparo.VerAsync(request, dados.ItemId, cancellationToken)).Comecou)
        {
            return RecusaDaProposta.Mudou;
        }

        return (await CancelarAsync(request, proposta.ComandaId, proposta.Versao!.Value, dados, cancellationToken)).Resultado == ResultadoDeRodada.Ok ? null : RecusaDaProposta.Mudou;
    }

    private Task<ResultadoDeEscrita> CancelarAsync(IRequestContext request, Guid comandaId, int versao, DadosDoCancelamento dados, CancellationToken cancellationToken) =>
        _rodadas.CancelarItemAsync(request, comandaId, dados.ItemId, versao, dados.Motivo, dados.Texto, cancellationToken);
}
