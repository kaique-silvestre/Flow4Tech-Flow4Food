using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;
using Flow4Tech.Assistente.Application;

namespace Flow4Tech.Assistente.Infrastructure;

/// <summary>
/// The OpenAI API (docs read on 2026-12-28: Models list, Responses create and streaming events, Function calling, Reasoning, Error codes). The address is a constant and redirects are refused, so the key only ever goes
/// to it. Nothing is left stored there (<c>store: false</c>): each step carries everything it needs.
/// </summary>
internal sealed class ProvedorOpenAi(TransporteDosProvedores transporte) : ProvedorPorEventos(transporte), IProvedorDeIa
{
    /// <summary>The smallest answer the API lets one ask for.</summary>
    private const int MenorResposta = 16;

    private static readonly Uri Modelos = new("https://api.openai.com/v1/models");
    private static readonly Uri Respostas = new("https://api.openai.com/v1/responses");

    /// <summary>The list says nothing of what each model does, only its name. These words name the ones that do not hold a conversation in text; one that slips through is refused by the check.</summary>
    private static readonly string[] ForaDaConversa =
        ["audio", "babbage", "codex", "computer", "dall", "davinci", "embedding", "image", "instruct", "live", "moderation", "realtime", "research", "search", "sora", "transcribe", "translate", "tts", "whisper"];

    public string Id => "openai";

    public string Nome => "OpenAI";

    public async Task<ModelosDoProvedor> ListarModelosAsync(string chave, CancellationToken cancellationToken)
    {
        var (falha, corpo) = await LerAsync(Modelos, chave, cancellationToken);
        if (falha is not null)
        {
            return new ModelosDoProvedor([], falha);
        }

        // Newest first; the provider has no other name for them.
        var modelos = Itens(corpo, "data")
            .Select(m => (Id: Texto(m, "id"), Criado: Numero(m, "created") ?? 0))
            .Where(m => Cabe(m.Id) && !m.Id!.Split('-', ':', '.', '_').Any(p => ForaDaConversa.Contains(p, StringComparer.OrdinalIgnoreCase)))
            .OrderByDescending(m => m.Criado)
            .Select(m => new ModeloDeIa(m.Id!, m.Id!))
            .ToList();
        return modelos.Count > 0 ? new ModelosDoProvedor(modelos) : new ModelosDoProvedor([], FalhaDoProvedor.Indisponivel);
    }

    public Task<FalhaDoProvedor?> ConferirAsync(string chave, string modelo, CancellationToken cancellationToken) =>
        ConferirAsync(
            Respostas,
            chave,
            new JsonObject { ["model"] = modelo, ["max_output_tokens"] = MenorResposta, ["store"] = false, ["input"] = "Oi", ["tools"] = new JsonArray(Ferramenta(FerramentaDeConferencia)) },
            cancellationToken);

    public IAsyncEnumerable<ParteDoPasso> ConversarAsync(string chave, PassoPedido pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        return ReceberAsync(Respostas, chave, Corpo(pedido), new Montagem(), cancellationToken);
    }

    protected override void Identificar(HttpRequestMessage pedido, string chave) => pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", chave);

    protected override FalhaDoProvedor Falha(HttpStatusCode status, JsonElement corpo) => (int)status switch
    {
        401 => FalhaDoProvedor.ChaveRecusada,
        402 => FalhaDoProvedor.SemCredito,
        403 => FalhaDoProvedor.SemPermissao,
        429 => PorCodigo(Campo(corpo, "error")) ?? FalhaDoProvedor.MuitosPedidos,
        // Our own body is always the same, so a refusal of it is about this model with this account.
        400 or 404 => FalhaDoProvedor.ModeloRecusado,
        _ => FalhaDoProvedor.Indisponivel,
    };

    /// <summary>No credit and every spend limit also answer 429: waiting a minute does not help there. Null: a code with nothing special to say.</summary>
    private static FalhaDoProvedor? PorCodigo(JsonElement erro)
    {
        if (Texto(erro, "type") == "insufficient_quota")
        {
            return FalhaDoProvedor.SemCredito;
        }

        return Texto(erro, "code") switch
        {
            "insufficient_quota" or "credit_balance_exhausted" or "organization_spend_limit_exceeded" or "project_spend_limit_exceeded" or "api_key_spend_limit_exceeded" or "organization_usage_limit_exceeded" =>
                FalhaDoProvedor.SemCredito,
            "rate_limit_exceeded" or "slow_down" => FalhaDoProvedor.MuitosPedidos,
            "invalid_api_key" => FalhaDoProvedor.ChaveRecusada,
            _ => null,
        };
    }

    /// <summary>No sampling or reasoning field: what each model accepts differs, and leaving them out is valid for all.</summary>
    private static JsonObject Corpo(PassoPedido pedido)
    {
        var corpo = new JsonObject
        {
            ["model"] = pedido.Modelo,
            ["max_output_tokens"] = TamanhoDoPasso,
            ["stream"] = true,
            ["store"] = false,
            ["instructions"] = pedido.Instrucoes,
            ["input"] = new JsonArray([.. pedido.Mensagens.SelectMany(Itens)]),
        };
        if (pedido.Ferramentas.Count > 0)
        {
            corpo["tools"] = new JsonArray([.. pedido.Ferramentas.Select(Ferramenta)]);
            corpo["tool_choice"] = pedido.UsarFerramentas ? "auto" : "none";
        }

        return corpo;
    }

