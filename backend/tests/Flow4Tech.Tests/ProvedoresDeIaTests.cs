using System.IO.Pipelines;
using System.Net;
using System.Text;
using System.Text.Json;
using Flow4Tech.Assistente.Application;
using Flow4Tech.Assistente.Infrastructure;

namespace Flow4Tech.Tests;

/// <summary>What each provider says on the wire, as its documentation describes it.</summary>
internal abstract class FalaDoProvedor
{
    public static FalaDoProvedor De(string id) => id switch
    {
        "anthropic" => new FalaDaAnthropic(),
        "openai" => new FalaDaOpenAi(),
        _ => new FalaDoGoogle(),
    };

    public abstract string Host { get; }

    public abstract string Modelo { get; }

    public abstract IProvedorDeIa Criar(TransporteDosProvedores transporte);

    public abstract string? ChaveEm(HttpRequestMessage pedido);

    public abstract object Modelos();

    /// <summary>The events of an answer in words, the last one with the spending (120 in, 30 out).</summary>
    public abstract string[] Fala(params string[] pedacos);

    /// <summary>The events of a step that says something and asks for the screen "DRE", with the signed thinking of the model.</summary>
    public abstract string[] PedeTela(string antes);

    public abstract string[] Recusa();

    public abstract string[] Corta(string pedaco);

    public abstract string ErroNoMeio();

    public abstract object ErroDeLimite();

    /// <summary>What went back of the step before, its proof of thinking, the result and its reference.</summary>
    public abstract (string Assinatura, string Resultado, string Referencia) Volta(JsonElement corpo);

    public abstract bool PodeUsarFerramentas(JsonElement corpo);

    protected static string Dados(object evento) => $"data: {JsonSerializer.Serialize(evento)}\n\n";
}

internal sealed class FalaDaAnthropic : FalaDoProvedor
{
    public override string Host => "api.anthropic.com";

    public override string Modelo => ProvedorSimulado.Opus;

    public override IProvedorDeIa Criar(TransporteDosProvedores transporte) => new ProvedorAnthropic(transporte);

    public override string? ChaveEm(HttpRequestMessage pedido) => pedido.Headers.Authorization?.Parameter;

    public override object Modelos() => new { data = new[] { new { type = "model", id = Modelo, display_name = "Claude Opus 5.6" } } };

    public override string[] Fala(params string[] pedacos) => [Inicio(), Bloco(0, new { type = "text", text = "" }), .. pedacos.Select(p => Delta(0, new { type = "text_delta", text = p })), .. Final("end_turn")];

    public override string[] PedeTela(string antes) =>
    [
        Inicio(),
        Bloco(0, new { type = "thinking", thinking = "", signature = "" }),
        Delta(0, new { type = "signature_delta", signature = "assinatura-1" }),
        Bloco(1, new { type = "text", text = "" }),
        Delta(1, new { type = "text_delta", text = antes }),
        Bloco(2, new { type = "tool_use", id = "ref-1", name = "abrir_tela", input = new { } }),
        Delta(2, new { type = "input_json_delta", partial_json = "{\"tela\":" }),
        Delta(2, new { type = "input_json_delta", partial_json = "\"DRE\"}" }),
        .. Final("tool_use"),
    ];

    public override string[] Recusa() => [Inicio(), .. Final("refusal")];

    public override string[] Corta(string pedaco) => [Inicio(), Bloco(0, new { type = "text", text = "" }), Delta(0, new { type = "text_delta", text = pedaco }), .. Final("max_tokens")];

    public override string ErroNoMeio() => Dados(new { type = "error", error = new { type = "rate_limit_error", message = "segredo do provedor" } });

    public override object ErroDeLimite() => new { type = "error", error = new { type = "rate_limit_error", message = "segredo do provedor" } };

    public override (string Assinatura, string Resultado, string Referencia) Volta(JsonElement corpo)
    {
        var mensagens = corpo.GetProperty("messages");
        var resultado = mensagens[2].GetProperty("content")[0];
        return (mensagens[1].GetProperty("content")[0].GetProperty("signature").GetString()!, resultado.GetProperty("content").GetString()!, resultado.GetProperty("tool_use_id").GetString()!);
    }

