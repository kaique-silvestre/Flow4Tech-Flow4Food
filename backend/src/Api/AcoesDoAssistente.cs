using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Flow4Tech.Assistente.Application;
using Flow4Tech.Assistente.Domain;
using Flow4Tech.Cardapio.Application;
using Flow4Tech.Cardapio.Domain;
using Flow4Tech.Comandas.Application;
using Flow4Tech.Comandas.Domain;
using Flow4Tech.Kernel;

namespace Flow4Tech.Api;

internal static class AcoesDoAssistente
{
    /// <summary>What the assistant may prepare for the person to confirm. A new one is a class here and a line in this list; the architecture test checks what it declares.</summary>
    public static IServiceCollection AddAcoesDoAssistente(this IServiceCollection services)
    {
        services.AddSingleton<PecasDaAcao>();
        services.AddSingleton<AbrirComandaPeloAssistente>();
        services.AddSingleton<IFerramentaDoAssistente>(p => p.GetRequiredService<AbrirComandaPeloAssistente>());
        services.AddSingleton<IFerramentaDoAssistente, LancarItensPeloAssistente>();
        services.AddSingleton<LimiteDeDesconto>();
        services.AddSingleton<PreparoDoItem>();
        services.AddSingleton<IFerramentaDoAssistente, DarDescontoPeloAssistente>();
        services.AddSingleton<IFerramentaDoAssistente, CancelarItemPeloAssistente>();
        return services;
    }
}

/// <summary>What every action needs besides the service that does it.</summary>
internal sealed class PecasDaAcao(IUnitOfWork unitOfWork, ITelasDaPessoa telas, ConsultaDoMapaDeMesas mapa, IClock clock)
{
    public DateTimeOffset Agora => clock.UtcNow;

    /// <summary>Runs the real thing and undoes all of it: the card shows what will happen by the rules of the screen, with nothing repeated here and nothing kept.</summary>
    public async Task<T> EnsaiarAsync<T>(IRequestContext request, Func<CancellationToken, Task<T>> acao, CancellationToken cancellationToken)
    {
        var (terminou, resultado) = (false, default(T));
        try
        {
            await unitOfWork.ExecuteAsync<T>(
                request,
                async ct =>
                {
                    resultado = await acao(ct);
                    terminou = true;
                    throw new AcaoDesfeitaException();
                },
                cancellationToken);
        }
        catch (AcaoDesfeitaException) when (terminou)
        {
            // Always: a rehearsal never commits.
        }

        return resultado!;
    }

    /// <summary>The tables of the unit, or none when it does not use them or this person may not see them.</summary>
    public async Task<IReadOnlyList<MesaNoMapa>> MesasAsync(IRequestContext request, CancellationToken cancellationToken)
    {
        if ((await telas.ListarAsync(request, cancellationToken)).All(t => t.Caminho != "/salao/mesas"))
        {
            return [];
        }

        var atual = await mapa.ConsultarAsync(request, cancellationToken);
        return [.. atual.Areas.SelectMany(a => a.Mesas), .. atual.SemArea];
    }
}

/// <summary>
/// An action of the assistant (F4-0376). It names the route that does the same for the person: its permission and area are the action's, and an architecture test compares them. Whatever the model wrote is resolved and checked
/// here; in doubt it answers with the choices and no card. What goes back to the model never has the name of a comanda nor an identifier.
/// </summary>
internal abstract class AcaoNaCasa(PecasDaAcao pecas) : IAcaoDoAssistente
{
    /// <summary>As many choices as a person can go through in a chat.</summary>
    protected const int MaximoDeOpcoes = 10;

    protected const string PedidoInvalido = "Pedido inválido. Use só os campos descritos.";

    private const string CartaoPronto =
        "O cartão já está na resposta, com os botões Confirmar e Cancelar. Nada foi gravado: só o toque da pessoa grava. Diga em uma frase que é só conferir e confirmar.";

    /// <summary>Nothing beyond the declared fields is accepted: what the model wrote is not trusted.</summary>
    private static readonly JsonSerializerOptions Estrito = new(JsonSerializerOptions.Web) { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, NumberHandling = JsonNumberHandling.Strict, PropertyNameCaseInsensitive = false };

    public abstract string Nome { get; }

    public abstract IReadOnlyList<string> Permissoes { get; }

    /// <summary>The routes that do or show the same, as <c>VERB pattern</c>.</summary>
    public abstract IReadOnlyList<string> Rotas { get; }

