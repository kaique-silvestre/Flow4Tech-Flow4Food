using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Flow4Tech.Assistente.Application;
using Flow4Tech.Assistente.Domain;

namespace Flow4Tech.Assistente.Infrastructure;

/// <summary>
/// The Anthropic API (docs read on 2026-12-28: Models list, Messages, Errors, Versioning). The address is a constant and redirects are refused, so the key only ever goes to it. Answers are read by field and unknown
/// ones are ignored; the text of an error is never kept, logged or shown: only its kind.
/// </summary>
internal sealed class ProvedorAnthropic(TransporteDosProvedores transporte) : IProvedorDeIa
{
    private const string Versao = "2026-10-21";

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

    private async Task<(FalhaDoProvedor? Falha, JsonElement Corpo)> EnviarAsync(HttpMethod metodo, Uri endereco, string chave, object? corpo, CancellationToken cancellationToken)
    {
        using var pedido = new HttpRequestMessage(metodo, endereco);
        pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", chave);
        pedido.Headers.Add("anthropic-version", Versao);
        pedido.Content = corpo is null ? null : JsonContent.Create(corpo);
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
}

/// <summary>The one way out to the providers: no redirect, no cookie, short wait, small answers, and none of the request logging of the framework (which prints headers at Trace). The tests put a scripted provider here.</summary>
internal sealed class TransporteDosProvedores : IDisposable
{
    public TransporteDosProvedores(HttpMessageHandler handler)
    {
        Http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = 2 * 1024 * 1024 };
    }

    public HttpClient Http { get; }

    public static HttpMessageHandler Rede() => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, ConnectTimeout = TimeSpan.FromSeconds(5), PooledConnectionLifetime = TimeSpan.FromMinutes(5) };

    public void Dispose() => Http.Dispose();
}