    public override bool PodeUsarFerramentas(JsonElement corpo) => corpo.GetProperty("tool_choice").GetProperty("type").GetString() == "auto";

    private static string Inicio() => Dados(new { type = "message_start", message = new { usage = new { input_tokens = 20, cache_read_input_tokens = 100 } } });

    private static string Bloco(int index, object content_block) => Dados(new { type = "content_block_start", index, content_block });

    private static string Delta(int index, object delta) => Dados(new { type = "content_block_delta", index, delta });

    private static string[] Final(string motivo) => [Dados(new { type = "message_delta", delta = new { stop_reason = motivo }, usage = new { output_tokens = 30 } }), Dados(new { type = "message_stop" })];
}

internal sealed class FalaDaOpenAi : FalaDoProvedor
{
    private static readonly object Uso = new { input_tokens = 120, input_tokens_details = new { cached_tokens = 100 }, output_tokens = 30, output_tokens_details = new { reasoning_tokens = 20 }, total_tokens = 150 };

    public override string Host => "api.openai.com";

    public override string Modelo => "gpt-6.2-sol";

    public override IProvedorDeIa Criar(TransporteDosProvedores transporte) => new ProvedorOpenAi(transporte);

    public override string? ChaveEm(HttpRequestMessage pedido) => pedido.Headers.Authorization?.Parameter;

    public override object Modelos() => new
    {
        @object = "list",
        data = new[]
        {
            new { id = "gpt-5.4", @object = "model", created = 100, owned_by = "openai" },
            new { id = "text-embedding-3-large", @object = "model", created = 400, owned_by = "openai" },
            new { id = "gpt-4o-mini-tts", @object = "model", created = 500, owned_by = "openai" },
            new { id = Modelo, @object = "model", created = 300, owned_by = "openai" },
        },
    };

    public override string[] Fala(params string[] pedacos) =>
    [
        Dados(new { type = "response.created", response = new { id = "resp_1", status = "in_progress" } }),
        .. pedacos.Select(p => Texto("msg_1", 0, p)),
        Dados(new { type = "response.output_item.done", output_index = 0, item = new { type = "message", id = "msg_1", role = "assistant", content = new[] { new { type = "output_text", text = string.Concat(pedacos) } } } }),
        Final(),
    ];

    public override string[] PedeTela(string antes) =>
    [
        Dados(new { type = "response.created", response = new { id = "resp_1", status = "in_progress" } }),
        Dados(new { type = "response.output_item.done", output_index = 0, item = new { type = "reasoning", id = "rs_1", summary = Array.Empty<object>(), encrypted_content = "assinatura-1" } }),
        Texto("msg_1", 1, antes),
        Dados(new { type = "response.output_item.done", output_index = 1, item = new { type = "message", id = "msg_1", role = "assistant", content = new[] { new { type = "output_text", text = antes } } } }),
        Dados(new { type = "response.function_call_arguments.delta", output_index = 2, item_id = "fc_1", delta = "{\"tela\":" }),
        Dados(new { type = "response.output_item.done", output_index = 2, item = new { type = "function_call", id = "fc_1", call_id = "ref-1", name = "abrir_tela", arguments = """{"tela":"DRE"}""", status = "completed" } }),
        Final(),
    ];

    public override string[] Recusa() => [Dados(new { type = "response.refusal.delta", item_id = "msg_1", output_index = 0, content_index = 0, delta = "Não posso" }), Final()];

    public override string[] Corta(string pedaco) =>
        [Texto("msg_1", 0, pedaco), Dados(new { type = "response.incomplete", response = new { status = "incomplete", incomplete_details = new { reason = "max_output_tokens" }, usage = Uso } })];

    public override string ErroNoMeio() => Dados(new { type = "error", code = "rate_limit_exceeded", message = "segredo do provedor", param = (string?)null, sequence_number = 9 });

    public override object ErroDeLimite() => new { error = new { type = "requests", code = "rate_limit_exceeded", message = "segredo do provedor", param = (string?)null } };