    public IReadOnlyList<string> Areas => [.. Rotas.Select(r => r.Split(' ', 2)).Select(r => FuncionalidadesDasRotas.De(r[0], r[1])).OfType<string>().Distinct()];

    /// <summary>To prepare an action the AI learns which comandas are open and what the menu sells.</summary>
    public CategoriaDeDados Categoria => CategoriasDeDados.Vendas;

    protected abstract string Descricao { get; }

    protected abstract string Esquema { get; }

    protected PecasDaAcao Pecas => pecas;

    public virtual Task<FerramentaOferecida?> DescreverAsync(IRequestContext request, CancellationToken cancellationToken)
    {
        using var esquema = JsonDocument.Parse(Esquema);
        return Task.FromResult<FerramentaOferecida?>(new FerramentaOferecida(Nome, Descricao, esquema.RootElement.Clone()));
    }

    public Task<ResultadoDaFerramenta> ExecutarAsync(IRequestContext request, JsonElement entrada, CancellationToken cancellationToken) => ProporAsync(request, entrada, [], cancellationToken);

    public abstract Task<ResultadoDaFerramenta> ProporAsync(IRequestContext request, JsonElement entrada, IReadOnlyList<Proposta> daConversa, CancellationToken cancellationToken);

    public virtual Task DepoisDaRecusaAsync(IRequestContext request, Proposta proposta, string recusa, CancellationToken cancellationToken) => Task.CompletedTask;

    public abstract Task<string?> ConfirmarAsync(IRequestContext request, Proposta proposta, CancellationToken cancellationToken);

