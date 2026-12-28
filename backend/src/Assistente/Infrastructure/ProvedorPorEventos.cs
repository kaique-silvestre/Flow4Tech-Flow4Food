using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Http.Json;
using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Flow4Tech.Assistente.Application;
using Flow4Tech.Assistente.Domain;

namespace Flow4Tech.Assistente.Infrastructure;

/// <summary>
/// What the providers that stream their answer as server-sent events have in common: one call, one read, one deadline. The provider says how its body, its refusals and its events look. The text of an error is never
/// kept, logged or shown: only its kind.
/// </summary>
internal abstract class ProvedorPorEventos(TransporteDosProvedores transporte)
{
    /// <summary>Room for the thinking of the model and the answer together.</summary>
    protected const int TamanhoDoPasso = RegrasDoConsumo.SaidaPorPasso;

    /// <summary>What a tool looks like in the check of a key: a model that takes no tools could never hold a conversation here.</summary>
    protected static readonly FerramentaOferecida FerramentaDeConferencia =
        new("conferir", "Não use.", JsonSerializer.SerializeToElement(new JsonObject { ["type"] = "object", ["properties"] = new JsonObject() }));

    /// <summary>Puts one streamed step back together.</summary>
    protected interface IMontagem
    {
        /// <summary>The spending the provider told so far, or null.</summary>
        ConsumoDoPasso? Consumo { get; }

        /// <summary>What one event says, in order. A <see cref="FimDoPasso"/> ends the step.</summary>
        IEnumerable<ParteDoPasso> Ler(JsonElement evento);

        /// <summary>The provider closed the connection without an event that ends the step.</summary>
        FimDoPasso Acabou();
    }

    /// <summary>Puts the key where the provider wants it, always a header.</summary>
    protected abstract void Identificar(HttpRequestMessage pedido, string chave);

    protected abstract FalhaDoProvedor Falha(HttpStatusCode status, JsonElement corpo);

    protected static JsonElement Campo(JsonElement de, string nome) => de.ValueKind == JsonValueKind.Object && de.TryGetProperty(nome, out var valor) ? valor : default;

    protected static string? Texto(JsonElement de, string nome) => Campo(de, nome) is { ValueKind: JsonValueKind.String } valor ? valor.GetString() : null;

    protected static long? Numero(JsonElement de, string nome) => Campo(de, nome) is { ValueKind: JsonValueKind.Number } valor && valor.TryGetInt64(out var numero) ? numero : null;

    protected static IEnumerable<JsonElement> Itens(JsonElement de, string nome) => Campo(de, nome) is { ValueKind: JsonValueKind.Array } lista ? lista.EnumerateArray() : [];

    protected static bool Cabe([NotNullWhen(true)] string? texto) => texto is { Length: > 0 and <= RegrasDaChave.TamanhoDoModelo };

    protected Task<(FalhaDoProvedor? Falha, JsonElement Corpo)> LerAsync(Uri endereco, string chave, CancellationToken cancellationToken) => EnviarAsync(HttpMethod.Get, endereco, chave, null, cancellationToken);

    protected async Task<FalhaDoProvedor?> ConferirAsync(Uri endereco, string chave, JsonObject corpo, CancellationToken cancellationToken) =>
        (await EnviarAsync(HttpMethod.Post, endereco, chave, corpo, cancellationToken)).Falha;

