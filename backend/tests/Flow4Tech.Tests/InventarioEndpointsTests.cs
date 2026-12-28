using System.Net;
using System.Net.Http.Json;
using Flow4Tech.Estoque.Application;
using Flow4Tech.Identidade.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Permissoes.Application;
using Flow4Tech.Permissoes.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Tests;

/// <summary>F4-0206: blind count, approval and adjustment through the real routes (same fixture as the items).</summary>
public sealed partial class InsumosEndpointsTests
{
    private const string Contagens = "/estoque/contagens";

    [Fact]
    public async Task A_blind_count_shows_no_balance_to_the_counter_and_the_approval_adjusts_keeping_what_moved_meanwhile()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var limao = await ComSaldoAsync(client, tokens, "Limão", 10m, 1000);
        var sal = await ComSaldoAsync(client, tokens, "Sal", 5m, 500);
        var acucar = await ComSaldoAsync(client, tokens, "Açúcar", 4m, 400);

        var id = await AbrirAsync(client, tokens.Estoquista);
        await AssertErrorAsync(client, HttpMethod.Post, Contagens, tokens.Dono, new { }, HttpStatusCode.Conflict, "contagem-em-andamento");
        var aberta = await VerAsync(client, tokens.Dono, id);
        Assert.Equal(["Açúcar", "Limão", "Sal"], aberta.Itens.Select(i => i.Nome));
        Assert.All(aberta.Itens, i => Assert.Equal((null, null, null, null), (i.Contado, i.Saldo, i.Diferenca, i.ValorCentavos)));

        // Three lemons are missing; sold after the line was counted: two more.
        await ContarAsync(client, tokens.Estoquista, id, limao, 7m);
        await SairAsync(api, limao, 2m);
        // The salt matches; the sugar is not counted and stays as it is.
        await ContarAsync(client, tokens.Estoquista, id, sal, 5m);
        await AssertErrorAsync(client, HttpMethod.Post, $"{Contagens}/{id}/aprovar", tokens.Dono, new { motivo = "Conferido" }, HttpStatusCode.Conflict, "situacao-nao-permite");
        await FazerAsync(client, tokens.Estoquista, $"{Contagens}/{id}/enviar", new { });
        await AssertErrorAsync(client, HttpMethod.Put, $"{Contagens}/{id}/itens/{sal}", tokens.Estoquista, new { quantidade = 1m }, HttpStatusCode.Conflict, "situacao-nao-permite");

        var doContador = await VerAsync(client, tokens.Estoquista, id);
        Assert.All(doContador.Itens, i => Assert.Equal((null, null, null), (i.Saldo, i.Diferenca, i.ValorCentavos)));
        Assert.Null(Assert.Single(await ContagensAsync(client, tokens.Estoquista)).Divergencias);
        var doAprovador = await VerAsync(client, tokens.Dono, id);
        Assert.Equal([("Limão", 7m, 10m, -3m, 300L, true), ("Sal", 5m, 5m, 0m, 0L, false)], doAprovador.Itens.Select(i => (i.Nome, i.Contado!.Value, i.Saldo!.Value, i.Diferenca!.Value, i.ValorCentavos!.Value, i.MovimentadoDepois)));
        var resumo = Assert.Single(await ContagensAsync(client, tokens.Dono));
        Assert.Equal(("enviada", 2, 1, 300L), (resumo.Situacao, resumo.Itens, resumo.Divergencias, resumo.ValorCentavos));

        await AssertErrorAsync(client, HttpMethod.Post, $"{Contagens}/{id}/aprovar", tokens.Dono, new { motivo = " " }, HttpStatusCode.BadRequest, "invalido");
        await FazerAsync(client, tokens.Dono, $"{Contagens}/{id}/aprovar", new { motivo = "Conferido" });

