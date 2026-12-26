using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Flow4Tech.Carga;

/// <summary>One signed-in person of a scenario: a real login, repeated a minute before the access token expires. Every call returns the parsed body and throws on a status the caller did not expect.</summary>
internal sealed class ClienteDaApi(HttpClient http, object credencial) : IDisposable
{
    private readonly SemaphoreSlim _entrada = new(1, 1);
    private string _token = "";
    private DateTimeOffset _renovarEm = DateTimeOffset.MinValue;

    public void Dispose() => _entrada.Dispose();

    public async Task<JsonElement> ObterAsync(string caminho, CancellationToken cancelamento) => await PedirAsync(HttpMethod.Get, caminho, null, cancelamento);

    public async Task<JsonElement> EnviarAsync(HttpMethod metodo, string caminho, object? corpo, CancellationToken cancelamento) => await PedirAsync(metodo, caminho, corpo, cancelamento);

    /// <summary>The status code only, for the calls whose refusal is part of the scenario.</summary>
    public async Task<int> TentarAsync(HttpMethod metodo, string caminho, object? corpo, CancellationToken cancelamento)
    {
        using var pedido = await PedidoAsync(metodo, caminho, corpo, cancelamento);
        using var resposta = await http.SendAsync(pedido, cancelamento);
        return (int)resposta.StatusCode;
    }

    /// <summary>Reads a server-sent stream until it ends or <paramref name="cancelamento"/> fires: (event name, data) of each event.</summary>
    public async IAsyncEnumerable<(string Evento, JsonElement Dados)> OuvirAsync(string caminho, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancelamento)
    {
        using var pedido = await PedidoAsync(HttpMethod.Get, caminho, null, cancelamento);
        using var resposta = await http.SendAsync(pedido, HttpCompletionOption.ResponseHeadersRead, cancelamento);
        _ = resposta.EnsureSuccessStatusCode();
        using var leitor = new StreamReader(await resposta.Content.ReadAsStreamAsync(cancelamento));
        var evento = "";
        while (await leitor.ReadLineAsync(cancelamento) is { } linha)
        {
            if (linha.StartsWith("event: ", StringComparison.Ordinal))
            {
                evento = linha[7..];
            }
            else if (linha.StartsWith("data: ", StringComparison.Ordinal))
            {
                yield return (evento, JsonElement.Parse(linha[6..]));
            }
        }
    }

    private async Task<JsonElement> PedirAsync(HttpMethod metodo, string caminho, object? corpo, CancellationToken cancelamento)
    {
        using var pedido = await PedidoAsync(metodo, caminho, corpo, cancelamento);
        using var resposta = await http.SendAsync(pedido, cancelamento);
        var texto = await resposta.Content.ReadAsStringAsync(cancelamento);
        return !resposta.IsSuccessStatusCode
            ? throw new HttpRequestException($"{metodo} {caminho}: {(int)resposta.StatusCode} {texto}", null, resposta.StatusCode)
            : texto.Length > 0 ? JsonElement.Parse(texto) : default;
    }

    private async Task<HttpRequestMessage> PedidoAsync(HttpMethod metodo, string caminho, object? corpo, CancellationToken cancelamento)
    {
        await _entrada.WaitAsync(cancelamento);
        try
        {
            if (DateTimeOffset.UtcNow > _renovarEm)
            {
                using var login = new HttpRequestMessage(HttpMethod.Post, new Uri("/login", UriKind.Relative)) { Content = JsonContent.Create(credencial) };
                login.Headers.Add("X-F4T-Csrf", "1");
                using var resposta = await http.SendAsync(login, cancelamento);
                _ = resposta.EnsureSuccessStatusCode();
                var sessao = await resposta.Content.ReadFromJsonAsync<JsonElement>(cancelamento);
                _token = sessao.GetProperty("accessToken").GetString()!;
                _renovarEm = DateTimeOffset.UtcNow.AddSeconds(sessao.GetProperty("expiraEmSegundos").GetInt32() - 60);
            }
        }
        finally
        {
            _ = _entrada.Release();
        }

        var pedido = new HttpRequestMessage(metodo, new Uri(caminho, UriKind.Relative)) { Content = corpo is null ? null : JsonContent.Create(corpo) };
        pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
        return pedido;
    }
}
