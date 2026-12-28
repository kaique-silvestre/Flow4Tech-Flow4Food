using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Flow4Tech.Assistente.Application;

namespace Flow4Tech.Assistente.Infrastructure;

/// <summary>
/// The Gemini API of Google (docs read on 2026-12-28: Models, Generating content, Function calling, Thought signatures, API errors). The address is a constant and redirects are refused, so the key only ever goes to it,
/// in a header and never in the address. Google recommends the newer Interactions API for new work and keeps this one "fully supported"; this one is used because the list of models says which of them answer it.
/// </summary>
internal sealed class ProvedorGoogle(TransporteDosProvedores transporte) : ProvedorPorEventos(transporte), IProvedorDeIa
{
    private const string Metodo = "generateContent";
    private const string Raiz = "https://generativelanguage.googleapis.com/v1beta/models";

    private static readonly Uri Modelos = new(Raiz + "?pageSize=1000");

    /// <summary>These also answer the method, but not with a conversation in text; one that slips through is refused by the check.</summary>
    private static readonly string[] ForaDaConversa = ["audio", "computer", "embedding", "image", "live", "robotics", "tts"];

    public string Id => "google";

    public string Nome => "Google";

    public async Task<ModelosDoProvedor> ListarModelosAsync(string chave, CancellationToken cancellationToken)
    {
        var (falha, corpo) = await LerAsync(Modelos, chave, cancellationToken);
        if (falha is not null)
        {
            return new ModelosDoProvedor([], falha);
        }

        // One whose answers are shorter than a step would refuse every question.
        var modelos = Itens(corpo, "models")
            .Where(m => Itens(m, "supportedGenerationMethods").Any(g => g.ValueKind == JsonValueKind.String && g.GetString() == Metodo) && Numero(m, "outputTokenLimit") is null or >= TamanhoDoPasso)
            .Select(m => (Id: Texto(m, "name")?.Replace("models/", "", StringComparison.Ordinal), Nome: Texto(m, "displayName")))
            .Where(m => Cabe(m.Id) && !m.Id.Split('-').Any(p => ForaDaConversa.Contains(p, StringComparer.OrdinalIgnoreCase)))
            .Select(m => new ModeloDeIa(m.Id!, Cabe(m.Nome) ? m.Nome : m.Id!))
            .ToList();
        return modelos.Count > 0 ? new ModelosDoProvedor(modelos) : new ModelosDoProvedor([], FalhaDoProvedor.Indisponivel);
    }

    public Task<FalhaDoProvedor?> ConferirAsync(string chave, string modelo, CancellationToken cancellationToken) =>
        ConferirAsync(
            Endereco(modelo, Metodo),
            chave,
            new JsonObject
            {
                ["contents"] = new JsonArray(Fala("user", "Oi")),
                ["tools"] = Ferramentas([FerramentaDeConferencia]),
                ["generationConfig"] = new JsonObject { ["maxOutputTokens"] = 1 },
                ["store"] = false,
            },
            cancellationToken);

    public IAsyncEnumerable<ParteDoPasso> ConversarAsync(string chave, PassoPedido pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        return ReceberAsync(Endereco(pedido.Modelo, "streamGenerateContent?alt=sse"), chave, Corpo(pedido), new Montagem(), cancellationToken);
    }

    protected override void Identificar(HttpRequestMessage pedido, string chave) => pedido.Headers.Add("x-goog-api-key", chave);

    protected override FalhaDoProvedor Falha(HttpStatusCode status, JsonElement corpo) => PorErro((int)status, Campo(corpo, "error"));