    /// <summary><c>strict: false</c>: left out, the API may rewrite the schema and turn every optional field into a required one.</summary>
    private static JsonNode Ferramenta(FerramentaOferecida f) =>
        new JsonObject { ["type"] = "function", ["name"] = f.Nome, ["description"] = f.Descricao, ["parameters"] = JsonNode.Parse(f.Entrada.GetRawText()), ["strict"] = false };

    private static IEnumerable<JsonNode?> Itens(MensagemDoPasso mensagem) => mensagem switch
    {
        FalaDaPessoa f => [new JsonObject { ["role"] = "user", ["content"] = f.Texto }],
        FalaDoAssistente f => [new JsonObject { ["role"] = "assistant", ["content"] = f.Texto }],
        PassoAnterior p => p.Conteudo.EnumerateArray().Select(i => JsonNode.Parse(i.GetRawText())),
        ResultadosDeFerramentas r => r.Resultados.Select(x => new JsonObject { ["type"] = "function_call_output", ["call_id"] = x.ChamadaId, ["output"] = x.Conteudo }),
        _ => throw new ArgumentOutOfRangeException(nameof(mensagem)),
    };

    /// <summary>The text goes out as it comes; every finished item is kept whole, because a step that asks for tools must be sent back unchanged (the model's reasoning is encrypted in it).</summary>
    private sealed class Montagem : IMontagem
    {
        private readonly SortedDictionary<long, JsonElement> _itens = [];
        private string? _falando;
        private bool _recusou;

        public ConsumoDoPasso? Consumo { get; private set; }

        public IEnumerable<ParteDoPasso> Ler(JsonElement evento)
        {
            switch (Texto(evento, "type"))
            {
                case "response.output_text.delta" when Texto(evento, "delta") is { Length: > 0 } texto:
                    // Two messages of the same step are two paragraphs.
                    var item = Texto(evento, "item_id");
                    var outro = _falando is not null && _falando != item;
                    _falando = item;
                    return [new PedacoDeTexto(outro ? "\n\n" + texto : texto)];
                case "response.refusal.delta":
                    _recusou = true;
                    return [];
                case "response.output_item.done" when Campo(evento, "item") is { ValueKind: JsonValueKind.Object } pronto:
                    _itens[Numero(evento, "output_index") ?? _itens.Count] = pronto;
                    return [];
                case "response.completed":
                    Gastar(evento);
                    return [Fim()];
                case "response.incomplete":
                    Gastar(evento);
                    return [Encerrar(Texto(Campo(Campo(evento, "response"), "incomplete_details"), "reason") == "content_filter" ? MotivoDoFim.Recusou : MotivoDoFim.Cortado)];
                case "response.failed":
                    Gastar(evento);
                    return [Quebrar(Campo(Campo(evento, "response"), "error"))];
                case "error":
                    // The reference puts the code in the event itself; it has also been seen inside "error".
                    return [Quebrar(Campo(evento, "error") is { ValueKind: JsonValueKind.Object } dentro ? dentro : evento)];
                default:
                    return [];
            }
        }

        public FimDoPasso Acabou() => FimDoPasso.PorFalha(FalhaDoProvedor.Indisponivel);

        private static FimDoPasso Encerrar(MotivoDoFim motivo) => new(motivo, default, []);

        private static FimDoPasso Quebrar(JsonElement erro) => Texto(erro, "code") is "bio_policy" or "misalignment_policy_violation"
            ? Encerrar(MotivoDoFim.Recusou)
            : FimDoPasso.PorFalha(PorCodigo(erro) ?? FalhaDoProvedor.Indisponivel);

        private void Gastar(JsonElement evento)
        {
            // The input already counts what came from the cache; the output, the reasoning.
            if (Campo(Campo(evento, "response"), "usage") is { ValueKind: JsonValueKind.Object } uso)
            {
                Consumo = new ConsumoDoPasso(Numero(uso, "input_tokens") ?? 0, Numero(uso, "output_tokens") ?? 0);
            }
        }

        private FimDoPasso Fim()
        {
            if (_recusou)
            {
                return Encerrar(MotivoDoFim.Recusou);
            }

            var chamadas = _itens.Values
                .Where(i => Texto(i, "type") == "function_call")
                .Select(i => new ChamadaDeFerramenta(Texto(i, "call_id") ?? "", Texto(i, "name") ?? "", Argumentos(Texto(i, "arguments"))))
                .ToList();
            return new FimDoPasso(chamadas.Count > 0 ? MotivoDoFim.PedeFerramentas : MotivoDoFim.Terminou, JsonSerializer.SerializeToElement(_itens.Values), chamadas);
        }

        /// <summary>The model writes them as text, and it may write nonsense: that is an invalid input for the tool to refuse, not a broken answer.</summary>
        private static JsonElement Argumentos(string? escritos)
        {
            try
            {
                using var documento = JsonDocument.Parse(string.IsNullOrWhiteSpace(escritos) ? "{}" : escritos);
                return documento.RootElement.Clone();
            }
            catch (JsonException)
            {
                return default;
            }
        }
    }
}
