using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Flow4Tech.Assistente.Application;
using Flow4Tech.Assistente.Domain;

namespace Flow4Tech.Assistente.Infrastructure;

/// <summary>
/// The Anthropic API (docs read on 2026-12-28: Models list, Messages, Streaming, Prompt caching (usage), Tool use, Errors, Versioning). The address is a constant and redirects are refused, so the key only ever goes to it. Answers are read by field and unknown
/// ones are ignored; the text of an error is never kept, logged or shown: only its kind.
/// </summary>
internal sealed class ProvedorAnthropic(TransporteDosProvedores transporte) : IProvedorDeIa
{
    private const string Versao = "2026-10-21";

    /// <summary>The provider sends a sign of life while it thinks: this long with nothing at all is a dead connection.</summary>
    private static readonly TimeSpan Silencio = TimeSpan.FromSeconds(60);

    private static readonly Uri Modelos = new("https://api.anthropic.com/v1/models?limit=1000");
    private static readonly Uri Mensagens = new("https://api.anthropic.com/v1/messages");

    public string Id => "anthropic";

    public string Nome => "Anthropic";

    public async Task<ModelosDoProvedor> ListarModelosAsync(string chave, CancellationToken cancellationToken)
    {
        var (falha, corpo) = await EnviarAsync(HttpMethod.Get, Modelos, chave, null, cancellationToken);
        if (falha is not null)
        {
            return new ModelosDoProvedor([], falha);
        }

        // Newest first, as the provider sends them.
        var modelos = Campo(corpo, "data") is { ValueKind: JsonValueKind.Array } data
            ? data.EnumerateArray().Select(m => (Id: Texto(m, "id"), Nome: Texto(m, "display_name"))).Where(m => Cabe(m.Id)).Select(m => new ModeloDeIa(m.Id!, Cabe(m.Nome) ? m.Nome! : m.Id!)).ToList()
            : [];
        return modelos.Count > 0 ? new ModelosDoProvedor(modelos) : new ModelosDoProvedor([], FalhaDoProvedor.Indisponivel);
    }

    public async Task<FalhaDoProvedor?> ConferirAsync(string chave, string modelo, CancellationToken cancellationToken)
    {
        var pergunta = new { model = modelo, max_tokens = 1, messages = new[] { new { role = "user", content = "Oi" } } };
        return (await EnviarAsync(HttpMethod.Post, Mensagens, chave, pergunta, cancellationToken)).Falha;
    }

    public async IAsyncEnumerable<ParteDoPasso> ConversarAsync(string chave, PassoPedido pedido, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        var (falha, resposta) = await AbrirAsync(chave, Corpo(pedido), cancellationToken);
        if (resposta is null)
        {
            yield return FimDoPasso.PorFalha(falha ?? FalhaDoProvedor.Indisponivel);
            yield break;
        }

        using (resposta)
        {
            using var silencio = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            silencio.CancelAfter(Silencio);
            var montagem = new Montagem();
            IAsyncEnumerator<SseItem<string>>? eventos = null;
            try
            {
                while (true)
                {
                    ParteDoPasso? parte;
                    try
                    {
                        eventos ??= SseParser.Create(await resposta.Content.ReadAsStreamAsync(silencio.Token)).EnumerateAsync(silencio.Token).GetAsyncEnumerator(silencio.Token);
                        parte = await eventos.MoveNextAsync() ? montagem.Ler(eventos.Current.Data) : FimDoPasso.PorFalha(FalhaDoProvedor.Indisponivel);
                        silencio.CancelAfter(Silencio);
                    }
                    catch (Exception ex) when (ex is IOException or HttpRequestException or JsonException or InvalidOperationException || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
                    {
                        parte = FimDoPasso.PorFalha(FalhaDoProvedor.Indisponivel); // dropped, silent or nonsense
                    }

                    if (parte is FimDoPasso fim)
                    {
                        parte = fim with { Consumo = montagem.Consumo };
                    }

                    if (parte is not null)
                    {
                        yield return parte;
                    }

                    if (parte is FimDoPasso)
                    {
                        yield break;
                    }
                }
            }
            finally
            {
                if (eventos is not null)
                {
                    await eventos.DisposeAsync();
                }
            }
        }
    }

    /// <summary>No sampling, thinking or effort field: what each model accepts differs, and leaving them out is valid for all. The instructions are the same for everyone, so they are cached by the provider.</summary>
    private static JsonObject Corpo(PassoPedido pedido)
    {
        var corpo = new JsonObject
        {
            ["model"] = pedido.Modelo,
            ["max_tokens"] = RegrasDoConsumo.SaidaPorPasso,
            ["stream"] = true,
            ["system"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = pedido.Instrucoes, ["cache_control"] = new JsonObject { ["type"] = "ephemeral" } }),
            ["messages"] = new JsonArray([.. pedido.Mensagens.Select(Mensagem)]),
        };
        if (pedido.Ferramentas.Count > 0)
        {
            corpo["tools"] = new JsonArray([.. pedido.Ferramentas.Select(f => (JsonNode)new JsonObject { ["name"] = f.Nome, ["description"] = f.Descricao, ["input_schema"] = JsonNode.Parse(f.Entrada.GetRawText()) })]);
            corpo["tool_choice"] = new JsonObject { ["type"] = pedido.UsarFerramentas ? "auto" : "none" };
        }

        return corpo;
    }