    private static FalhaDoProvedor PorErro(long status, JsonElement erro) => status switch
    {
        // A wrong key is a 400 here.
        400 when Itens(erro, "details").Any(d => Texto(d, "reason") == "API_KEY_INVALID") => FalhaDoProvedor.ChaveRecusada,
        // No free use in this country and no billing on the account.
        400 when Texto(erro, "status") == "FAILED_PRECONDITION" => FalhaDoProvedor.SemCredito,
        401 => FalhaDoProvedor.ChaveRecusada,
        402 => FalhaDoProvedor.SemCredito,
        403 => FalhaDoProvedor.SemPermissao,
        429 => FalhaDoProvedor.MuitosPedidos,
        // Our own body is always the same, so a refusal of it is about this model with this account.
        400 or 404 => FalhaDoProvedor.ModeloRecusado,
        _ => FalhaDoProvedor.Indisponivel,
    };

    /// <summary>The model comes from the provider's own list, and even so it can only be one piece of the path.</summary>
    private static Uri Endereco(string modelo, string metodo) => new($"{Raiz}/{Uri.EscapeDataString(modelo)}:{metodo}");

    /// <summary>No sampling or thinking field: what each model accepts differs, and leaving them out is valid for all.</summary>
    private static JsonObject Corpo(PassoPedido pedido)
    {
        var corpo = new JsonObject
        {
            ["systemInstruction"] = new JsonObject { ["parts"] = new JsonArray(new JsonObject { ["text"] = pedido.Instrucoes }) },
            ["contents"] = Conteudos(pedido.Mensagens),
            ["generationConfig"] = new JsonObject { ["maxOutputTokens"] = TamanhoDoPasso },
            ["store"] = false,
        };
        if (pedido.Ferramentas.Count > 0)
        {
            corpo["tools"] = Ferramentas(pedido.Ferramentas);
            corpo["toolConfig"] = new JsonObject { ["functionCallingConfig"] = new JsonObject { ["mode"] = pedido.UsarFerramentas ? "AUTO" : "NONE" } };
        }

        return corpo;
    }

    private static JsonArray Ferramentas(IEnumerable<FerramentaOferecida> ferramentas) =>
        new(new JsonObject
        {
            ["functionDeclarations"] = new JsonArray(
                [.. ferramentas.Select(f => (JsonNode)new JsonObject { ["name"] = f.Nome, ["description"] = f.Descricao, ["parametersJsonSchema"] = JsonNode.Parse(f.Entrada.GetRawText()) })]),
        });

    private static JsonObject Fala(string papel, string texto) => new() { ["role"] = papel, ["parts"] = new JsonArray(new JsonObject { ["text"] = texto }) };

    private static JsonArray Conteudos(IReadOnlyList<MensagemDoPasso> mensagens)
    {
        var conteudos = new JsonArray();
        IReadOnlyList<JsonElement> pedidas = [];
        foreach (var mensagem in mensagens)
        {
            switch (mensagem)
            {
                case FalaDaPessoa f:
                    conteudos.Add(Fala("user", f.Texto));
                    break;
                case FalaDoAssistente f:
                    conteudos.Add(Fala("model", f.Texto));
                    break;
                case PassoAnterior p:
                    pedidas = Chamadas(p.Conteudo);
                    conteudos.Add(new JsonObject { ["role"] = "model", ["parts"] = JsonNode.Parse(p.Conteudo.GetRawText()) });
                    break;
                case ResultadosDeFerramentas r:
                    conteudos.Add(new JsonObject { ["role"] = "user", ["parts"] = new JsonArray([.. r.Resultados.Select(x => (JsonNode)Resultado(x, pedidas))]) });
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(mensagens));
            }
        }