    protected static T? Ler<T>(JsonElement entrada)
        where T : class
    {
        try
        {
            return entrada.ValueKind == JsonValueKind.Object ? entrada.Deserialize<T>(Estrito) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>A model fills in what it has nothing to say about with an empty text.</summary>
    protected static string? Dito(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    protected static ResultadoDaFerramenta Cartao(PropostaNova proposta) => new(CartaoPronto) { Proposta = proposta };

    protected static ResultadoDaFerramenta Invalido() => new(PedidoInvalido, Permitida: false);

    /// <summary>No card: something to tell the person or to ask them.</summary>
    protected static ResultadoDaFerramenta Falta(string texto) => new(texto + " Não há cartão.");

    /// <summary>No card either: the choices, for the person to pick.</summary>
    protected static ResultadoDaFerramenta Escolher(string pergunta, JsonArray opcoes) => new("", Dados: new JsonObject { ["semCartao"] = pergunta, ["opcoes"] = opcoes });

    protected static ResultadoDaFerramenta Recusado(string recusa) => Falta(recusa switch
    {
        RecusaDaProposta.ForaDoHorario => "A casa está fora do horário de funcionamento.",
        RecusaDaProposta.SemEstoque => "O estoque não cobre esses itens.",
        RecusaDaProposta.Indisponivel => "Um dos produtos, ou uma das opções, não está disponível.",
        _ => "Não dá para fazer isso agora: a comanda ou a mesa mudou. Consulte de novo.",
    });

    /// <summary>The table the person named: by its exact name, else "12" for "Mesa 12" and the other way round.</summary>
    protected static List<MesaNoMapa> Achar(IReadOnlyList<MesaNoMapa> mesas, string nome)
    {
        var dita = RegrasDeBusca.Normalizar(nome);
        var exatas = mesas.Where(m => RegrasDeBusca.Normalizar(m.Mesa.Identificacao) == dita).ToList();
        return exatas.Count > 0 ? exatas : [.. mesas.Where(m => SemPalavra(RegrasDeBusca.Normalizar(m.Mesa.Identificacao)) == SemPalavra(dita))];

        static string SemPalavra(string s) => s.StartsWith("MESA ", StringComparison.Ordinal) ? s[5..].TrimStart().TrimStart('0') : s.TrimStart('0');
    }

    /// <summary>The one with exactly this name, or else all that contain it.</summary>
    protected static List<T> Mais<T>(IEnumerable<T> todos, Func<T, string> nome, string dito)
    {
        var procurado = RegrasDeBusca.Normalizar(dito);
        var lista = todos.ToList();
        var exatos = lista.Where(t => RegrasDeBusca.Normalizar(nome(t)) == procurado).ToList();
        var contem = lista.Where(t => procurado.Length > 0 && RegrasDeBusca.Normalizar(nome(t)).Contains(procurado, StringComparison.Ordinal)).ToList();
        return exatos.Count > 0 ? exatos : contem;
    }

    protected static ResultadoDaFerramenta QualMesa(IReadOnlyList<MesaNoMapa> mesas, IReadOnlyList<MesaNoMapa> achadas) => mesas.Count == 0
        ? Falta("Esta casa não usa mesas, ou a pessoa não pode ver as mesas. Dá para abrir a comanda com um nome.")
        : Escolher(
            achadas.Count > 1 ? "Há mais de uma mesa assim. Pergunte qual." : "Não há mesa com esse nome. Pergunte qual é.",
            [.. (achadas.Count > 1 ? achadas : mesas).Take(MaximoDeOpcoes).Select(m => (JsonNode)m.Mesa.Identificacao)]);
}

/// <summary>An open comanda the person named. <c>Qual</c>: which one, in words, for the card only.</summary>
internal sealed record ComandaAchada(Guid Id, int Versao, string Qual, bool ContaPedida);

/// <summary>An action on a comanda that is open: finds the one the person named, among the ones they may see.</summary>
internal abstract class AcaoEmComanda(PecasDaAcao pecas, GestaoDeComandas comandas) : AcaoNaCasa(pecas)
{
    protected const string AvisoDeContaPedida = "A conta desta comanda já foi pedida.";

    /// <summary>The open ones, by table, number or (part of the) name. The one with exactly this name wins over the ones that contain it.</summary>
    protected async Task<List<ComandaDaLista>> AbertasAsync(IRequestContext request, MesaNoMapa? mesa, int? numero, string? nome, CancellationToken cancellationToken)
    {
        var abertas = (await comandas.ConsultarCentralAsync(request, new FiltroDaCentral(MesaId: mesa?.Mesa.Id, Numero: numero), cancellationToken)).Comandas;
        return nome is null ? [.. abertas] : Mais(abertas, c => c.Comanda.Identificacao, nome);
    }

    protected static ComandaAchada Achada(ComandaDaLista aberta, IReadOnlyList<MesaNoMapa> mesas)
    {
        var c = aberta.Comanda;
        var nomes = new[] { c.Identificacao, mesas.FirstOrDefault(m => m.Mesa.Id == c.MesaId)?.Mesa.Identificacao, RegrasDeComanda.IdentificacaoPadrao(c.Numero) };
        return new ComandaAchada(c.Id, c.Versao, string.Join(" · ", nomes.OfType<string>().Distinct()), c.ContaPedidaEm is not null);
    }

    protected ResultadoDaFerramenta QualComanda(IReadOnlyList<ComandaDaLista> abertas, IReadOnlyList<MesaNoMapa> mesas)
    {
        var agora = Pecas.Agora;
        return Escolher("Há mais de uma comanda assim. Pergunte qual, pelo número.", [.. abertas.Take(MaximoDeOpcoes).Select(c => (JsonNode)new JsonObject
        {
            ["comanda"] = c.Comanda.Numero,
            ["mesa"] = mesas.FirstOrDefault(m => m.Mesa.Id == c.Comanda.MesaId)?.Mesa.Identificacao,
            ["abertaHa"] = EmTexto.Duracao(agora - c.Comanda.AbertaEm),
            ["consumo"] = EmTexto.Dinheiro(c.Resumo.ConsumoCentavos),
        })]);
    }

    /// <summary>Nothing open there. <paramref name="semMesa"/>, <paramref name="semComanda"/>: what to say when it is simply not there.</summary>
    protected static ResultadoDaFerramenta NenhumaAberta(MesaNoMapa? mesa, string semMesa, string semComanda) => Falta(
        mesa is { ComandasAbertas: > 0 } ? "A comanda dessa mesa é de outra pessoa, e quem pergunta só vê as próprias."
        : mesa is not null ? semMesa
        : semComanda);
}

internal sealed record AberturaPedida(string? Mesa = null, string? Nome = null, int? Pessoas = null);

/// <summary>What the card of an opening keeps. <c>NaMesa</c>: how many comandas the table had then.</summary>
internal sealed record DadosDaAbertura(Guid? MesaId, string? Nome, int? Pessoas, int NaMesa);

internal sealed class AbrirComandaPeloAssistente(PecasDaAcao pecas, GestaoDeComandas comandas) : AcaoNaCasa(pecas)
{
    public const string NomeDaAcao = "abrir_comanda";

    public override string Nome => NomeDaAcao;

    public override IReadOnlyList<string> Permissoes { get; } = [ComandaPermissions.Abrir];

    public override IReadOnlyList<string> Rotas { get; } = ["POST /comandas"];

    protected override string Descricao =>
        "Prepara a abertura de uma comanda, em uma mesa ou com um nome, e mostra um cartão para a pessoa confirmar. Não grava nada. Use uma vez para cada comanda. Sem mesa e sem nome, a comanda abre só com o número: use assim só se a pessoa pedir.";

    protected override string Esquema => """
        {
          "type": "object",
          "properties": {
            "mesa": { "type": "string", "description": "A mesa, como a pessoa disse. Não use junto com nome." },
            "nome": { "type": "string", "description": "O nome que a pessoa quer dar à comanda, quando ela não é de uma mesa." },
            "pessoas": { "type": "integer", "description": "Quantas pessoas, só se foi dito." }
          },
          "additionalProperties": false
        }
        """;

    public override async Task<ResultadoDaFerramenta> ProporAsync(IRequestContext request, JsonElement entrada, IReadOnlyList<Proposta> daConversa, CancellationToken cancellationToken)
    {
        if (Ler<AberturaPedida>(entrada) is not { } lida || (Dito(lida.Mesa) is not null && Dito(lida.Nome) is not null))
        {
            return Invalido();
        }

        var pedida = lida with { Mesa = Dito(lida.Mesa), Nome = Dito(lida.Nome) };

        MesaNoMapa? mesa = null;
        if (pedida.Mesa is { } dita)
        {
            var mesas = await Pecas.MesasAsync(request, cancellationToken);
            var achadas = Achar(mesas, dita);
            if (achadas.Count != 1)
            {
                return QualMesa(mesas, achadas);
            }

            mesa = achadas[0];
        }

        var id = EntityId.New().Value;
        var dados = new DadosDaAbertura(mesa?.Mesa.Id, pedida.Nome, pedida.Pessoas, mesa?.ComandasAbertas ?? 0);
        var ensaio = await Pecas.EnsaiarAsync(request, ct => comandas.AbrirAsync(request, dados.Nome, dados.MesaId, dados.Pessoas, id, ct), cancellationToken);
        if (ensaio.Resultado != ResultadoDeComanda.Ok)
        {
            return ensaio.Resultado == ResultadoDeComanda.Invalido ? Invalido() : Recusado(Recusa(ensaio.Resultado)!);
        }

        // The number is only given when it opens.
        var qual = mesa is null && pedida.Nome is null ? "Sem mesa e sem nome" : ensaio.Comanda!.Identificacao;
        var cartao = new CartaoDaAcao(
            "Abrir comanda",
            pedida.Pessoas is { } n ? $"{qual} · {n} {(n == 1 ? "pessoa" : "pessoas")}" : qual,
            [],
            null,
            null,
            null,
            dados.NaMesa > 0 ? [dados.NaMesa == 1 ? "Esta mesa já tem uma comanda aberta." : $"Esta mesa já tem {dados.NaMesa} comandas abertas."] : []);
        return Cartao(new PropostaNova(id, Nome, id, null, null, JsonSerializer.SerializeToNode(dados, JsonSerializerOptions.Web)!.AsObject(), cartao));
    }

    public override async Task<string?> ConfirmarAsync(IRequestContext request, Proposta proposta, CancellationToken cancellationToken)
    {
        var dados = Dados(proposta);

        // Somebody opened one there since: the card does not say so, and two comandas on one table by accident split the bill.
        if (dados.MesaId is { } mesa && (await Pecas.MesasAsync(request, cancellationToken)).FirstOrDefault(m => m.Mesa.Id == mesa)?.ComandasAbertas != dados.NaMesa)
        {
            return RecusaDaProposta.Mudou;
        }

        return await AbrirAsync(request, proposta, cancellationToken);
    }

    public async Task<string?> AbrirAsync(IRequestContext request, Proposta proposta, CancellationToken cancellationToken)
    {
        var dados = Dados(proposta);
        return Recusa((await comandas.AbrirAsync(request, dados.Nome, dados.MesaId, dados.Pessoas, proposta.Id, cancellationToken)).Resultado);
    }

    public static DadosDaAbertura Dados(Proposta proposta) => proposta.Dados.Deserialize<DadosDaAbertura>(JsonSerializerOptions.Web)!;

    private static string? Recusa(ResultadoDeComanda resultado) => resultado switch
    {
        ResultadoDeComanda.Ok => null,
        ResultadoDeComanda.ForaDoHorario => RecusaDaProposta.ForaDoHorario,
        _ => RecusaDaProposta.Mudou,
    };
}

internal sealed record ItemPedido(string? Produto = null, int Quantidade = 0, IReadOnlyList<string>? Opcoes = null, string? Observacao = null);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record LancamentoPedido(
    int? Comanda = null,
    string? Mesa = null,
    string? Nome = null,
    [property: JsonPropertyName("nova_comanda")] bool NovaComanda = false,
    IReadOnlyList<ItemPedido>? Itens = null);

internal sealed class LancarItensPeloAssistente(PecasDaAcao pecas, AbrirComandaPeloAssistente abertura, GestaoDeComandas comandas, GestaoDeRodadas rodadas, GestaoDoRecebimento recebimento, GestaoDoCardapio cardapio, GestaoDeOpcoes opcoes)
    : AcaoEmComanda(pecas, comandas)
{
    /// <summary>What fits on a card a person really reads.</summary>
    private const int MaximoDeLinhas = 20;

    public override string Nome => "lancar_itens";

    public override IReadOnlyList<string> Permissoes { get; } = [ComandaPermissions.LancarItem, ComandaPermissions.Ver, CardapioPermissions.Ver];

    public override IReadOnlyList<string> Rotas { get; } = ["POST /comandas/{comandaId:guid}/rodadas", "GET /comandas/{comandaId:guid}/conta", "GET /cardapio/produtos/busca"];

    protected override string Descricao =>
        "Prepara o lançamento de itens em uma comanda e mostra um cartão com itens, quantidades e valores para a pessoa confirmar. Não grava nada. Diga a comanda de um jeito só: pelo número, pela mesa, pelo nome dela, ou nova_comanda para a que está no cartão de abertura desta conversa. "
        + $"Ponha todos os itens da mesma comanda em uma chamada, até {MaximoDeLinhas}.";

    protected override string Esquema => """
        {
          "type": "object",
          "properties": {
            "comanda": { "type": "integer", "description": "O número da comanda." },
            "mesa": { "type": "string", "description": "A mesa, como a pessoa disse." },
            "nome": { "type": "string", "description": "O nome da comanda, como a pessoa disse." },
            "nova_comanda": { "type": "boolean", "description": "true: na comanda que você acabou de preparar com abrir_comanda. Se preparou mais de uma, diga também a mesa ou o nome." },
            "itens": {
              "type": "array",
              "items": {
                "type": "object",
                "properties": {
                  "produto": { "type": "string", "description": "O nome do produto, no singular, como está no cardápio." },
                  "quantidade": { "type": "integer" },
                  "opcoes": { "type": "array", "items": { "type": "string" }, "description": "Opções ou adicionais que a pessoa pediu, pelo nome." },
                  "observacao": { "type": "string", "description": "Recado para o preparo, só se a pessoa disse." }
                },
                "required": ["produto", "quantidade"],
                "additionalProperties": false
              }
            }
          },
          "required": ["itens"],
          "additionalProperties": false
        }
        """;

    public override async Task<ResultadoDaFerramenta> ProporAsync(IRequestContext request, JsonElement entrada, IReadOnlyList<Proposta> daConversa, CancellationToken cancellationToken)
    {
        if (Ler<LancamentoPedido>(entrada) is not { Itens: { Count: > 0 and <= MaximoDeLinhas } itens } lido
            || itens.Any(i => i is null || string.IsNullOrWhiteSpace(i.Produto) || !RegrasDeRodada.QuantidadeValida(i.Quantidade)))
        {
            return new ResultadoDaFerramenta($"{PedidoInvalido} São de 1 a {MaximoDeLinhas} itens, cada um com produto e quantidade.", Permitida: false);
        }

        var pedido = lido with { Mesa = Dito(lido.Mesa), Nome = Dito(lido.Nome) };
        var (alvo, qual) = await AlvoAsync(request, pedido, PropostasLidas.Atuais(daConversa, request.SessionId, Pecas.Agora), cancellationToken);
        if (alvo is null)
        {
            return qual!;
        }

        var (lancar, nomes, duvidas) = await ItensAsync(request, itens, cancellationToken);
        if (duvidas.Count > 0)
        {
            return Escolher("Falta esclarecer estes itens. Pergunte à pessoa; quando ela responder, chame de novo com todos os itens.", duvidas);
        }

        var id = EntityId.New().Value;
        var (recusa, linhas, antes, depois) = await Pecas.EnsaiarAsync(request, ct => EnsaioAsync(request, alvo, id, lancar, ct), cancellationToken);
        if (recusa == RecusaDaProposta.Indisponivel && await OpcoesQueFaltamAsync(request, lancar, nomes, cancellationToken) is { Count: > 0 } faltam)
        {
            return Escolher("Falta escolher opções destes produtos, ou a escolha não é possível. Pergunte à pessoa; quando ela responder, chame de novo com todos os itens.", faltam);
        }

        if (recusa is not null)
        {
            return recusa == PedidoInvalido ? Invalido() : Recusado(recusa);
        }

        var cartao = new CartaoDaAcao(
            "Lançar itens",
            alvo.Qual,
            linhas,
            linhas.Sum(l => l.ValorCentavos),
            antes,
            depois,
            alvo.ContaPedida ? [AvisoDeContaPedida] : []);
        return Cartao(new PropostaNova(id, Nome, alvo.ComandaId, alvo.Versao, alvo.Abertura?.Id, new JsonObject { ["itens"] = JsonSerializer.SerializeToNode(lancar, JsonSerializerOptions.Web) }, cartao));
    }

    public override async Task<string?> ConfirmarAsync(IRequestContext request, Proposta proposta, CancellationToken cancellationToken)
    {
        var itens = proposta.Dados["itens"].Deserialize<List<ItemParaLancar>>(JsonSerializerOptions.Web)!;
        var (recusa, linhas) = await LancarAsync(request, proposta.ComandaId, proposta.Id, proposta.Versao!.Value, itens, cancellationToken);

        // A price or a promotion moved since: the person said yes to other figures, so nothing stays.
        return recusa == PedidoInvalido ? RecusaDaProposta.Mudou : recusa ?? (linhas.SequenceEqual(proposta.Cartao.Itens) ? null : RecusaDaProposta.Mudou);
    }

    /// <summary>The comanda to launch on: an open one, or the one of a card that waits to be confirmed.</summary>
    private sealed record Alvo(Guid ComandaId, int Versao, string Qual, bool ContaPedida, Proposta? Abertura);

    private async Task<(Alvo? Alvo, ResultadoDaFerramenta? Duvida)> AlvoAsync(IRequestContext request, LancamentoPedido pedido, IReadOnlyList<Proposta> daConversa, CancellationToken cancellationToken)
    {
        if (new[] { pedido.Comanda is not null, pedido.Nome is not null, pedido.Mesa is not null, pedido is { NovaComanda: true, Nome: null, Mesa: null } }.Count(d => d) != 1 || pedido is { NovaComanda: true, Comanda: not null })
        {
            return (null, Falta("Diga a comanda de um jeito só: número, mesa, nome ou nova_comanda. Se a pessoa não disse qual é, pergunte."));
        }

        var mesas = await Pecas.MesasAsync(request, cancellationToken);
        MesaNoMapa? mesa = null;
        if (pedido.Mesa is { } dita)
        {
            var achadas = Achar(mesas, dita);
            if (achadas.Count != 1)
            {
                return (null, QualMesa(mesas, achadas));
            }

            mesa = achadas[0];
        }

        var aberturas = daConversa
            .Where(p => p.Acao == AbrirComandaPeloAssistente.NomeDaAcao && p.Estado is EstadoDaProposta.Pendente or EstadoDaProposta.Confirmada)
            .Select(p => (Cartao: p, Dados: AbrirComandaPeloAssistente.Dados(p)))
            .Where(a => (mesa is null || a.Dados.MesaId == mesa.Mesa.Id) && (pedido.Nome is null || (a.Dados.Nome is { } n && RegrasDeBusca.Normalizar(n) == RegrasDeBusca.Normalizar(pedido.Nome))))
            .ToList();
        if (pedido.NovaComanda)
        {
            // Asked twice for the same table, the last card is the one the person is looking at.
            var destinos = aberturas.Where(a => a.Cartao.TrocaId == aberturas[^1].Cartao.TrocaId).Select(a => a.Dados.MesaId?.ToString() ?? a.Dados.Nome ?? a.Cartao.Id.ToString()).Distinct().Count();
            if (destinos != 1)
            {
                return (null, Falta(destinos == 0 ? "Não há cartão de abertura esperando nesta conversa. Prepare a abertura antes." : "Há mais de uma comanda para abrir. Diga também a mesa ou o nome dela."));
            }

            if (aberturas[^1].Cartao is { Estado: EstadoDaProposta.Pendente } espera)
            {
                return (NaNova(espera), null);
            }
        }

        var abertas = await AbertasAsync(request, mesa, pedido.Comanda, pedido.NovaComanda ? null : pedido.Nome, cancellationToken);
        if (pedido.NovaComanda)
        {
            abertas = [.. abertas.Where(c => c.Comanda.Id == aberturas[^1].Cartao.Id)];
        }

        if (abertas is [var so])
        {
            var c = Achada(so, mesas);
            return (new Alvo(c.Id, c.Versao, c.Qual, c.ContaPedida, null), null);
        }

        if (abertas.Count > 0)
        {
            return (null, QualComanda(abertas, mesas));
        }

        return pedido.Comanda is null && aberturas.LastOrDefault(a => a.Cartao.Estado == EstadoDaProposta.Pendente).Cartao is { } naFila
            ? (NaNova(naFila), null)
            : (null, NenhumaAberta(mesa, "Essa mesa não tem comanda aberta. Se a pessoa quiser, prepare a abertura antes.", "Não há comanda aberta assim entre as que esta pessoa pode ver."));

        static Alvo NaNova(Proposta espera) => new(espera.Id, 1, $"{espera.Cartao.Comanda} · comanda nova", false, espera);
    }

    /// <summary>The products and options as the menu has them, or what has to be asked about each one that is not clear.</summary>
    private async Task<(List<ItemParaLancar> Itens, List<string> Nomes, JsonArray Duvidas)> ItensAsync(IRequestContext request, IReadOnlyList<ItemPedido> pedidos, CancellationToken cancellationToken)
    {
        var (itens, nomes, duvidas) = (new List<ItemParaLancar>(), new List<string>(), new JsonArray());
        foreach (var pedido in pedidos)
        {
            var (produto, duvida) = await ProdutoAsync(request, pedido.Produto!, cancellationToken);
            var escolhidas = new List<Guid>();
            if (produto is not null && pedido.Opcoes is { Count: > 0 } ditas)
            {
                var doProduto = await GruposAsync(request, produto.Id, cancellationToken);
                foreach (var dita in ditas)
                {
                    var achadas = Mais(doProduto.SelectMany(g => g.Opcoes).Where(o => o.Ativa), o => o.Nome, dita ?? "");
                    if (achadas is [var opcao])
                    {
                        escolhidas.Add(opcao.Id);
                    }
                    else
                    {
                        duvida ??= new JsonObject { ["item"] = produto.Nome, ["problema"] = achadas.Count == 0 ? "Este produto não tem essa opção." : "Mais de uma opção com esse nome.", ["opcoes"] = EmPalavras(doProduto) };
                    }
                }
            }

            if (duvida is not null)
            {
                duvidas.Add(duvida);
            }
            else
            {
                itens.Add(new ItemParaLancar(produto!.Id, pedido.Quantidade, Dito(pedido.Observacao), escolhidas));
                nomes.Add(produto.Nome);
            }
        }

        return (itens, nomes, duvidas);
    }

    private async Task<(Produto? Produto, JsonObject? Duvida)> ProdutoAsync(IRequestContext request, string dito, CancellationToken cancellationToken)
    {
        var achados = await cardapio.BuscarAsync(request, dito, cancellationToken) ?? [];
        var certos = Mais(achados, p => p.Nome, dito);
        if (certos is [var produto])
        {
            return produto.Lancavel ? (produto, null) : (null, new JsonObject { ["item"] = produto.Nome, ["problema"] = "Acabou: não dá para lançar agora." });
        }

        // Nothing by that name: something close is only ever offered, never taken.
        var parecidos = achados;
        foreach (var pedaco in Pedacos(dito).TakeWhile(_ => parecidos.Count == 0))
        {
            parecidos = await cardapio.BuscarAsync(request, pedaco, cancellationToken) ?? [];
        }

        var agora = Pecas.Agora;
        return (null, new JsonObject
        {
            ["item"] = dito,
            ["problema"] = achados.Count > 0 ? "Há mais de um produto assim. Pergunte qual." : parecidos.Count > 0 ? "Não há produto com esse nome. Pergunte se é um destes." : "Não há produto com esse nome no cardápio.",
            ["produtos"] = new JsonArray([.. parecidos.Where(p => p.Lancavel).Take(MaximoDeOpcoes).Select(p => new JsonObject { ["produto"] = p.Nome, ["preco"] = EmTexto.Dinheiro(p.PrecoEfetivo(agora)) })]),
        });
    }

    /// <summary>"chopes" is on no menu; "chop" is.</summary>
    private static IEnumerable<string> Pedacos(string dito)
    {
        var palavras = dito.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(p => p.Length > 3).ToList();
        return [.. palavras.Select(p => p.TrimEnd('s', 'S')), .. palavras.Select(p => p[..4])];
    }

    private async Task<IReadOnlyList<GrupoDeOpcao>> GruposAsync(IRequestContext request, Guid produtoId, CancellationToken cancellationToken) =>
        [.. (await opcoes.GruposDoProdutoAsync(request, produtoId, cancellationToken) ?? []).Where(g => g.Ativo)];

    private static JsonArray EmPalavras(IEnumerable<GrupoDeOpcao> grupos) =>
    [
        .. grupos.Select(g => (JsonNode)new JsonObject
        {
            ["grupo"] = g.Nome,
            ["escolher"] = $"de {g.Minimo} a {g.Maximo}",
            ["opcoes"] = new JsonArray([.. g.Opcoes.Where(o => o.Ativa).Select(o => (JsonNode)(o.PrecoCentavos > 0 ? $"{o.Nome} (+ {EmTexto.Dinheiro(o.PrecoCentavos)})" : o.Nome))]),
        }),
    ];

    /// <summary>The groups of the products whose options were refused by the launch itself.</summary>
    private async Task<JsonArray> OpcoesQueFaltamAsync(IRequestContext request, List<ItemParaLancar> itens, List<string> nomes, CancellationToken cancellationToken)
    {
        var faltam = new JsonArray();
        foreach (var (item, nome) in itens.Zip(nomes))
        {
            var grupos = await GruposAsync(request, item.ProdutoId, cancellationToken);
            if (RegrasDeOpcoes.Escolher(grupos, item.OpcaoIds ?? []).Recusa != RecusaDeEscolha.Nenhuma)
            {
                faltam.Add(new JsonObject { ["item"] = nome, ["opcoes"] = EmPalavras(grupos) });
            }
        }

        return faltam;
    }

    private async Task<(string? Recusa, IReadOnlyList<ItemDoCartao> Linhas, long? Antes, long? Depois)> EnsaioAsync(IRequestContext request, Alvo alvo, Guid rodadaId, List<ItemParaLancar> itens, CancellationToken cancellationToken)
    {
        if (alvo.Abertura is { } antesDela && await abertura.AbrirAsync(request, antesDela, cancellationToken) is { } naoAbre)
        {
            return (naoAbre, [], null, null);
        }

        var antes = (await recebimento.ContaAsync(request, alvo.ComandaId, cancellationToken)).Conta?.TotalCentavos;
        var (recusa, linhas) = await LancarAsync(request, alvo.ComandaId, rodadaId, alvo.Versao, itens, cancellationToken);
        return recusa is not null ? (recusa, linhas, null, null) : (null, linhas, antes, (await recebimento.ContaAsync(request, alvo.ComandaId, cancellationToken)).Conta?.TotalCentavos);
    }

    private async Task<(string? Recusa, IReadOnlyList<ItemDoCartao> Linhas)> LancarAsync(IRequestContext request, Guid comandaId, Guid rodadaId, int versao, List<ItemParaLancar> itens, CancellationToken cancellationToken)
    {
        var r = await rodadas.LancarAsync(request, comandaId, rodadaId, versao, itens, cancellationToken);
        return r.Resultado switch
        {
            ResultadoDeRodada.Ok or ResultadoDeRodada.Repetida => (null, [.. r.Rodada!.Itens.Select(Linha)]),
            ResultadoDeRodada.ForaDoHorario => (RecusaDaProposta.ForaDoHorario, []),
            ResultadoDeRodada.SemEstoque => (RecusaDaProposta.SemEstoque, []),
            ResultadoDeRodada.ProdutoInativo or ResultadoDeRodada.OpcaoInativa or ResultadoDeRodada.OpcaoInvalida => (RecusaDaProposta.Indisponivel, []),
            ResultadoDeRodada.Invalido => (PedidoInvalido, []),
            _ => (RecusaDaProposta.Mudou, []),
        };
    }

    private static ItemDoCartao Linha(ItemDaComanda item)
    {
        string?[] detalhes = [.. item.Opcoes.Select(o => o.Nome), item.Observacao, item.PromocaoNome is { } promocao ? $"Promoção {promocao}: - {EmTexto.Dinheiro(item.PromocaoCentavos)}" : null];
        var detalhe = string.Join(" · ", detalhes.OfType<string>());
        return new ItemDoCartao(item.Quantidade, item.ProdutoNome, detalhe.Length > 0 ? detalhe : null, item.TotalCentavos - item.PromocaoCentavos);
    }
}
