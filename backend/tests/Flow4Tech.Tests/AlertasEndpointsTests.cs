using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Flow4Tech.Estoque.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Tests;

/// <summary>F4-0203: low stock warnings through the real routes (same fixture as the items). Only an exit makes the balance fall, so the tests reverse a manual entry.</summary>
public sealed partial class InsumosEndpointsTests
{
    private const string Alertas = "/estoque/alertas";

    [Fact]
    public async Task A_drop_warns_once_in_the_stream_within_five_seconds_and_warns_again_only_after_a_replenishment()
    {
        // The real host with the outbox worker at its default interval.
        await using var api = new Api(_appConnection, intervalo: null);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var farinha = await CreateAsync(client, tokens.Estoquista, new { nome = "Farinha", categoria = "X", unidadeBase = "g" });
        var primeira = await EntradaAsync(client, tokens.Estoquista, farinha.Id, 10m);
        await RegrarAsync(client, tokens.Estoquista, farinha.Id, new { tipo = "fixo", valor = 5m, medida = "kg", versao = 0 });
        Assert.Empty(await AvisosAsync(client, tokens.Estoquista));

        using var pedido = new HttpRequestMessage(HttpMethod.Get, new Uri($"{Alertas}/fluxo", UriKind.Relative));
        pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens.Estoquista);
        using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        using var fluxo = await client.SendAsync(pedido, HttpCompletionOption.ResponseHeadersRead, limite.Token);
        Assert.Equal("text/event-stream", fluxo.Content.Headers.ContentType?.MediaType);
        using var leitor = new StreamReader(await fluxo.Content.ReadAsStreamAsync(limite.Token));

        var relogio = Stopwatch.StartNew();
        await DesfazerAsync(client, tokens.Dono, farinha.Id, primeira);
        string? linha;
        do
        {
            linha = await leitor.ReadLineAsync(limite.Token);
        }
        while (linha is not null && !(linha.StartsWith("data:", StringComparison.Ordinal) && linha.Contains("Farinha", StringComparison.Ordinal)));

        Assert.NotNull(linha);
        Assert.True(relogio.Elapsed < TimeSpan.FromSeconds(5), $"The warning took {relogio.Elapsed}.");
        var aviso = Assert.Single(await AvisosAsync(client, tokens.Estoquista));
        Assert.Equal((farinha.Id, 0m, 5000m), (aviso.InsumoId, aviso.Disponivel, aviso.Limite));

        // Still below after another entry: the same warning, not a new one.
        await EntradaAsync(client, tokens.Estoquista, farinha.Id, 1m);
        await EsperarAsync(async () => (await AvisosAsync(client, tokens.Estoquista)).SingleOrDefault()?.Disponivel == 1000m);
        Assert.Equal(aviso.Desde, Assert.Single(await AvisosAsync(client, tokens.Estoquista)).Desde);