        return conteudos;
    }

    /// <summary>The answer repeats the name of what was called and, when the model gave one, its id.</summary>
    private static JsonObject Resultado(ResultadoEnviado resultado, IReadOnlyList<JsonElement> pedidas)
    {
        var pedida = pedidas.Where((c, i) => IdDa(c, i) == resultado.ChamadaId).FirstOrDefault();
        var resposta = new JsonObject { ["name"] = Texto(pedida, "name"), ["response"] = new JsonObject { [resultado.Erro ? "error" : "output"] = resultado.Conteudo } };
        if (Texto(pedida, "id") is { } id)
        {
            resposta["id"] = id;
        }

        return new JsonObject { ["functionResponse"] = resposta };
    }

    private static List<JsonElement> Chamadas(JsonElement partes) => [.. partes.EnumerateArray().Select(p => Campo(p, "functionCall")).Where(c => c.ValueKind == JsonValueKind.Object)];

    /// <summary>Older models give no id: then it is the place in the step.</summary>
    private static string IdDa(JsonElement chamada, int posicao) => Texto(chamada, "id") ?? "chamada-" + posicao.ToString(CultureInfo.InvariantCulture);

    /// <summary>The text goes out as it comes; the parts are kept as they came, because the signature of the model's thinking must go back in the very part that brought it.</summary>
    private sealed class Montagem : IMontagem
    {
        private readonly List<JsonElement> _partes = [];
        private string? _motivo;

        public ConsumoDoPasso? Consumo { get; private set; }

        public IEnumerable<ParteDoPasso> Ler(JsonElement evento)
        {
            if (Campo(evento, "error") is { ValueKind: JsonValueKind.Object } erro)
            {
                return [FimDoPasso.PorFalha(PorErro(Numero(erro, "code") ?? 0, erro) is var falha && falha == FalhaDoProvedor.ModeloRecusado ? FalhaDoProvedor.Indisponivel : falha)];
            }

            var saida = new List<ParteDoPasso>();
            if (Campo(evento, "usageMetadata") is { ValueKind: JsonValueKind.Object } uso)
            {
                // Each event brings the total so far. The prompt already counts what came from the cache.
                var agora = new ConsumoDoPasso(
                    (Numero(uso, "promptTokenCount") ?? 0) + (Numero(uso, "toolUsePromptTokenCount") ?? 0), (Numero(uso, "candidatesTokenCount") ?? 0) + (Numero(uso, "thoughtsTokenCount") ?? 0));
                if (agora != Consumo)
                {
                    Consumo = agora;
                    saida.Add(new ConsumoParcial(agora));
                }
            }

            if (Texto(Campo(evento, "promptFeedback"), "blockReason") is not null)
            {
                return [.. saida, new FimDoPasso(MotivoDoFim.Recusou, default, [])];
            }

            var candidato = Itens(evento, "candidates").FirstOrDefault();
            foreach (var parte in Itens(Campo(candidato, "content"), "parts"))
            {
                var texto = Texto(parte, "text");
                if (texto is { Length: > 0 } && Campo(parte, "thought").ValueKind != JsonValueKind.True)
                {
                    saida.Add(new PedacoDeTexto(texto));
                }

                // An empty text is only worth keeping for the signature it may carry.
                if (texto is not "" || Texto(parte, "thoughtSignature") is not null)
                {
                    _partes.Add(parte);
                }
            }

            _motivo = Texto(candidato, "finishReason") ?? _motivo;
            return saida;
        }

        /// <summary>There is no closing event: the connection ends, and the reason came in one of the last events. No reason: it was dropped.</summary>
        public FimDoPasso Acabou()
        {
            var chamadas = Chamadas(JsonSerializer.SerializeToElement(_partes)).Select((c, i) => new ChamadaDeFerramenta(IdDa(c, i), Texto(c, "name") ?? "", Campo(c, "args"))).ToList();
            return _motivo switch
            {
                "STOP" => new FimDoPasso(chamadas.Count > 0 ? MotivoDoFim.PedeFerramentas : MotivoDoFim.Terminou, JsonSerializer.SerializeToElement(_partes), chamadas),
                "MAX_TOKENS" or "CONTINUATION" => new FimDoPasso(MotivoDoFim.Cortado, default, []),
                "SAFETY" or "RECITATION" or "LANGUAGE" or "BLOCKLIST" or "PROHIBITED_CONTENT" or "SPII" or "ESCALATION" => new FimDoPasso(MotivoDoFim.Recusou, default, []),
                "PUP_LIMITED_DISABLED" => FimDoPasso.PorFalha(FalhaDoProvedor.SemPermissao),
                _ => FimDoPasso.PorFalha(FalhaDoProvedor.Indisponivel),
            };
        }
    }
}