    public override (string Assinatura, string Resultado, string Referencia) Volta(JsonElement corpo)
    {
        var itens = corpo.GetProperty("input");
        Assert.Equal("ref-1", itens[3].GetProperty("call_id").GetString());
        return (itens[1].GetProperty("encrypted_content").GetString()!, itens[4].GetProperty("output").GetString()!, itens[4].GetProperty("call_id").GetString()!);
    }

    public override bool PodeUsarFerramentas(JsonElement corpo) => corpo.GetProperty("tool_choice").GetString() == "auto";

    public static string Texto(string item, int indice, string pedaco) => Dados(new { type = "response.output_text.delta", item_id = item, output_index = indice, content_index = 0, delta = pedaco, sequence_number = 1 });

    public static string Final() => Dados(new { type = "response.completed", response = new { id = "resp_1", status = "completed", usage = Uso } });
}

internal sealed class FalaDoGoogle : FalaDoProvedor
{
    public override string Host => "generativelanguage.googleapis.com";

    public override string Modelo => "gemini-3.8-flash";

    public override IProvedorDeIa Criar(TransporteDosProvedores transporte) => new ProvedorGoogle(transporte);

    public override string? ChaveEm(HttpRequestMessage pedido) => pedido.Headers.TryGetValues("x-goog-api-key", out var v) ? v.Single() : null;

    public override object Modelos() => new
    {
        models = new[]
        {
            new { name = "models/" + Modelo, displayName = "Gemini 3.8 Flash", outputTokenLimit = 65536, supportedGenerationMethods = new[] { "generateContent", "countTokens" } },
            new { name = "models/gemini-3.1-flash-tts", displayName = "Voz", outputTokenLimit = 16384, supportedGenerationMethods = new[] { "generateContent" } },
            new { name = "models/gemini-curto", displayName = "Curto", outputTokenLimit = 8192, supportedGenerationMethods = new[] { "generateContent" } },
            new { name = "models/gemini-embedding-2", displayName = "Vetores", outputTokenLimit = 65536, supportedGenerationMethods = new[] { "embedContent" } },
        },
    };

    public override string[] Fala(params string[] pedacos) => [.. pedacos.Select(p => Pedaco(null, 5, new { text = p })), Pedaco("STOP", 30, new { text = "", thoughtSignature = "assinatura-1" })];

    public override string[] PedeTela(string antes) =>
    [
        Pedaco(null, 5, new { text = antes }),
        Pedaco(null, 20, new { functionCall = new { id = "ref-1", name = "abrir_tela", args = new { tela = "DRE" } }, thoughtSignature = "assinatura-1" }),
        Pedaco("STOP", 30, new { text = "" }),
    ];

    public override string[] Recusa() => [Dados(new { promptFeedback = new { blockReason = "PROHIBITED_CONTENT" }, usageMetadata = new { promptTokenCount = 120 } })];

    public override string[] Corta(string pedaco) => [Pedaco("MAX_TOKENS", 30, new { text = pedaco })];

    public override string ErroNoMeio() => Dados(new { error = new { code = 429, message = "segredo do provedor", status = "RESOURCE_EXHAUSTED" } });

    public override object ErroDeLimite() => new { error = new { code = 429, message = "segredo do provedor", status = "RESOURCE_EXHAUSTED" } };

    public override (string Assinatura, string Resultado, string Referencia) Volta(JsonElement corpo)
    {
        var conteudos = corpo.GetProperty("contents");
        Assert.Equal(["user", "model", "user"], conteudos.EnumerateArray().Select(c => c.GetProperty("role").GetString()));
        var chamada = conteudos[1].GetProperty("parts")[1];
        Assert.Equal("DRE", chamada.GetProperty("functionCall").GetProperty("args").GetProperty("tela").GetString());
        var resultado = conteudos[2].GetProperty("parts")[0].GetProperty("functionResponse");
        Assert.Equal("abrir_tela", resultado.GetProperty("name").GetString());
        return (chamada.GetProperty("thoughtSignature").GetString()!, resultado.GetProperty("response").GetProperty("output").GetString()!, resultado.GetProperty("id").GetString()!);
    }