    protected async IAsyncEnumerable<ParteDoPasso> ReceberAsync(Uri endereco, string chave, JsonObject corpo, IMontagem montagem, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var (falha, resposta) = await AbrirAsync(endereco, chave, corpo, cancellationToken);
        if (resposta is null)
        {
            yield return FimDoPasso.PorFalha(falha ?? FalhaDoProvedor.Indisponivel);
            yield break;
        }

        using (resposta)
        {
            using var silencio = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            silencio.CancelAfter(transporte.Silencio);
            await using var eventos = EventosAsync(resposta, silencio.Token).GetAsyncEnumerator(silencio.Token);
            var proximo = eventos.MoveNextAsync().AsTask();
            try
            {
                while (true)
                {
                    await ((Task)proximo).WaitAsync(transporte.Batimento, cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                    if (!proximo.IsCompleted)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        yield return new SinalDeVida(); // these providers say nothing while the model thinks
                        continue;
                    }

                    IReadOnlyList<ParteDoPasso> partes;
                    try
                    {
                        partes = await proximo ? [.. montagem.Ler(eventos.Current)] : [montagem.Acabou()];
                        silencio.CancelAfter(transporte.Silencio);
                    }
                    catch (Exception ex) when (ex is IOException or HttpRequestException or JsonException or InvalidOperationException || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
                    {
                        partes = [FimDoPasso.PorFalha(FalhaDoProvedor.Indisponivel)]; // dropped, silent or nonsense
                    }

                    foreach (var parte in partes)
                    {
                        if (parte is FimDoPasso fim)
                        {
                            yield return fim with { Consumo = montagem.Consumo };
                            yield break;
                        }

                        yield return parte;
                    }

                    proximo = eventos.MoveNextAsync().AsTask();
                }
            }
            finally
            {
                // The person stopped while an event was on its way: a read must end before its reader is thrown away.
                await silencio.CancelAsync();
                await ((Task)proximo).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }
    }

    private static async IAsyncEnumerable<JsonElement> EventosAsync(HttpResponseMessage resposta, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var evento in SseParser.Create(await resposta.Content.ReadAsStreamAsync(cancellationToken)).EnumerateAsync(cancellationToken))
        {
            using var documento = JsonDocument.Parse(evento.Data);
            yield return documento.RootElement.Clone();
        }
    }

    /// <summary>The answer as soon as its headers arrive; its body is read as it comes. Null: refused or out of reach.</summary>
    private async Task<(FalhaDoProvedor? Falha, HttpResponseMessage? Resposta)> AbrirAsync(Uri endereco, string chave, JsonObject corpo, CancellationToken cancellationToken)
    {
        using var pedido = Pedido(HttpMethod.Post, endereco, chave, corpo);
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
                var falha = Falha(resposta.StatusCode, resposta.Content.Headers.ContentLength > 64 * 1024 ? default : await CorpoAsync(resposta, cancellationToken) ?? default);
                return (resposta.StatusCode == HttpStatusCode.BadRequest && falha == FalhaDoProvedor.ModeloRecusado ? FalhaDoProvedor.Indisponivel : falha, null);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return (FalhaDoProvedor.Indisponivel, null);
        }
    }

    private async Task<(FalhaDoProvedor? Falha, JsonElement Corpo)> EnviarAsync(HttpMethod metodo, Uri endereco, string chave, JsonObject? corpo, CancellationToken cancellationToken)
    {
        using var pedido = Pedido(metodo, endereco, chave, corpo);
        try
        {
            using var resposta = await transporte.Http.SendAsync(pedido, cancellationToken);
            var lido = await CorpoAsync(resposta, cancellationToken);
            return resposta.IsSuccessStatusCode ? (lido is null ? FalhaDoProvedor.Indisponivel : null, lido ?? default) : (Falha(resposta.StatusCode, lido ?? default), default);
        }
        catch (Exception ex) when (ex is HttpRequestException || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return (FalhaDoProvedor.Indisponivel, default); // no network, a refused redirect, an answer too large or too slow
        }
    }

    private HttpRequestMessage Pedido(HttpMethod metodo, Uri endereco, string chave, JsonObject? corpo)
    {
        var pedido = new HttpRequestMessage(metodo, endereco) { Content = corpo is null ? null : JsonContent.Create(corpo) };
        Identificar(pedido, chave);
        return pedido;
    }

    /// <summary>Null when it is not JSON (a proxy page, a cut answer).</summary>
    private static async Task<JsonElement?> CorpoAsync(HttpResponseMessage resposta, CancellationToken cancellationToken)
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
}
