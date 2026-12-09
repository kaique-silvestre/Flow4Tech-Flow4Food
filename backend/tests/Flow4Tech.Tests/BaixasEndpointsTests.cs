using System.Net;
using System.Net.Http.Json;
using Flow4Tech.Identidade.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Authorization;
using Flow4Tech.Permissoes.Application;
using Flow4Tech.Permissoes.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Tests;

/// <summary>F4-0205: losses and internal consumption through the real routes (same fixture as the items).</summary>
public sealed partial class InsumosEndpointsTests
{
    private const string Perdas = "/estoque/perdas";
    private const string Consumos = "/estoque/consumos";

    [Fact]
    public async Task A_loss_takes_the_stock_freezes_the_cost_and_is_audited_once()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var limao = await ComSaldoAsync(client, tokens, "Limão", 10m, 1000);
        var corpo = new { insumoId = limao, quantidade = 3m, motivo = "Vencimento", chave = Guid.NewGuid() };

        var perda = await BaixarAsync(client, tokens.Estoquista, Perdas, corpo);
        using var repetida = await SendAsync(client, HttpMethod.Post, Perdas, tokens.Estoquista, corpo);

        Assert.Equal(("perda", 3m, 300L, true), (perda.Tipo, perda.Quantidade, perda.CustoCentavos, perda.CustoCompleto));
        Assert.Equal(HttpStatusCode.OK, repetida.StatusCode);
        Assert.Equal(perda.Id, (await repetida.Content.ReadFromJsonAsync<Baixado>())!.Id);
        await AssertErrorAsync(client, HttpMethod.Post, Perdas, tokens.Estoquista, new { insumoId = limao, quantidade = 4m, motivo = "Vencimento", corpo.chave }, HttpStatusCode.Conflict, "chave-reutilizada");
        var saida = (await ExtratoAsync(client, tokens.Dono, limao)).Movimentos[0];
        Assert.Equal(("saida-perda", -3m, 7m, -300L, "Vencimento"), (saida.Tipo, saida.Quantidade, saida.SaldoQuantidade, saida.ValorCentavos, saida.Motivo));