        var saldos = (await ListAsync(client, tokens.Dono)).ToDictionary(i => i.Id, i => i.Saldo!.Quantidade);
        Assert.Equal((5m, 5m, 4m), (saldos[limao], saldos[sal], saldos[acucar]));
        var ajuste = (await ExtratoAsync(client, tokens.Dono, limao)).Movimentos[0];
        Assert.Equal(("ajuste-inventario", -3m, "Inventário aprovado: Conferido"), (ajuste.Tipo, ajuste.Quantidade, ajuste.Motivo));
        Assert.Single((await ExtratoAsync(client, tokens.Dono, sal)).Movimentos);
        Assert.Equal("aprovada", (await VerAsync(client, tokens.Dono, id)).Situacao);
        await AssertErrorAsync(client, HttpMethod.Post, $"{Contagens}/{id}/aprovar", tokens.Dono, new { motivo = "De novo" }, HttpStatusCode.Conflict, "situacao-nao-permite");
        Assert.Equal(
            ["estoque:inventario-abrir", "estoque:inventario-registrar", "estoque:inventario-registrar", "estoque:inventario-enviar", "estoque:inventario-aprovar"],
            await QueryAsync("SELECT acao FROM auditoria_registros WHERE acao LIKE 'estoque:inventario%' ORDER BY sequencia", r => r.GetString(0)));
    }

    /// <summary>F4-0360: three closed and one at half are 2625 ml; the count stays blind and the approval adjusts to it.</summary>
    [Fact]
    public async Task Closed_bottles_and_the_open_one_are_counted_in_millilitres_and_the_approval_adjusts_to_them()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var cachaca = (await CreateAsync(client, tokens.Estoquista, new { nome = "Cachaça", categoria = "Bebidas", unidadeBase = "ml", controlaEstoque = true, embalagens = new[] { new { nome = "Garrafa", quantidade = 750m } } })).Id;
        await EntrarAsync(client, tokens.Estoquista, cachaca, new { quantidade = 3000m, valorTotalCentavos = 3000, motivo = "Doação", chave = Guid.NewGuid() });
        var farinha = (await CreateAsync(client, tokens.Estoquista, new { nome = "Farinha", categoria = "Mercearia", unidadeBase = "g", controlaEstoque = true, embalagens = new[] { new { nome = "Saco", quantidade = 5000m } } })).Id;
        var id = await AbrirAsync(client, tokens.Estoquista);
        var rota = $"{Contagens}/{id}/itens/{cachaca}";

        foreach (var (path, body) in new (string, object)[]
        {
            (rota, new { quantidade = 3m, medida = "Garrafa", aberta = new { quartos = 5 } }),
            (rota, new { quantidade = 3m, medida = "Garrafa", aberta = new { ml = 751m } }),
            (rota, new { quantidade = 3m, medida = "Garrafa", aberta = new { } }),
            (rota, new { quantidade = 2.5m, medida = "Garrafa", aberta = new { quartos = 2 } }),
            (rota, new { quantidade = 3m, medida = "L", aberta = new { quartos = 2 } }),
            (rota, new { quantidade = 3m, aberta = new { quartos = 2 } }),
            ($"{Contagens}/{id}/itens/{farinha}", new { quantidade = 1m, medida = "Saco", aberta = new { quartos = 2 } }),
        })
        {
            await AssertErrorAsync(client, HttpMethod.Put, path, tokens.Estoquista, body, HttpStatusCode.BadRequest, "invalido");
        }

        using (var soAAberta = await SendAsync(client, HttpMethod.Put, rota, tokens.Estoquista, new { quantidade = 0m, medida = "Garrafa", aberta = new { ml = 120.5m } }))
        {
            Assert.Equal(HttpStatusCode.NoContent, soAAberta.StatusCode);
        }

        Assert.Equal(120.5m, (await VerAsync(client, tokens.Estoquista, id)).Itens.Single(i => i.InsumoId == cachaca).Contado);
        using (var completa = await SendAsync(client, HttpMethod.Put, rota, tokens.Estoquista, new { quantidade = 3m, medida = "Garrafa", aberta = new { quartos = 2 } }))
        {
            Assert.Equal(HttpStatusCode.NoContent, completa.StatusCode);
            Assert.Empty(await completa.Content.ReadAsStringAsync());
        }

        var linha = (await VerAsync(client, tokens.Dono, id)).Itens.Single(i => i.InsumoId == cachaca);
        Assert.Equal((2625m, null, null), (linha.Contado, linha.Saldo, linha.Diferenca));
        Assert.Equal(
            ["0||120.5", "3|2|"],
            await QueryAsync("SELECT concat_ws('|', depois->>'fechadas', coalesce(depois->>'abertaEmQuartos', ''), coalesce(depois->>'abertaEmMl', '')) FROM auditoria_registros WHERE acao = 'estoque:inventario-registrar' ORDER BY sequencia", r => r.GetString(0)));
        await FazerAsync(client, tokens.Estoquista, $"{Contagens}/{id}/enviar", new { });
        await FazerAsync(client, tokens.Dono, $"{Contagens}/{id}/aprovar", new { motivo = "Conferido" });

        Assert.Equal(2625m, (await ListAsync(client, tokens.Dono)).Single(i => i.Id == cachaca).Saldo!.Quantidade);
    }

    [Fact]
    public async Task Who_counted_approves_only_with_the_self_approval_setting_and_a_refusal_adjusts_nothing()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var limao = await ComSaldoAsync(client, tokens, "Limão", 10m, 1000);

        var recusada = await AbrirAsync(client, tokens.Estoquista);
        await AssertErrorAsync(client, HttpMethod.Post, $"{Contagens}/{recusada}/enviar", tokens.Estoquista, new { }, HttpStatusCode.Conflict, "contagem-vazia");
        await ContarAsync(client, tokens.Estoquista, recusada, limao, 0m);
        await FazerAsync(client, tokens.Estoquista, $"{Contagens}/{recusada}/enviar", new { });
        await FazerAsync(client, tokens.Dono, $"{Contagens}/{recusada}/recusar", new { motivo = "Contagem incompleta" });
        Assert.Equal(10m, Assert.Single(await ListAsync(client, tokens.Dono)).Saldo!.Quantidade);

        var propria = await AbrirAsync(client, tokens.Dono);
        await ContarAsync(client, tokens.Dono, propria, limao, 12m);
        await FazerAsync(client, tokens.Dono, $"{Contagens}/{propria}/enviar", new { });
        await AssertErrorAsync(client, HttpMethod.Post, $"{Contagens}/{propria}/aprovar", tokens.Dono, new { motivo = "Conferido" }, HttpStatusCode.Conflict, "autoaprovacao-nao-permitida");
        Assert.Equal(10m, Assert.Single(await ListAsync(client, tokens.Dono)).Saldo!.Quantidade);
        using var ligada = await SendAsync(client, HttpMethod.Put, "/configuracoes/estoque.permitir-autoaprovacao-de-inventario", tokens.Dono, new { camada = "organizacao", valor = "true" });
        Assert.Equal(HttpStatusCode.NoContent, ligada.StatusCode);
        await FazerAsync(client, tokens.Dono, $"{Contagens}/{propria}/aprovar", new { motivo = "Casa pequena" });
        Assert.Equal(12m, Assert.Single(await ListAsync(client, tokens.Dono)).Saldo!.Quantidade);
    }

    [Fact]
    public async Task An_adjustment_above_the_value_limit_is_refused_whole()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var limao = await ComSaldoAsync(client, tokens, "Limão", 10m, 1000);
        var sal = await ComSaldoAsync(client, tokens, "Sal", 10m, 1000);
        var gerente = await ComRegrasAsync(
            api,
            Garcom,
            new(RuleEffect.Allow, "estoque:inventario-contar"),
            new(RuleEffect.Allow, "estoque:inventario-aprovar"),
            new(RuleEffect.Allow, "estoque:ajustar", MaxValueCents: 500));
        var id = await AbrirAsync(client, tokens.Estoquista);
        // 3,00 short plus 3,00 over: the absolute values add up to 6,00, above the 5,00 of the limit.
        await ContarAsync(client, tokens.Estoquista, id, limao, 7m);
        await ContarAsync(client, tokens.Estoquista, id, sal, 13m);
        await FazerAsync(client, tokens.Estoquista, $"{Contagens}/{id}/enviar", new { });

        using var negado = await SendAsync(client, HttpMethod.Post, $"{Contagens}/{id}/aprovar", gerente, new { motivo = "Conferido" });

        Assert.Equal(HttpStatusCode.Forbidden, negado.StatusCode);
        Assert.Empty(await negado.Content.ReadAsStringAsync());
        Assert.All(await ListAsync(client, tokens.Dono), i => Assert.Equal(10m, i.Saldo!.Quantidade));
        Assert.Equal("enviada", (await VerAsync(client, tokens.Dono, id)).Situacao);
        await FazerAsync(client, tokens.Dono, $"{Contagens}/{id}/aprovar", new { motivo = "Conferido" });
        Assert.Equal([7m, 13m], (await ListAsync(client, tokens.Dono)).Select(i => i.Saldo!.Quantidade));
    }

    [Fact]
    public async Task Counts_need_session_permission_and_stay_in_their_organization()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var limao = await ComSaldoAsync(client, tokens, "Limão", 10m, 1000);
        var id = await AbrirAsync(client, tokens.Estoquista);
        await ContarAsync(client, tokens.Estoquista, id, limao, 9m);
        var rotas = new (HttpMethod Method, string Path, object? Body, bool DoObjeto)[]
        {
            (HttpMethod.Get, Contagens, null, false),
            (HttpMethod.Post, Contagens, new { }, false),
            (HttpMethod.Get, $"{Contagens}/{id}", null, true),
            (HttpMethod.Put, $"{Contagens}/{id}/itens/{limao}", new { quantidade = 1m }, true),
            (HttpMethod.Post, $"{Contagens}/{id}/enviar", new { }, true),
            (HttpMethod.Post, $"{Contagens}/{id}/aprovar", new { motivo = "Conferido" }, true),
            (HttpMethod.Post, $"{Contagens}/{id}/recusar", new { motivo = "Refazer" }, true),
        };

        foreach (var (method, path, body, doObjeto) in rotas)
        {
            using var anonimo = await SendAsync(client, method, path, null, body);
            Assert.Equal(HttpStatusCode.Unauthorized, anonimo.StatusCode);
            using var garcom = await SendAsync(client, method, path, tokens.Garcom, body);
            Assert.Equal(HttpStatusCode.Forbidden, garcom.StatusCode);
            if (doObjeto)
            {
                using var outra = await SendAsync(client, method, path, tokens.DonoB, body);
                Assert.Equal(HttpStatusCode.NotFound, outra.StatusCode);
            }
        }

        Assert.Empty(await ContagensAsync(client, tokens.DonoB));
        // Approving and refusing are not the stock keeper's.
        foreach (var acao in new[] { "aprovar", "recusar" })
        {
            using var estoquista = await SendAsync(client, HttpMethod.Post, $"{Contagens}/{id}/{acao}", tokens.Estoquista, new { motivo = "Conferido" });
            Assert.Equal(HttpStatusCode.Forbidden, estoquista.StatusCode);
        }

        await AssertErrorAsync(client, HttpMethod.Put, $"{Contagens}/{id}/itens/{limao}", tokens.Estoquista, new { quantidade = -1m }, HttpStatusCode.BadRequest, "invalido");
        await AssertErrorAsync(client, HttpMethod.Put, $"{Contagens}/{id}/itens/{Guid.NewGuid()}", tokens.Estoquista, new { quantidade = 1m }, HttpStatusCode.NotFound, "nao-encontrado");
        Assert.Equal(9m, (await VerAsync(client, tokens.Estoquista, id)).Itens.Single().Contado);
    }

    private sealed record Aberta(Guid Id);

    private sealed record ItemNaTela(Guid InsumoId, string Nome, decimal? Contado, decimal? Saldo, decimal? Diferenca, long? ValorCentavos, bool MovimentadoDepois);

    private sealed record ContagemNaTela(Guid Id, string Situacao, List<ItemNaTela> Itens);

    private sealed record ResumoNaTela(Guid Id, string Situacao, int Itens, int? Divergencias, long? ValorCentavos);

    private static async Task<Guid> ComSaldoAsync(HttpClient client, Tokens tokens, string nome, decimal quantidade, long valor)
    {
        var insumo = await CreateAsync(client, tokens.Estoquista, Novo(nome));
        await EntrarAsync(client, tokens.Estoquista, insumo.Id, new { quantidade, valorTotalCentavos = valor, motivo = "Doação", chave = Guid.NewGuid() });
        return insumo.Id;
    }

    private static Task<IReadOnlyList<MovimentoLancado>> SairAsync(Api api, Guid insumo, decimal quantidade) =>
        api.Services.GetRequiredService<LivroDeEstoque>().LancarAsync(
            new FakeRequest(DonoA, new OrganizationContext(OrgA, UnitA)),
            [new LancamentoDeSaida(UnitA, insumo, $"t:{Guid.NewGuid():N}", "Venda", "saida-venda", quantidade)]);

    private async Task<string> ComRegrasAsync(Api api, Guid conta, params RegraDeAcesso[] regras)
    {
        var perfis = api.Services.GetRequiredService<GestaoDePerfis>();
        var dono = new FakeRequest(DonoA, new OrganizationContext(OrgA, UnitA));
        var perfil = await perfis.CriarAsync(dono, "Aprovador", [.. regras]);
        Assert.Equal(ResultadoGestao.Ok, await perfis.AtribuirAsync(dono, conta, perfil.Id!.Value));
        var versao = (await QueryAsync($"SELECT versao_credencial FROM contas WHERE id = '{conta:D}'", r => r.GetInt32(0))).Single();
        return (await api.Services.GetRequiredService<Sessoes>().IniciarAsync(conta, OrgA, versao, false, new ClienteDaSessao("127.0.0.1", "testes"))).AccessToken;
    }

    private static async Task<Guid> AbrirAsync(HttpClient client, string token)
    {
        using var response = await SendAsync(client, HttpMethod.Post, Contagens, token, new { });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<Aberta>())!.Id;
    }

    private static async Task ContarAsync(HttpClient client, string token, Guid contagem, Guid insumo, decimal quantidade)
    {
        using var response = await SendAsync(client, HttpMethod.Put, $"{Contagens}/{contagem}/itens/{insumo}", token, new { quantidade });
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private static async Task FazerAsync(HttpClient client, string token, string path, object body)
    {
        using var response = await SendAsync(client, HttpMethod.Post, path, token, body);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private static async Task<ContagemNaTela> VerAsync(HttpClient client, string token, Guid id)
    {
        using var response = await SendAsync(client, HttpMethod.Get, $"{Contagens}/{id}", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ContagemNaTela>())!;
    }

    private static async Task<List<ResumoNaTela>> ContagensAsync(HttpClient client, string token)
    {
        using var response = await SendAsync(client, HttpMethod.Get, Contagens, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<List<ResumoNaTela>>())!;
    }
}