        // Replenished, it goes away; a new fall is a new warning.
        var reposicao = await EntradaAsync(client, tokens.Estoquista, farinha.Id, 9m);
        await EsperarAsync(async () => (await AvisosAsync(client, tokens.Estoquista)).Count == 0);
        await DesfazerAsync(client, tokens.Dono, farinha.Id, reposicao);
        await EsperarAsync(async () => (await AvisosAsync(client, tokens.Estoquista)).Count == 1);
        Assert.True(Assert.Single(await AvisosAsync(client, tokens.Estoquista)).Desde > aviso.Desde);
        Assert.Equal(2, (await QueryAsync("SELECT 1 FROM outbox_eventos WHERE tipo = 'estoque.abaixo-do-minimo'", r => r.GetInt32(0))).Count);
    }

    [Fact]
    public async Task A_reservation_that_takes_the_stock_below_the_limit_warns_once_and_releasing_it_clears_the_warning()
    {
        // The real host with the outbox worker at its default interval; the reconciliation (60 s) is too slow to be what answers.
        await using var api = new Api(_appConnection, intervalo: null);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var (pizza, _, _) = await CardapioAsync(client, tokens.Dono);
        var queijo = await InsumoComSaldoAsync(client, tokens.Dono, "Queijo", 1000m, 5000);
        await GravarFichaAsync(client, HttpMethod.Put, $"{Fichas}/produtos/{pizza}", tokens.Dono, new { rendimento = 1m, versao = 0, itens = new[] { new { insumoId = queijo, quantidade = 200m } } });
        await RegrarAsync(client, tokens.Dono, queijo, new { tipo = "fixo", valor = 500m, versao = 0 });
        Assert.Empty(await AvisosAsync(client, tokens.Dono));
        var comanda = await AbrirAsync(client, tokens.Dono, "Mesa 1");

        var relogio = Stopwatch.StartNew();
        var rodada = await LancadaAsync(client, tokens.Dono, comanda, new { produtoId = pizza, quantidade = 3 });
        await EsperarAsync(async () => (await AvisosAsync(client, tokens.Dono)).Count == 1);

        Assert.True(relogio.Elapsed < TimeSpan.FromSeconds(5), $"The warning took {relogio.Elapsed}.");
        Assert.Equal(400m, Assert.Single(await AvisosAsync(client, tokens.Dono)).Disponivel);

        // Still below after another launch: the same warning.
        await LancadaAsync(client, tokens.Dono, comanda, new { produtoId = pizza, quantidade = 1 });
        await EsperarAsync(async () => (await AvisosAsync(client, tokens.Dono)).SingleOrDefault()?.Disponivel == 200m);
        Assert.Single(await QueryAsync("SELECT 1 FROM outbox_eventos WHERE tipo = 'estoque.abaixo-do-minimo'", r => r.GetInt32(0)));

        await OkAsync(client, $"/comandas/{comanda}/itens/{rodada.Itens[0].Id}/cancelar", tokens.Dono, new { versao = await VersaoAsync(client, tokens.Dono, comanda), motivo = "cliente-desistiu" });
        await EsperarAsync(async () => (await AvisosAsync(client, tokens.Dono)).Count == 0);
    }

    [Fact]
    public async Task The_general_percentage_applies_silencing_hides_and_every_change_is_kept_in_the_history()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var sal = await CreateAsync(client, tokens.Estoquista, Novo("Sal"));

        // Never moved, ideal 100, general rule 20% (default): already below.
        await RegrarAsync(client, tokens.Estoquista, sal.Id, new { tipo = "geral", ideal = 100m, versao = 0 });
        Assert.Equal(20m, Assert.Single(await AvisosAsync(client, tokens.Estoquista)).Limite);

        using (var silenciar = await SendAsync(client, HttpMethod.Put, $"{Rota}/{sal.Id}/alerta/silencio", tokens.Estoquista, new { silenciado = true }))
        {
            Assert.Equal(HttpStatusCode.NoContent, silenciar.StatusCode);
        }

        Assert.Empty(await AvisosAsync(client, tokens.Estoquista));
        await RegrarAsync(client, tokens.Estoquista, sal.Id, new { tipo = "percentual", valor = 50m, ideal = 100m, versao = 1 });

        var regra = await RegraAsync(client, tokens.Estoquista, sal.Id);
        Assert.Equal(("percentual", (decimal?)50m, (decimal?)100m, (decimal?)50m, 20, true, 2), (regra.Tipo, regra.Valor, regra.Ideal, regra.Limite, regra.PercentualGeral, regra.Silenciado, regra.Versao));
        Assert.Equal([(2, "percentual", "estoquista"), (1, "geral", "estoquista")], regra.Historico.Select(h => (h.Versao, h.Tipo, h.Quem)));
        Assert.Equal(["estoque:alerta-regra", "estoque:alerta-silenciar", "estoque:alerta-regra"], await QueryAsync("SELECT acao FROM auditoria_registros WHERE acao LIKE 'estoque:alerta-%' ORDER BY sequencia", r => r.GetString(0)));

        await AssertErrorAsync(client, HttpMethod.Put, $"{Rota}/{sal.Id}/alerta", tokens.Estoquista, new { tipo = "fixo", valor = 1m, versao = 1 }, HttpStatusCode.Conflict, "versao-desatualizada");
        foreach (var corpo in new object[] { new { tipo = "outro", versao = 2 }, new { tipo = "percentual", valor = 10m, versao = 2 }, new { tipo = "percentual", valor = 101m, ideal = 1m, versao = 2 }, new { tipo = "fixo", versao = 2 }, new { tipo = "fixo", valor = -1m, versao = 2 } })
        {
            await AssertErrorAsync(client, HttpMethod.Put, $"{Rota}/{sal.Id}/alerta", tokens.Estoquista, corpo, HttpStatusCode.BadRequest, "invalido");
        }
    }

    [Fact]
    public async Task The_reconciliation_recovers_a_lost_warning_and_running_it_again_changes_nothing()
    {
        // The worker is off: the movement's event is never delivered.
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var sal = await CreateAsync(client, tokens.Estoquista, Novo("Sal"));
        var entrada = await EntradaAsync(client, tokens.Estoquista, sal.Id, 10m);
        await RegrarAsync(client, tokens.Estoquista, sal.Id, new { tipo = "fixo", valor = 5m, versao = 0 });
        await DesfazerAsync(client, tokens.Dono, sal.Id, entrada);
        Assert.Empty(await AvisosAsync(client, tokens.Estoquista));

        var job = api.Services.GetRequiredService<ReconciliacaoDeAlertas>();
        await job.ExecutarAsync();
        var aviso = Assert.Single(await AvisosAsync(client, tokens.Estoquista));
        await job.ExecutarAsync();

        Assert.Equal(aviso, Assert.Single(await AvisosAsync(client, tokens.Estoquista)));
        Assert.Single(await QueryAsync("SELECT 1 FROM outbox_eventos WHERE tipo = 'estoque.abaixo-do-minimo'", r => r.GetInt32(0)));
    }

    [Fact]
    public async Task Warnings_need_a_session_and_permission_and_stay_in_their_organization()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var sal = await CreateAsync(client, tokens.Estoquista, Novo("Sal"));
        await RegrarAsync(client, tokens.Estoquista, sal.Id, new { tipo = "fixo", valor = 5m, versao = 0 });
        var rotas = new (HttpMethod Method, string Path, object? Body)[]
        {
            (HttpMethod.Get, Alertas, null),
            (HttpMethod.Get, $"{Alertas}/fluxo", null),
            (HttpMethod.Get, $"{Rota}/{sal.Id}/alerta", null),
            (HttpMethod.Put, $"{Rota}/{sal.Id}/alerta", new { tipo = "fixo", valor = 1m, versao = 1 }),
            (HttpMethod.Put, $"{Rota}/{sal.Id}/alerta/silencio", new { silenciado = true }),
        };

        foreach (var (method, path, body) in rotas)
        {
            using var anonimo = await SendAsync(client, method, path, null, body);
            using var garcom = await SendAsync(client, method, path, tokens.Garcom, body);
            Assert.Equal((HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden), (anonimo.StatusCode, garcom.StatusCode));
        }

        // Sees the stock, neither configures nor receives.
        foreach (var (method, path, body) in rotas.Where(r => r.Method == HttpMethod.Put || r.Path.StartsWith(Alertas, StringComparison.Ordinal)))
        {
            using var consulta = await SendAsync(client, method, path, tokens.SemCusto, body);
            Assert.Equal(HttpStatusCode.Forbidden, consulta.StatusCode);
        }

        Assert.Empty(await AvisosAsync(client, tokens.DonoB));
        await AssertErrorAsync(client, HttpMethod.Put, $"{Rota}/{sal.Id}/alerta", tokens.DonoB, new { tipo = "fixo", valor = 1m, versao = 0 }, HttpStatusCode.NotFound, "nao-encontrado");
        await AssertErrorAsync(client, HttpMethod.Put, $"{Rota}/{sal.Id}/alerta/silencio", tokens.DonoB, new { silenciado = true }, HttpStatusCode.NotFound, "nao-encontrado");
        using var deFora = await SendAsync(client, HttpMethod.Get, $"{Rota}/{sal.Id}/alerta", tokens.DonoB);
        Assert.Equal(HttpStatusCode.NotFound, deFora.StatusCode);
        Assert.Equal(1, (await RegraAsync(client, tokens.Dono, sal.Id)).Versao);

        using var permissoes = await SendAsync(client, HttpMethod.Get, "/sessao/permissoes", tokens.Estoquista);
        var minhas = (await permissoes.Content.ReadFromJsonAsync<Permitidas>())!.Permissoes;
        Assert.Contains("estoque:alerta-configurar", minhas);
        Assert.Contains("estoque:alerta-receber", minhas);
    }

    /// <summary>A manual entry in kilos for items in grams, in units otherwise; answers the movement's id.</summary>
    private static async Task<Guid> EntradaAsync(HttpClient client, string token, Guid insumo, decimal quantidade)
    {
        var item = (await ListAsync(client, token)).Single(i => i.Id == insumo);
        using var response = await SendAsync(client, HttpMethod.Post, $"{Rota}/{insumo}/entradas", token, new { quantidade, medida = item.UnidadeBase == "g" ? "kg" : null, motivo = "Compra", chave = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<Criado>())!.Id;
    }

    private static async Task RegrarAsync(HttpClient client, string token, Guid insumo, object corpo)
    {
        using var response = await SendAsync(client, HttpMethod.Put, $"{Rota}/{insumo}/alerta", token, corpo);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private static async Task<RegraNaTela> RegraAsync(HttpClient client, string token, Guid insumo)
    {
        using var response = await SendAsync(client, HttpMethod.Get, $"{Rota}/{insumo}/alerta", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<RegraNaTela>())!;
    }

    private static async Task<List<AvisoNaTela>> AvisosAsync(HttpClient client, string token)
    {
        using var response = await SendAsync(client, HttpMethod.Get, Alertas, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<List<AvisoNaTela>>())!;
    }

    private static async Task DesfazerAsync(HttpClient client, string token, Guid insumo, Guid movimento)
    {
        using var response = await SendAsync(client, HttpMethod.Post, $"{Rota}/{insumo}/movimentos/{movimento}/estorno", token, new { motivo = "Engano", chave = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    private sealed record Criado(Guid Id);

    private sealed record AvisoNaTela(Guid InsumoId, string Nome, string UnidadeBase, decimal Disponivel, decimal Limite, DateTimeOffset Desde);

    private sealed record VersaoNaTela(int Versao, string Tipo, decimal? Valor, decimal? Ideal, string Quem, DateTimeOffset Quando);

    private sealed record RegraNaTela(string Tipo, decimal? Valor, decimal? Ideal, decimal? Limite, int PercentualGeral, bool Silenciado, int Versao, List<VersaoNaTela> Historico);
}