        // A later, dearer entry does not change what the loss cost.
        await EntrarAsync(client, tokens.Dono, limao, new { quantidade = 10m, valorTotalCentavos = 9000, motivo = "Compra sem nota", chave = Guid.NewGuid() });
        Assert.Equal([300L], await QueryAsync("SELECT custo_centavos FROM estoque_baixas", r => r.GetInt64(0)));
        Assert.Single(await QueryAsync("SELECT 1 FROM auditoria_registros WHERE acao = 'estoque:registrar-perda'", r => r.GetInt32(0)));
    }

    [Fact]
    public async Task Consumption_of_a_product_with_a_recipe_takes_its_items_and_reversing_gives_them_back_once()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var queijo = await ComSaldoAsync(client, tokens, "Queijo", 10m, 1000);
        var massa = await ComSaldoAsync(client, tokens, "Massa", 10m, 500);
        var (pizza, semFicha, _) = await CardapioAsync(client, tokens.Dono);
        using var ficha = await SendAsync(client, HttpMethod.Put, $"/estoque/fichas/produtos/{pizza}", tokens.Dono, new { rendimento = 1m, versao = 0, itens = new[] { new { insumoId = queijo, quantidade = 2m }, new { insumoId = massa, quantidade = 1m } } });
        Assert.True(ficha.IsSuccessStatusCode);

        await AssertErrorAsync(client, HttpMethod.Post, Consumos, tokens.Dono, new { produtoId = semFicha, quantidade = 1m, motivo = "Degustação", chave = Guid.NewGuid() }, HttpStatusCode.Conflict, "sem-ficha");
        var consumo = await BaixarAsync(client, tokens.Dono, Consumos, new { produtoId = pizza, quantidade = 2m, motivo = "Refeição da equipe", consumidor = "Cozinha", chave = Guid.NewGuid() });

        Assert.Equal(("consumo-interno", 500L, "Cozinha"), (consumo.Tipo, consumo.CustoCentavos, consumo.Consumidor));
        var saida = (await ExtratoAsync(client, tokens.Dono, queijo)).Movimentos[0];
        Assert.Equal(("saida-consumo", -4m, "Refeição da equipe (para Cozinha)"), (saida.Tipo, saida.Quantidade, saida.Motivo));
        var url = $"/estoque/baixas/{consumo.Id}/estorno";
        var desfazer = new { motivo = "Lancei errado", chave = Guid.NewGuid() };
        using var estoquista = await SendAsync(client, HttpMethod.Post, url, tokens.Estoquista, desfazer);
        Assert.Equal(HttpStatusCode.Forbidden, estoquista.StatusCode);

        using var feito = await SendAsync(client, HttpMethod.Post, url, tokens.Dono, desfazer);
        using var repetido = await SendAsync(client, HttpMethod.Post, url, tokens.Dono, desfazer);

        Assert.Equal((HttpStatusCode.Created, HttpStatusCode.OK), (feito.StatusCode, repetido.StatusCode));
        await AssertErrorAsync(client, HttpMethod.Post, url, tokens.Dono, new { motivo = "De novo", chave = Guid.NewGuid() }, HttpStatusCode.Conflict, "ja-estornado");
        Assert.Equal([10m, 10m], (await ListAsync(client, tokens.Dono)).Select(i => i.Saldo!.Quantidade));
        var extrato = (await ExtratoAsync(client, tokens.Dono, queijo)).Movimentos;
        Assert.Equal(("estorno", saida.Id), (extrato[0].Tipo, extrato[0].EstornaId));
        Assert.Equal(1000L, extrato[0].SaldoValorCentavos);
        Assert.Equal(["estoque:consumo-interno", "estoque:consumo-interno-estornar"], await QueryAsync("SELECT acao FROM auditoria_registros WHERE acao LIKE 'estoque:consumo%' ORDER BY sequencia", r => r.GetString(0)));
    }

    [Fact]
    public async Task The_daily_limit_holds_under_concurrency_and_an_unknown_cost_does_not_pass_it()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var limao = await ComSaldoAsync(client, tokens, "Limão", 100m, 10000);
        var doacao = await ComSaldoAsync(client, tokens, "Doação", 10m, null);
        var vazio = await CreateAsync(client, tokens.Estoquista, Novo("Vazio"));
        var limitado = await LimitadoAsync(api, tetoDiarioCentavos: 500);

        using var permissoes = await SendAsync(client, HttpMethod.Get, "/sessao/permissoes", limitado);
        Assert.Contains("estoque:consumo-interno", (await permissoes.Content.ReadFromJsonAsync<Permitidas>())!.Permissoes);
        foreach (var semCusto in new[] { doacao, vazio.Id })
        {
            using var recusa = await SendAsync(client, HttpMethod.Post, Consumos, limitado, new { insumoId = semCusto, quantidade = 1m, motivo = "Degustação", chave = Guid.NewGuid() });
            Assert.Equal(HttpStatusCode.Forbidden, recusa.StatusCode);
        }

        // One unit costs 100: ten at once, five fit in the day.
        var respostas = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => SendAsync(client, HttpMethod.Post, Consumos, limitado, new { insumoId = limao, quantidade = 1m, motivo = "Degustação", chave = Guid.NewGuid() })));

        Assert.Equal(5, respostas.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(5, respostas.Count(r => r.StatusCode == HttpStatusCode.Forbidden));
        foreach (var resposta in respostas)
        {
            resposta.Dispose();
        }

        Assert.Equal(95m, (await ListAsync(client, tokens.Dono)).Single(i => i.Id == limao).Saldo!.Quantidade);
        Assert.Equal(5, (await QueryAsync("SELECT 1 FROM estoque_baixas", r => r.GetInt32(0))).Count);
        Assert.Equal(5, (await QueryAsync("SELECT 1 FROM auditoria_registros WHERE acao = 'estoque:consumo-interno'", r => r.GetInt32(0))).Count);
        // A loss is another permission: the limit of consumption does not give it.
        using var perda = await SendAsync(client, HttpMethod.Post, Perdas, limitado, new { insumoId = limao, quantidade = 1m, motivo = "Quebra", chave = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.Forbidden, perda.StatusCode);
    }

    [Fact]
    public async Task Write_offs_need_session_permission_stay_in_their_organization_and_refuse_bad_input()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var limao = await ComSaldoAsync(client, tokens, "Limão", 10m, 1000);
        var perda = await BaixarAsync(client, tokens.Estoquista, Perdas, new { insumoId = limao, quantidade = 1m, motivo = "Quebra", chave = Guid.NewGuid() });
        var nova = new { insumoId = limao, quantidade = 1m, motivo = "Quebra", chave = Guid.NewGuid() };
        var rotas = new (string Path, object Body)[]
        {
            (Perdas, nova),
            (Consumos, nova),
            ($"/estoque/baixas/{perda.Id}/estorno", new { motivo = "Errado", chave = Guid.NewGuid() }),
        };

        foreach (var (path, body) in rotas)
        {
            using var anonimo = await SendAsync(client, HttpMethod.Post, path, null, body);
            Assert.Equal(HttpStatusCode.Unauthorized, anonimo.StatusCode);
            foreach (var token in new[] { tokens.Garcom, tokens.SemCusto })
            {
                using var negado = await SendAsync(client, HttpMethod.Post, path, token, body);
                Assert.Equal(HttpStatusCode.Forbidden, negado.StatusCode);
                Assert.Empty(await negado.Content.ReadAsStringAsync());
            }

            await AssertErrorAsync(client, HttpMethod.Post, path, tokens.DonoB, body, HttpStatusCode.NotFound, "nao-encontrado");
        }

        foreach (var corpo in new object[]
        {
            new { quantidade = 1m, motivo = "Quebra", chave = Guid.NewGuid() },
            new { insumoId = limao, produtoId = limao, quantidade = 1m, motivo = "Quebra", chave = Guid.NewGuid() },
            new { insumoId = limao, quantidade = 0m, motivo = "Quebra", chave = Guid.NewGuid() },
            new { insumoId = limao, quantidade = 1m, motivo = "ab", chave = Guid.NewGuid() },
            new { insumoId = limao, quantidade = 1m, motivo = "Quebra", consumidor = new string('x', 41), chave = Guid.NewGuid() },
            new { produtoId = limao, quantidade = 1.5m, motivo = "Quebra", chave = Guid.NewGuid() },
        })
        {
            await AssertErrorAsync(client, HttpMethod.Post, Consumos, tokens.Dono, corpo, HttpStatusCode.BadRequest, "invalido");
        }

        Assert.Single(await QueryAsync("SELECT 1 FROM estoque_baixas", r => r.GetInt32(0)));
        Assert.Equal(9m, Assert.Single(await ListAsync(client, tokens.Dono)).Saldo!.Quantidade);
    }

    private static async Task<Guid> ComSaldoAsync(HttpClient client, Tokens tokens, string nome, decimal quantidade, long? pago)
    {
        var item = await CreateAsync(client, tokens.Estoquista, Novo(nome));
        await EntrarAsync(client, tokens.Dono, item.Id, new { quantidade, valorTotalCentavos = pago, motivo = "Compra sem nota", chave = Guid.NewGuid() });
        return item.Id;
    }

    private async Task<string> LimitadoAsync(Api api, long tetoDiarioCentavos)
    {
        var perfis = api.Services.GetRequiredService<GestaoDePerfis>();
        var dono = new FakeRequest(DonoA, new OrganizationContext(OrgA, UnitA));
        var perfil = await perfis.CriarAsync(dono, "Consumo com teto", [new(RuleEffect.Allow, "estoque:ver"), new(RuleEffect.Allow, "estoque:consumo-interno", DailyCapCents: tetoDiarioCentavos)]);
        Assert.Equal(ResultadoGestao.Ok, await perfis.AtribuirAsync(dono, Garcom, perfil.Id!.Value));
        var versao = (await QueryAsync($"SELECT versao_credencial FROM contas WHERE id = '{Garcom:D}'", r => r.GetInt32(0))).Single();
        return (await api.Services.GetRequiredService<Sessoes>().IniciarAsync(Garcom, OrgA, versao, false, new ClienteDaSessao("127.0.0.1", "testes"))).AccessToken;
    }

    private static async Task<Baixado> BaixarAsync(HttpClient client, string token, string path, object body)
    {
        using var response = await SendAsync(client, HttpMethod.Post, path, token, body);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<Baixado>())!;
    }

    private sealed record Baixado(Guid Id, string Tipo, decimal Quantidade, string Motivo, string? Consumidor, long? CustoCentavos, bool CustoCompleto);
}