    public override bool PodeUsarFerramentas(JsonElement corpo) => corpo.GetProperty("toolConfig").GetProperty("functionCallingConfig").GetProperty("mode").GetString() == "AUTO";

    /// <summary><paramref name="saida"/>: the total written so far, twenty of it thinking once it gets there.</summary>
    public static string Pedaco(string? motivo, int saida, params object[] partes)
    {
        var pensado = saida >= 20 ? 20 : 0;
        return Dados(new
        {
            candidates = new[] { new { content = new { role = "model", parts = partes }, finishReason = motivo, index = 0 } },
            usageMetadata = new { promptTokenCount = 120, cachedContentTokenCount = 100, candidatesTokenCount = saida - pensado, thoughtsTokenCount = pensado },
        });
    }
}

/// <summary>
/// F4-0378: one contract for every AI provider, on the real adapters with a scripted network. The answer in pieces, a tool and its result, refusals, a slow provider, a dropped connection and the spending. No test calls
/// a real provider.
/// </summary>
public sealed class ProvedoresDeIaTests
{
    private const string Chave = "chave-de-mentira-para-teste-AbCdEf-1234";

    private static readonly FerramentaOferecida Ferramenta = new(
        "abrir_tela", "Abre uma tela.", JsonDocument.Parse("""{"type":"object","properties":{"tela":{"type":"string","enum":["DRE"]}},"required":["tela"],"additionalProperties":false}""").RootElement);