    private static JsonNode Mensagem(MensagemDoPasso mensagem) => mensagem switch
    {
        FalaDaPessoa f => new JsonObject { ["role"] = "user", ["content"] = f.Texto },
        FalaDoAssistente f => new JsonObject { ["role"] = "assistant", ["content"] = f.Texto },
        PassoAnterior p => new JsonObject { ["role"] = "assistant", ["content"] = JsonNode.Parse(p.Conteudo.GetRawText()) },
        ResultadosDeFerramentas r => new JsonObject
        {
            ["role"] = "user",
            ["content"] = new JsonArray([.. r.Resultados.Select(x => (JsonNode)new JsonObject { ["type"] = "tool_result", ["tool_use_id"] = x.ChamadaId, ["content"] = x.Conteudo, ["is_error"] = x.Erro })]),
        },
        _ => throw new ArgumentOutOfRangeException(nameof(mensagem)),
    };

    /// <summary>The answer as soon as its headers arrive; its body is read as it comes. Null: refused or out of reach.</summary>
    private async Task<(FalhaDoProvedor? Falha, HttpResponseMessage? Resposta)> AbrirAsync(string chave, JsonObject corpo, CancellationToken cancellationToken)
    {
        using var pedido = Pedido(HttpMethod.Post, Mensagens, chave, corpo);
        try
        {
            var resposta = await transporte.Http.SendAsync(pedido, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (resposta.IsSuccessStatusCode)
            {
                return (null, resposta);
            }

            using (resposta)
            {
                // Here a refused body is not about the model, which already answered when the key was saved.
                var falha = Falha(resposta.StatusCode, resposta.Content.Headers.ContentLength > 64 * 1024 ? default : await LerAsync(resposta, cancellationToken) ?? default);
                return (resposta.StatusCode == HttpStatusCode.BadRequest ? FalhaDoProvedor.Indisponivel : falha, null);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return (FalhaDoProvedor.Indisponivel, null);
        }
    }

    private static HttpRequestMessage Pedido(HttpMethod metodo, Uri endereco, string chave, object? corpo)
    {
        var pedido = new HttpRequestMessage(metodo, endereco) { Content = corpo is null ? null : JsonContent.Create(corpo) };
        pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", chave);
        pedido.Headers.Add("anthropic-version", Versao);
        return pedido;
    }

    private async Task<(FalhaDoProvedor? Falha, JsonElement Corpo)> EnviarAsync(HttpMethod metodo, Uri endereco, string chave, object? corpo, CancellationToken cancellationToken)
    {
        using var pedido = Pedido(metodo, endereco, chave, corpo);
        try
        {
            using var resposta = await transporte.Http.SendAsync(pedido, cancellationToken);
            var lido = await LerAsync(resposta, cancellationToken);
            return resposta.IsSuccessStatusCode ? (lido is null ? FalhaDoProvedor.Indisponivel : null, lido ?? default) : (Falha(resposta.StatusCode, lido ?? default), default);
        }
        catch (Exception ex) when (ex is HttpRequestException || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return (FalhaDoProvedor.Indisponivel, default); // no network, a refused redirect, an answer too large or too slow
        }
    }

    /// <summary>Null when it is not JSON (a proxy page, a cut answer).</summary>
    private static async Task<JsonElement?> LerAsync(HttpResponseMessage resposta, CancellationToken cancellationToken)
    {
        try
        {
            return await resposta.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static FalhaDoProvedor Falha(HttpStatusCode status, JsonElement corpo) => (int)status switch
    {
        401 => FalhaDoProvedor.ChaveRecusada,
        402 => FalhaDoProvedor.SemCredito,
        403 => FalhaDoProvedor.SemPermissao,
        // The monthly spend limit of the account also answers 429: waiting a minute does not help there.
        429 => Texto(Campo(Campo(corpo, "error"), "details"), "error_code") == "enforced_spend_limit_reached" ? FalhaDoProvedor.SemCredito : FalhaDoProvedor.MuitosPedidos,
        // Our own body is always the same, so a refusal of it is about this model with this account.
        400 or 404 => FalhaDoProvedor.ModeloRecusado,
        _ => FalhaDoProvedor.Indisponivel,
    };

    private static bool Cabe(string? texto) => texto is { Length: > 0 and <= RegrasDaChave.TamanhoDoModelo };

    private static JsonElement Campo(JsonElement de, string nome) => de.ValueKind == JsonValueKind.Object && de.TryGetProperty(nome, out var valor) ? valor : default;

    private static string? Texto(JsonElement de, string nome) => Campo(de, nome) is { ValueKind: JsonValueKind.String } valor ? valor.GetString() : null;

    private static long Numero(JsonElement de, string nome) => Campo(de, nome) is { ValueKind: JsonValueKind.Number } valor && valor.TryGetInt64(out var n) && n > 0 ? n : 0;

    /// <summary>
    /// Puts one streamed message back together. The text goes out as it comes; the whole content is kept block by block, unknown fields included, because a step that asks for tools must be sent back unchanged (the
    /// model's thinking is signed).
    /// </summary>
    private sealed class Montagem
    {
        private readonly SortedDictionary<int, JsonObject> _blocos = [];
        private readonly Dictionary<int, StringBuilder> _entradas = [];
        private string? _motivo;

        /// <summary>Null until the provider says it.</summary>
        public ConsumoDoPasso? Consumo { get; private set; }

        /// <summary>Null: nothing to say about this event.</summary>
        public ParteDoPasso? Ler(string dados)
        {
            using var documento = JsonDocument.Parse(dados);
            var evento = documento.RootElement;
            var indice = Campo(evento, "index") is { ValueKind: JsonValueKind.Number } n ? n.GetInt32() : -1;
            switch (Texto(evento, "type"))
            {
                case "ping":
                    return new SinalDeVida();
                case "message_start":
                    Contar(Campo(Campo(evento, "message"), "usage"));
                    return Consumo is null ? null : new ConsumoParcial(Consumo);
                case "content_block_start" when Campo(evento, "content_block") is { ValueKind: JsonValueKind.Object } bloco:
                    _blocos[indice] = JsonObject.Create(bloco.Clone())!;
                    return Texto(bloco, "type") == "text" && Texto(bloco, "text") is { Length: > 0 } comeco ? new PedacoDeTexto(comeco) : null;
                case "content_block_delta" when _blocos.TryGetValue(indice, out var aberto):
                    return Juntar(indice, aberto, Campo(evento, "delta"));
                case "message_delta":
                    _motivo = Texto(Campo(evento, "delta"), "stop_reason") ?? _motivo;
                    Contar(Campo(evento, "usage"));
                    return null;
                case "message_stop":
                    return Fim();
                case "error":
                    return FimDoPasso.PorFalha(Texto(Campo(evento, "error"), "type") switch
                    {
                        "rate_limit_error" => FalhaDoProvedor.MuitosPedidos,
                        "billing_error" => FalhaDoProvedor.SemCredito,
                        "authentication_error" => FalhaDoProvedor.ChaveRecusada,
                        "permission_error" => FalhaDoProvedor.SemPermissao,
                        _ => FalhaDoProvedor.Indisponivel,
                    });
                default:
                    return null;
            }
        }

        /// <summary>The counts are totals of the message so far, not additions, and the last event may bring only the output. <c>input_tokens</c> leaves out what was written to the cache or read from it.</summary>
        private void Contar(JsonElement uso)
        {
            if (uso.ValueKind != JsonValueKind.Object)
            {
                return;
            }

            var entrada = Numero(uso, "input_tokens") + Numero(uso, "cache_creation_input_tokens") + Numero(uso, "cache_read_input_tokens");
            Consumo = new ConsumoDoPasso(Math.Max(entrada, Consumo?.Entrada ?? 0), Math.Max(Numero(uso, "output_tokens"), Consumo?.Saida ?? 0));
        }

        private PedacoDeTexto? Juntar(int indice, JsonObject bloco, JsonElement delta)
        {
            switch (Texto(delta, "type"))
            {
                case "text_delta" when Texto(delta, "text") is { } texto:
                    bloco["text"] = bloco["text"]?.GetValue<string>() + texto;
                    return new PedacoDeTexto(texto);
                case "thinking_delta" when Texto(delta, "thinking") is { } pensado:
                    bloco["thinking"] = bloco["thinking"]?.GetValue<string>() + pensado;
                    return null;
                case "signature_delta" when Texto(delta, "signature") is { } assinatura:
                    bloco["signature"] = assinatura;
                    return null;
                case "input_json_delta" when Texto(delta, "partial_json") is { } pedaco:
                    if (!_entradas.TryGetValue(indice, out var entrada))
                    {
                        _entradas[indice] = entrada = new StringBuilder();
                    }

                    entrada.Append(pedaco);
                    return null;
                default:
                    return null;
            }
        }

        private FimDoPasso Fim()
        {
            foreach (var (indice, entrada) in _entradas)
            {
                _blocos[indice]["input"] = JsonNode.Parse(entrada.Length == 0 ? "{}" : entrada.ToString());
            }

            var motivo = _motivo switch
            {
                "tool_use" => MotivoDoFim.PedeFerramentas,
                "max_tokens" or "model_context_window_exceeded" => MotivoDoFim.Cortado,
                "refusal" => MotivoDoFim.Recusou,
                null => MotivoDoFim.Falhou,
                _ => MotivoDoFim.Terminou,
            };

            // An empty text block is refused when it is sent back.
            var conteudo = JsonSerializer.SerializeToElement(new JsonArray([.. _blocos.Values.Where(b => b["type"]?.GetValue<string>() != "text" || !string.IsNullOrEmpty(b["text"]?.GetValue<string>())).Select(b => b.DeepClone())]));
            var chamadas = motivo != MotivoDoFim.PedeFerramentas
                ? []
                : conteudo.EnumerateArray().Where(b => Texto(b, "type") == "tool_use").Select(b => new ChamadaDeFerramenta(Texto(b, "id") ?? "", Texto(b, "name") ?? "", Campo(b, "input"))).ToList();
            return new FimDoPasso(motivo, conteudo, chamadas, motivo == MotivoDoFim.Falhou ? FalhaDoProvedor.Indisponivel : null);
        }
    }
}

/// <summary>The one way out to the providers: no redirect, no cookie, short wait, small answers, and none of the request logging of the framework (which prints headers at Trace). The tests put a scripted provider here.</summary>
internal sealed class TransporteDosProvedores : IDisposable
{
    public TransporteDosProvedores(HttpMessageHandler handler)
    {
        Http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = 2 * 1024 * 1024 };
    }

    public HttpClient Http { get; }

    /// <summary>With nothing from the provider for this long, the person is told the assistant is still thinking.</summary>
    public TimeSpan Batimento { get; init; } = TimeSpan.FromSeconds(15);

    /// <summary>With nothing for this long, the connection is dead. Long, because OpenAI and Google say nothing while the model thinks.</summary>
    public TimeSpan Silencio { get; init; } = TimeSpan.FromMinutes(3);

    public static HttpMessageHandler Rede() => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, ConnectTimeout = TimeSpan.FromSeconds(5), PooledConnectionLifetime = TimeSpan.FromMinutes(5) };

    public void Dispose() => Http.Dispose();
}