    private sealed class Rede(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        public List<(HttpRequestMessage Pedido, string Corpo)> Pedidos { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Pedidos.Add((request, request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken)));
            return responder(request);
        }
    }

    // ---- the key and the models ----

    [Theory]
    [InlineData("anthropic")]
    [InlineData("openai")]
    [InlineData("google")]
    public async Task It_lists_the_models_that_talk_and_checks_one_with_the_key_only_in_a_header(string id)
    {
        var fala = FalaDoProvedor.De(id);
        using var rede = new Rede(r => ProvedorSimulado.Json(HttpStatusCode.OK, r.Method == HttpMethod.Get ? fala.Modelos() : new { ok = true }));
        using var transporte = new TransporteDosProvedores(rede);
        var provedor = fala.Criar(transporte);

        var lista = await provedor.ListarModelosAsync(Chave, CancellationToken.None);
        Assert.Null(lista.Falha);
        Assert.Equal(fala.Modelo, lista.Modelos[0].Id);
        Assert.Equal(id == "openai" ? [fala.Modelo, "gpt-5.4"] : [fala.Modelo], lista.Modelos.Select(m => m.Id));
        Assert.Null(await provedor.ConferirAsync(Chave, fala.Modelo, CancellationToken.None));

        Assert.Equal(id, provedor.Id);
        Assert.All(rede.Pedidos, p =>
        {
            Assert.Equal(("https", fala.Host, Chave), (p.Pedido.RequestUri!.Scheme, p.Pedido.RequestUri.Host, fala.ChaveEm(p.Pedido)));
            Assert.DoesNotContain(Chave, p.Pedido.RequestUri + p.Corpo, StringComparison.Ordinal);
        });
        Assert.Contains("Oi", rede.Pedidos[1].Corpo, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("openai", 401, "invalid_api_key", FalhaDoProvedor.ChaveRecusada)]
    [InlineData("openai", 403, null, FalhaDoProvedor.SemPermissao)]
    [InlineData("openai", 404, "model_not_found", FalhaDoProvedor.ModeloRecusado)]
    [InlineData("openai", 400, "unsupported_parameter", FalhaDoProvedor.ModeloRecusado)]
    [InlineData("openai", 429, "rate_limit_exceeded", FalhaDoProvedor.MuitosPedidos)]
    [InlineData("openai", 429, "slow_down", FalhaDoProvedor.MuitosPedidos)]
    [InlineData("openai", 429, "credit_balance_exhausted", FalhaDoProvedor.SemCredito)]
    [InlineData("openai", 429, "project_spend_limit_exceeded", FalhaDoProvedor.SemCredito)]
    [InlineData("openai", 429, "insufficient_quota", FalhaDoProvedor.SemCredito)]
    [InlineData("openai", 503, "server_is_overloaded", FalhaDoProvedor.Indisponivel)]
    [InlineData("openai", 302, null, FalhaDoProvedor.Indisponivel)]
    [InlineData("google", 400, "API_KEY_INVALID", FalhaDoProvedor.ChaveRecusada)]
    [InlineData("google", 400, "FAILED_PRECONDITION", FalhaDoProvedor.SemCredito)]
    [InlineData("google", 400, "INVALID_ARGUMENT", FalhaDoProvedor.ModeloRecusado)]
    [InlineData("google", 401, null, FalhaDoProvedor.ChaveRecusada)]
    [InlineData("google", 402, "RESOURCE_EXHAUSTED", FalhaDoProvedor.SemCredito)]
    [InlineData("google", 403, "PERMISSION_DENIED", FalhaDoProvedor.SemPermissao)]
    [InlineData("google", 404, "NOT_FOUND", FalhaDoProvedor.ModeloRecusado)]
    [InlineData("google", 429, "RESOURCE_EXHAUSTED", FalhaDoProvedor.MuitosPedidos)]
    [InlineData("google", 503, "UNAVAILABLE", FalhaDoProvedor.Indisponivel)]
    public async Task Each_refusal_has_one_plain_meaning_when_checking_and_when_talking(string id, int status, string? codigo, FalhaDoProvedor esperada)
    {
        var fala = FalaDoProvedor.De(id);
        using var rede = new Rede(_ => ProvedorSimulado.Json((HttpStatusCode)status, id == "openai"
            ? new { error = new { type = "x", code = codigo, message = "segredo do provedor" } }
            : new { error = new { code = status, status = codigo, message = "segredo do provedor", details = new object[] { new { locale = "pt" }, new { reason = codigo } } } }));
        using var transporte = new TransporteDosProvedores(rede);
        var provedor = fala.Criar(transporte);
        Assert.Equal(esperada, (await provedor.ListarModelosAsync(Chave, CancellationToken.None)).Falha);
        Assert.Equal(esperada, await provedor.ConferirAsync(Chave, fala.Modelo, CancellationToken.None));

        // Talking, a body that is refused is no longer about the model: it answered when the key was saved.
        var fim = Assert.IsType<FimDoPasso>(Assert.Single(await ConversarAsync(provedor, Pedido(fala, new FalaDaPessoa("oi")))));
        Assert.Equal(status == 400 && esperada == FalhaDoProvedor.ModeloRecusado ? FalhaDoProvedor.Indisponivel : esperada, fim.Falha);
        Assert.Null(fim.Consumo);
    }

    // ---- the answer ----

    [Theory]
    [InlineData("anthropic")]
    [InlineData("openai")]
    [InlineData("google")]
    public async Task The_answer_comes_in_pieces_with_the_past_in_plain_text(string id)
    {
        var fala = FalaDoProvedor.De(id);
        using var rede = new Rede(_ => Sse(fala.Fala("Abra o", " Caixa.")));
        using var transporte = new TransporteDosProvedores(rede);

        // The past says nothing of who wrote it: a conversation begun with one provider goes on with another.
        var partes = await ConversarAsync(fala.Criar(transporte), Pedido(fala, new FalaDaPessoa("primeira"), new FalaDoAssistente("de outro provedor"), new FalaDaPessoa("segunda")));
        Assert.Equal(["Abra o", " Caixa."], partes.OfType<PedacoDeTexto>().Select(p => p.Texto));
        Assert.Equal(MotivoDoFim.Terminou, Fim(partes).Motivo);

        var corpo = JsonDocument.Parse(rede.Pedidos[0].Corpo).RootElement;
        Assert.True(fala.PodeUsarFerramentas(corpo));
        var texto = corpo.GetRawText();
        Assert.Contains("INSTRUCOES", texto, StringComparison.Ordinal);
        Assert.True(texto.IndexOf("primeira", StringComparison.Ordinal) < texto.IndexOf("de outro provedor", StringComparison.Ordinal));
        Assert.True(texto.IndexOf("de outro provedor", StringComparison.Ordinal) < texto.IndexOf("segunda", StringComparison.Ordinal));
        if (id != "anthropic")
        {
            Assert.False(corpo.GetProperty("store").GetBoolean()); // both keep what they get unless told not to
        }
    }

    [Theory]
    [InlineData("anthropic")]
    [InlineData("openai")]
    [InlineData("google")]
    public async Task A_tool_is_asked_for_and_its_result_goes_back_with_the_step_unchanged(string id)
    {
        var fala = FalaDoProvedor.De(id);
        var passos = new Queue<string[]>([fala.PedeTela("Vou te levar."), fala.Fala("Pronto.")]);
        using var rede = new Rede(_ => Sse(passos.Dequeue()));
        using var transporte = new TransporteDosProvedores(rede);
        var provedor = fala.Criar(transporte);

        var partes = await ConversarAsync(provedor, Pedido(fala, new FalaDaPessoa("DRE")));
        Assert.Equal("Vou te levar.", Assert.Single(partes.OfType<PedacoDeTexto>()).Texto);
        var fim = Fim(partes);
        Assert.Equal(MotivoDoFim.PedeFerramentas, fim.Motivo);
        var chamada = Assert.Single(fim.Chamadas);
        Assert.Equal(("ref-1", "abrir_tela", "DRE"), (chamada.Id, chamada.Nome, chamada.Entrada.GetProperty("tela").GetString()));

        var volta = Pedido(fala, new FalaDaPessoa("DRE"), new PassoAnterior(fim.Conteudo), new ResultadosDeFerramentas([new ResultadoEnviado(chamada.Id, """{"dados":"ok"}""", Erro: false)]));
        Assert.Equal(MotivoDoFim.Terminou, Fim(await ConversarAsync(provedor, volta with { UsarFerramentas = false })).Motivo);
        var corpo = JsonDocument.Parse(rede.Pedidos[1].Corpo).RootElement;
        Assert.Equal(("assinatura-1", """{"dados":"ok"}""", "ref-1"), fala.Volta(corpo));
        Assert.False(fala.PodeUsarFerramentas(corpo));
    }

    [Theory]
    [InlineData("anthropic")]
    [InlineData("openai")]
    [InlineData("google")]
    public async Task What_goes_wrong_in_the_middle_keeps_the_beginning_and_has_a_plain_reason(string id)
    {
        var fala = FalaDoProvedor.De(id);
        var comeco = fala.Fala("Começo", "?")[..^(id == "anthropic" ? 3 : id == "openai" ? 3 : 2)];
        foreach (var (eventos, texto, motivo, falha) in new (string[], string, MotivoDoFim, FalhaDoProvedor?)[]
        {
            (comeco, "Começo", MotivoDoFim.Falhou, FalhaDoProvedor.Indisponivel), // dropped
            ([.. comeco, "data: <html>\n\n"], "Começo", MotivoDoFim.Falhou, FalhaDoProvedor.Indisponivel),
            ([.. comeco, fala.ErroNoMeio()], "Começo", MotivoDoFim.Falhou, FalhaDoProvedor.MuitosPedidos),
            (fala.Corta("Começo"), "Começo", MotivoDoFim.Cortado, null),
            (fala.Recusa(), "", MotivoDoFim.Recusou, null),
        })
        {
            using var rede = new Rede(_ => Sse(eventos));
            using var transporte = new TransporteDosProvedores(rede);
            var partes = await ConversarAsync(fala.Criar(transporte), Pedido(fala, new FalaDaPessoa("oi")));
            Assert.Equal((texto, motivo, falha), (string.Concat(partes.OfType<PedacoDeTexto>().Select(p => p.Texto)), Fim(partes).Motivo, Fim(partes).Falha));
        }

        using var limite = new Rede(_ => ProvedorSimulado.Json(HttpStatusCode.TooManyRequests, fala.ErroDeLimite()));
        using var comLimite = new TransporteDosProvedores(limite);
        Assert.Equal(FalhaDoProvedor.MuitosPedidos, Fim(await ConversarAsync(fala.Criar(comLimite), Pedido(fala, new FalaDaPessoa("oi")))).Falha);

        using var semRede = new Rede(_ => throw new HttpRequestException("sem rede"));
        using var fora = new TransporteDosProvedores(semRede);
        Assert.Equal(FalhaDoProvedor.Indisponivel, Fim(await ConversarAsync(fala.Criar(fora), Pedido(fala, new FalaDaPessoa("oi")))).Falha);
    }

    // ---- slow, silent and stopped (these two say nothing while the model thinks; Anthropic sends its own pings) ----

    [Theory]
    [InlineData("openai")]
    [InlineData("google")]
    public async Task While_the_provider_thinks_in_silence_there_are_signs_of_life_and_the_answer_still_comes(string id)
    {
        var fala = FalaDoProvedor.De(id);
        var cano = new Pipe();
        using var rede = new Rede(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(cano.Reader.AsStream()) });
        using var transporte = new TransporteDosProvedores(rede) { Batimento = TimeSpan.FromMilliseconds(20) };
        var sinais = 0;
        var texto = "";
        await foreach (var parte in fala.Criar(transporte).ConversarAsync(Chave, Pedido(fala, new FalaDaPessoa("oi")), CancellationToken.None))
        {
            if (parte is SinalDeVida && ++sinais == 3)
            {
                await cano.Writer.WriteAsync(Encoding.UTF8.GetBytes(string.Concat(fala.Fala("Pronto."))));
                await cano.Writer.CompleteAsync();
            }

            texto += (parte as PedacoDeTexto)?.Texto;
        }

        Assert.True(sinais >= 3);
        Assert.Equal("Pronto.", texto);
    }

    [Theory]
    [InlineData("openai")]
    [InlineData("google")]
    public async Task A_provider_silent_for_too_long_is_out_and_a_person_who_stops_is_not_kept_waiting(string id)
    {
        var fala = FalaDoProvedor.De(id);
        using var rede = new Rede(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new Pipe().Reader.AsStream()) });
        using var mudo = new TransporteDosProvedores(rede) { Silencio = TimeSpan.FromMilliseconds(100) };
        Assert.Equal(FalhaDoProvedor.Indisponivel, Fim(await ConversarAsync(fala.Criar(mudo), Pedido(fala, new FalaDaPessoa("oi")))).Falha);

        using var transporte = new TransporteDosProvedores(rede) { Batimento = TimeSpan.FromMilliseconds(20) };
        await foreach (var parte in fala.Criar(transporte).ConversarAsync(Chave, Pedido(fala, new FalaDaPessoa("oi")), CancellationToken.None))
        {
            Assert.IsType<SinalDeVida>(parte);
            break; // leaving with a read under way must not hang
        }

        using var parar = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ConversarAsync(fala.Criar(transporte), Pedido(fala, new FalaDaPessoa("oi")), parar.Token));
    }

    // ---- the spending ----

    [Theory]
    [InlineData("anthropic")]
    [InlineData("openai")]
    [InlineData("google")]
    public async Task The_spending_counts_the_cache_and_the_thinking_also_when_it_is_cut(string id)
    {
        var fala = FalaDoProvedor.De(id);
        foreach (var eventos in new[] { fala.Fala("a", "b"), fala.PedeTela("a"), fala.Corta("a") })
        {
            using var rede = new Rede(_ => Sse(eventos));
            using var transporte = new TransporteDosProvedores(rede);
            var partes = await ConversarAsync(fala.Criar(transporte), Pedido(fala, new FalaDaPessoa("oi")));
            Assert.Equal(new ConsumoDoPasso(120, 30), Fim(partes).Consumo);
            Assert.Equal(id switch { "anthropic" => new ConsumoDoPasso(120, 0), "google" => new ConsumoDoPasso(120, 30), _ => null }, partes.OfType<ConsumoParcial>().LastOrDefault()?.Consumo);
        }
    }

    [Fact]
    public async Task Google_dropped_in_the_middle_still_tells_what_was_spent()
    {
        using var rede = new Rede(_ => Sse([FalaDoGoogle.Pedaco(null, 5, new { text = "a" })]));
        using var transporte = new TransporteDosProvedores(rede);
        var fim = Fim(await ConversarAsync(new ProvedorGoogle(transporte), Pedido(new FalaDoGoogle(), new FalaDaPessoa("oi"))));
        Assert.Equal((FalhaDoProvedor.Indisponivel, new ConsumoDoPasso(120, 5)), (fim.Falha, fim.Consumo));
    }

    // ---- what only one of them does ----

    [Fact]
    public async Task Google_two_calls_without_an_id_get_their_results_in_place_and_an_error_says_so()
    {
        var fala = new FalaDoGoogle();
        var passos = new Queue<string[]>(
        [
            [FalaDoGoogle.Pedaco("STOP", 30, new { text = "pensando", thought = true }, new { functionCall = new { name = "um", args = new { } }, thoughtSignature = "s" }, new { functionCall = new { name = "dois" } })],
            fala.Fala("ok"),
        ]);
        using var rede = new Rede(_ => Sse(passos.Dequeue()));
        using var transporte = new TransporteDosProvedores(rede);
        var provedor = new ProvedorGoogle(transporte);
        var partes = await ConversarAsync(provedor, Pedido(fala, new FalaDaPessoa("oi")));
        Assert.Empty(partes.OfType<PedacoDeTexto>()); // its thoughts are not the answer
        var fim = Fim(partes);
        Assert.Equal(["um", "dois"], fim.Chamadas.Select(c => c.Nome));

        await ConversarAsync(provedor, Pedido(fala, new FalaDaPessoa("oi"), new PassoAnterior(fim.Conteudo), new ResultadosDeFerramentas([new(fim.Chamadas[0].Id, "a", false), new(fim.Chamadas[1].Id, "b", true)])));
        var respostas = JsonDocument.Parse(rede.Pedidos[1].Corpo).RootElement.GetProperty("contents")[2].GetProperty("parts").EnumerateArray().Select(p => p.GetProperty("functionResponse").GetRawText());
        Assert.Equal(["""{"name":"um","response":{"output":"a"}}""", """{"name":"dois","response":{"error":"b"}}"""], respostas);
    }

    [Fact]
    public async Task OpenAI_two_messages_are_two_paragraphs_and_nonsense_arguments_do_not_break_the_answer()
    {
        var fala = new FalaDaOpenAi();
        using var rede = new Rede(_ => Sse(
        [
            FalaDaOpenAi.Texto("msg_1", 0, "Um"),
            FalaDaOpenAi.Texto("msg_1", 0, " só."),
            FalaDaOpenAi.Texto("msg_2", 1, "Dois."),
            """data: {"type":"response.output_item.done","output_index":2,"item":{"type":"function_call","call_id":"c","name":"abrir_tela","arguments":"{tela"}}""" + "\n\n",
            FalaDaOpenAi.Final(),
        ]));
        using var transporte = new TransporteDosProvedores(rede);
        var partes = await ConversarAsync(new ProvedorOpenAi(transporte), Pedido(fala, new FalaDaPessoa("oi")));
        Assert.Equal("Um só.\n\nDois.", string.Concat(partes.OfType<PedacoDeTexto>().Select(p => p.Texto)));
        Assert.Equal(JsonValueKind.Undefined, Assert.Single(Fim(partes).Chamadas).Entrada.ValueKind);
    }

    // ---- support ----

    private static PassoPedido Pedido(FalaDoProvedor fala, params MensagemDoPasso[] mensagens) => new(fala.Modelo, "INSTRUCOES", [Ferramenta], UsarFerramentas: true, mensagens);

    private static HttpResponseMessage Sse(string[] eventos) => new(HttpStatusCode.OK) { Content = new StringContent(string.Concat(eventos), Encoding.UTF8, "text/event-stream") };

    private static FimDoPasso Fim(List<ParteDoPasso> partes)
    {
        Assert.Single(partes.OfType<FimDoPasso>());
        return Assert.IsType<FimDoPasso>(partes[^1]);
    }

    private static async Task<List<ParteDoPasso>> ConversarAsync(IProvedorDeIa provedor, PassoPedido pedido, CancellationToken cancellationToken = default)
    {
        var partes = new List<ParteDoPasso>();
        await foreach (var parte in provedor.ConversarAsync(Chave, pedido, cancellationToken))
        {
            partes.Add(parte);
        }

        return partes;
    }
}
