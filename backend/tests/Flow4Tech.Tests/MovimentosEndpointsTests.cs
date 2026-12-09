using System.Net;
using System.Net.Http.Json;
using Flow4Tech.Estoque.Application;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Kernel;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Flow4Tech.Tests;

/// <summary>F4-0198: manual entry, balance, statement and reversal through the real routes (same fixture as the items).</summary>
public sealed partial class InsumosEndpointsTests
{
    [Fact]
    public async Task An_entry_moves_the_balance_and_shows_in_the_statement_with_who_when_why_and_the_balance_after()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var farinha = await CreateAsync(client, tokens.Estoquista, new { nome = "Farinha", categoria = "Mercearia", unidadeBase = "g", embalagens = new[] { new { nome = "Saco", quantidade = 5m, medida = "kg" } } });

        var primeira = await EntrarAsync(client, tokens.Estoquista, farinha.Id, new { quantidade = 2m, medida = "Saco", valorTotalCentavos = 4000, motivo = "  Compra sem nota  ", chave = Guid.NewGuid() });
        var segunda = await EntrarAsync(client, tokens.Estoquista, farinha.Id, new { quantidade = 2.5m, medida = "kg", motivo = "Doação", chave = Guid.NewGuid() });

        Assert.Equal((1, "entrada-manual", 10000m, 10000m, 4000L, 4000L, "Compra sem nota", "estoquista"), (primeira.Sequencia, primeira.Tipo, primeira.Quantidade, primeira.SaldoQuantidade, primeira.ValorCentavos, primeira.SaldoValorCentavos, primeira.Motivo, primeira.Quem));
        Assert.Equal((2, 2500m, 12500m, 1000L, 5000L), (segunda.Sequencia, segunda.Quantidade, segunda.SaldoQuantidade, segunda.ValorCentavos, segunda.SaldoValorCentavos));
        var item = Assert.Single(await ListAsync(client, tokens.Estoquista));
        Assert.Equal(new SaldoNaTela(12500m, 0m, 12500m, false), item.Saldo);
        Assert.Equal(new Custo(5000, 400, "kg"), item.Custo);
        var extrato = await ExtratoAsync(client, tokens.Estoquista, farinha.Id);
        Assert.Equal([segunda.Id, primeira.Id], extrato.Movimentos.Select(m => m.Id));
        Assert.Null(extrato.Proxima);
        Assert.Equal([primeira.Id], (await ExtratoAsync(client, tokens.Estoquista, farinha.Id, antes: 2)).Movimentos.Select(m => m.Id));

        // Without the cost permission: quantities yes, values never.
        var semCusto = await ExtratoAsync(client, tokens.SemCusto, farinha.Id);
        Assert.All(semCusto.Movimentos, m => Assert.Equal((null, null), (m.ValorCentavos, m.SaldoValorCentavos)));
        var visto = Assert.Single(await ListAsync(client, tokens.SemCusto));
        Assert.Equal((item.Saldo, null), (visto.Saldo, visto.Custo));
        Assert.Equal(["estoque:entrada-manual", "estoque:entrada-manual"], await QueryAsync("SELECT acao FROM auditoria_registros WHERE acao LIKE 'estoque:%' ORDER BY sequencia", r => r.GetString(0)));
    }

    [Fact]
    public async Task Repeating_the_key_writes_nothing_and_the_same_key_for_something_else_is_refused()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var limao = await CreateAsync(client, tokens.Estoquista, Novo("Limão"));
        var sal = await CreateAsync(client, tokens.Estoquista, Novo("Sal"));
        var chave = Guid.NewGuid();
        var corpo = new { quantidade = 10m, motivo = "Compra sem nota", chave };

        var concorrentes = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => SendAsync(client, HttpMethod.Post, Entradas(limao.Id), tokens.Estoquista, corpo)));

        Assert.Equal(1, concorrentes.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(5, concorrentes.Count(r => r.StatusCode == HttpStatusCode.OK));
        var ids = new HashSet<Guid>();
        foreach (var resposta in concorrentes)
        {
            ids.Add((await resposta.Content.ReadFromJsonAsync<Lancado>())!.Id);
            resposta.Dispose();
        }

        Assert.Single(ids);
        await AssertErrorAsync(client, HttpMethod.Post, Entradas(limao.Id), tokens.Estoquista, new { quantidade = 11m, motivo = "Compra sem nota", chave }, HttpStatusCode.Conflict, "chave-reutilizada");
        await AssertErrorAsync(client, HttpMethod.Post, Entradas(sal.Id), tokens.Estoquista, corpo, HttpStatusCode.Conflict, "chave-reutilizada");
        Assert.Equal(10m, (await ListAsync(client, tokens.Estoquista)).Single(i => i.Id == limao.Id).Saldo!.Quantidade);
        Assert.Single((await ExtratoAsync(client, tokens.Estoquista, limao.Id)).Movimentos);
        Assert.Single(await QueryAsync("SELECT 1 FROM auditoria_registros WHERE acao = 'estoque:entrada-manual'", r => r.GetInt32(0)));
    }

    [Fact]
    public async Task Concurrent_entries_of_one_item_lose_nothing()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var limao = await CreateAsync(client, tokens.Estoquista, Novo("Limão"));

        await Task.WhenAll(Enumerable.Range(1, 12).Select(i => EntrarAsync(client, tokens.Estoquista, limao.Id, new { quantidade = (decimal)i, valorTotalCentavos = i * 10, motivo = "Compra sem nota", chave = Guid.NewGuid() })));

        var item = Assert.Single(await ListAsync(client, tokens.Estoquista));
        Assert.Equal((78m, 780L), (item.Saldo!.Quantidade, item.Custo!.ValorEmEstoqueCentavos));
        var movimentos = (await ExtratoAsync(client, tokens.Estoquista, limao.Id)).Movimentos;
        Assert.Equal(Enumerable.Range(1, 12).Select(i => (long)i).Reverse(), movimentos.Select(m => m.Sequencia));
        Assert.Equal(78m, movimentos[0].SaldoQuantidade);
    }

    [Fact]
    public async Task A_reversal_with_a_reason_undoes_an_entry_exactly_once()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var limao = await CreateAsync(client, tokens.Estoquista, Novo("Limão"));
        await EntrarAsync(client, tokens.Dono, limao.Id, new { quantidade = 10m, valorTotalCentavos = 100, motivo = "Compra sem nota", chave = Guid.NewGuid() });
        var errada = await EntrarAsync(client, tokens.Dono, limao.Id, new { quantidade = 5m, valorTotalCentavos = 999, motivo = "Compra sem nota", chave = Guid.NewGuid() });
        var url = Estorno(limao.Id, errada.Id);
        var chave = Guid.NewGuid();

        await AssertErrorAsync(client, HttpMethod.Post, url, tokens.Dono, new { motivo = " ", chave }, HttpStatusCode.BadRequest, "invalido");
        using var feito = await SendAsync(client, HttpMethod.Post, url, tokens.Dono, new { motivo = "Digitei errado", chave });
        Assert.Equal(HttpStatusCode.Created, feito.StatusCode);
        var estorno = (await feito.Content.ReadFromJsonAsync<Lancado>())!;
        Assert.Equal(("estorno", -5m, 10m, -999L, 100L, errada.Id), (estorno.Tipo, estorno.Quantidade, estorno.SaldoQuantidade, estorno.ValorCentavos, estorno.SaldoValorCentavos, estorno.EstornaId));
        using var repetido = await SendAsync(client, HttpMethod.Post, url, tokens.Dono, new { motivo = "Digitei errado", chave });
        Assert.Equal(HttpStatusCode.OK, repetido.StatusCode);
        await AssertErrorAsync(client, HttpMethod.Post, url, tokens.Dono, new { motivo = "De novo", chave = Guid.NewGuid() }, HttpStatusCode.Conflict, "ja-estornado");
        await AssertErrorAsync(client, HttpMethod.Post, Estorno(limao.Id, estorno.Id), tokens.Dono, new { motivo = "Desfazer", chave = Guid.NewGuid() }, HttpStatusCode.Conflict, "nao-estornavel");
        await AssertErrorAsync(client, HttpMethod.Post, Estorno(limao.Id, Guid.NewGuid()), tokens.Dono, new { motivo = "Nada", chave = Guid.NewGuid() }, HttpStatusCode.NotFound, "nao-encontrado");

        var extrato = (await ExtratoAsync(client, tokens.Dono, limao.Id)).Movimentos;
        Assert.Equal(3, extrato.Count);
        Assert.Equal(estorno.Id, extrato.Single(m => m.Id == errada.Id).EstornadoPorId);
        Assert.Equal(10m, Assert.Single(await ListAsync(client, tokens.Dono)).Saldo!.Quantidade);
        Assert.Single(await QueryAsync("SELECT 1 FROM auditoria_registros WHERE acao = 'estoque:estornar-movimento'", r => r.GetInt32(0)));
    }

    [Fact]
    public async Task The_application_can_neither_edit_nor_delete_a_movement()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var limao = await CreateAsync(client, tokens.Estoquista, Novo("Limão"));
        var entrada = await EntrarAsync(client, tokens.Estoquista, limao.Id, new { quantidade = 1m, motivo = "Doação", chave = Guid.NewGuid() });

        foreach (var sql in new[] { "UPDATE estoque_movimentos SET quantidade = 9 WHERE id = @i", "DELETE FROM estoque_movimentos WHERE id = @i" })
        {
            await using var source = NpgsqlDataSource.Create(_appConnection);
            await using var tx = await new TenantDatabase(source).BeginAsync(new OrganizationContext(OrgA, UnitA));
            Assert.Equal("42501", (await Assert.ThrowsAsync<PostgresException>(() => Exec(tx, sql, ("i", entrada.Id)))).SqlState);
        }
    }

    [Fact]
    public async Task A_balance_that_stops_matching_its_movements_is_flagged_by_the_worker()
    {
        await using var api = new Api(_appConnection, intervalo: "1");
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var limao = await CreateAsync(client, tokens.Estoquista, Novo("Limão"));
        await EntrarAsync(client, tokens.Estoquista, limao.Id, new { quantidade = 10m, motivo = "Doação", chave = Guid.NewGuid() });
        await AsOwnerAsync(OrgA, UnitA, tx => Exec(tx, "UPDATE estoque_saldos SET quantidade = 99"));
        await EntrarAsync(client, tokens.Estoquista, limao.Id, new { quantidade = 1m, motivo = "Doação", chave = Guid.NewGuid() });

        await EsperarAsync(async () => (await ListAsync(client, tokens.Estoquista))[0].Saldo!.Divergente);

        Assert.Single(await QueryAsync("SELECT 1 FROM outbox_eventos WHERE tipo = 'estoque.saldo-divergente'", r => r.GetInt32(0)));
        // Put right by hand: the next check clears the mark.
        await AsOwnerAsync(OrgA, UnitA, tx => Exec(tx, "UPDATE estoque_saldos SET quantidade = 11"));
        await EntrarAsync(client, tokens.Estoquista, limao.Id, new { quantidade = 1m, motivo = "Doação", chave = Guid.NewGuid() });
        await EsperarAsync(async () => !(await ListAsync(client, tokens.Estoquista))[0].Saldo!.Divergente);
    }

    [Fact]
    public async Task Bad_entries_and_items_that_do_not_take_stock_write_nothing()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var limao = await CreateAsync(client, tokens.Estoquista, Novo("Limão"));
        var gelo = await CreateAsync(client, tokens.Estoquista, new { nome = "Gelo", categoria = "X", unidadeBase = "un", controlaEstoque = false });
        var velho = await CreateAsync(client, tokens.Estoquista, Novo("Velho"));
        using var desativado = await SendAsync(client, HttpMethod.Put, $"{Rota}/{velho.Id}/ativo", tokens.Estoquista, new { ativo = false, versao = 1 });
        var chave = Guid.NewGuid();

        foreach (var corpo in new object[]
        {
            new { quantidade = 0m, motivo = "Doação", chave },
            new { quantidade = -1m, motivo = "Doação", chave },
            new { quantidade = 1.0001m, motivo = "Doação", chave },
            new { quantidade = 1m, motivo = "ab", chave },
            new { quantidade = 1m, chave },
            new { quantidade = 1m, medida = "kg", motivo = "Doação", chave },
            new { quantidade = 1m, valorTotalCentavos = -1, motivo = "Doação", chave },
            new { quantidade = 1m, motivo = "Doação", chave = Guid.Empty },
        })
        {
            await AssertErrorAsync(client, HttpMethod.Post, Entradas(limao.Id), tokens.Estoquista, corpo, HttpStatusCode.BadRequest, "invalido");
        }

        var boa = new { quantidade = 1m, motivo = "Doação", chave };
        await AssertErrorAsync(client, HttpMethod.Post, Entradas(gelo.Id), tokens.Estoquista, boa, HttpStatusCode.Conflict, "sem-controle");
        await AssertErrorAsync(client, HttpMethod.Post, Entradas(velho.Id), tokens.Estoquista, boa, HttpStatusCode.Conflict, "insumo-inativo");
        Assert.Empty(await QueryAsync("SELECT 1 FROM estoque_movimentos", r => r.GetInt32(0)));
    }

    [Fact]
    public async Task Movements_need_session_permission_and_stay_in_their_organization()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var limao = await CreateAsync(client, tokens.Estoquista, Novo("Limão"));
        var entrada = await EntrarAsync(client, tokens.Estoquista, limao.Id, new { quantidade = 1m, motivo = "Doação", chave = Guid.NewGuid() });
        var nova = new { quantidade = 1m, motivo = "Doação", chave = Guid.NewGuid() };
        var desfazer = new { motivo = "Errado", chave = Guid.NewGuid() };
        var rotas = new (HttpMethod Method, string Path, object? Body)[]
        {
            (HttpMethod.Get, Movimentos(limao.Id), null),
            (HttpMethod.Post, Entradas(limao.Id), nova),
            (HttpMethod.Post, Estorno(limao.Id, entrada.Id), desfazer),
        };

        foreach (var (method, path, body) in rotas)
        {
            using var anonimo = await SendAsync(client, method, path, null, body);
            Assert.Equal(HttpStatusCode.Unauthorized, anonimo.StatusCode);
            using var garcom = await SendAsync(client, method, path, tokens.Garcom, body);
            Assert.Equal(HttpStatusCode.Forbidden, garcom.StatusCode);
            Assert.Empty(await garcom.Content.ReadAsStringAsync());
            using var outra = await SendAsync(client, method, path, tokens.DonoB, body);
            Assert.Equal(HttpStatusCode.NotFound, outra.StatusCode);
        }

        using var soVe = await SendAsync(client, HttpMethod.Post, Entradas(limao.Id), tokens.SemCusto, nova);
        Assert.Equal(HttpStatusCode.Forbidden, soVe.StatusCode);
        // Reversing is the manager's, not the stock keeper's.
        using var estoquista = await SendAsync(client, HttpMethod.Post, Estorno(limao.Id, entrada.Id), tokens.Estoquista, desfazer);
        Assert.Equal(HttpStatusCode.Forbidden, estoquista.StatusCode);
        Assert.Single((await ExtratoAsync(client, tokens.Dono, limao.Id)).Movimentos);
    }

    [Fact]
    public async Task The_book_writes_a_batch_with_exits_whole_or_not_at_all()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var limao = await CreateAsync(client, tokens.Estoquista, Novo("Limão"));
        var sal = await CreateAsync(client, tokens.Estoquista, Novo("Sal"));
        var livro = api.Services.GetRequiredService<LivroDeEstoque>();
        var request = new FakeRequest(DonoA, new OrganizationContext(OrgA, UnitA));
        var origem = new OrigemDoMovimento("compra", Guid.NewGuid());

        var feitos = await livro.LancarAsync(request,
        [
            new LancamentoDeEntrada(UnitA, limao.Id, "t:1", "Compra 1", "entrada-compra", 3m, 100) { Origem = origem },
            new LancamentoDeSaida(UnitA, limao.Id, "t:2", "Venda 1", "saida-venda", 1m),
            new LancamentoDeSaida(UnitA, sal.Id, "t:3", "Venda 1", "saida-venda", 2m),
        ]);

        Assert.Equal([(1L, 3m, 100L), (2L, 2m, 67L), (1L, -2m, 0L)], feitos.Select(f => (f.Movimento.Sequencia, f.Movimento.SaldoQuantidade, f.Movimento.SaldoValorCentavos)));
        Assert.Equal(origem, feitos[0].Movimento.Origem);
        var recusa = await Assert.ThrowsAsync<MovimentoRecusadoException>(() => livro.LancarAsync(request,
        [
            new LancamentoDeSaida(UnitA, sal.Id, "t:4", "Venda 2", "saida-venda", 1m),
            new LancamentoDeEstorno(UnitA, sal.Id, "t:5", "Estorno", feitos[0].Movimento.Id),
        ]));
        Assert.Equal(RecusaDoMovimento.NaoEncontrado, recusa.Recusa);
        Assert.Equal(-2m, (await ListAsync(client, tokens.Dono)).Single(i => i.Id == sal.Id).Saldo!.Quantidade);
        // A movement of a purchase is undone by the purchase, not by the manual route.
        await AssertErrorAsync(client, HttpMethod.Post, Estorno(limao.Id, feitos[0].Movimento.Id), tokens.Dono, new { motivo = "Errado", chave = Guid.NewGuid() }, HttpStatusCode.Conflict, "nao-estornavel");
    }

    private sealed record SaldoNaTela(decimal Quantidade, decimal Reservado, decimal Disponivel, bool Divergente);

    private sealed record Lancado(Guid Id, long Sequencia, string Tipo, decimal Quantidade, decimal SaldoQuantidade, string Motivo, string Quem, DateTimeOffset Quando, Guid? EstornaId, Guid? EstornadoPorId, long? ValorCentavos, long? SaldoValorCentavos);

    private sealed record Pagina(List<Lancado> Movimentos, long? Proxima);

    private static string Movimentos(Guid insumo) => $"{Rota}/{insumo}/movimentos";

    private static string Entradas(Guid insumo) => $"{Rota}/{insumo}/entradas";

    private static string Estorno(Guid insumo, Guid movimento) => $"{Rota}/{insumo}/movimentos/{movimento}/estorno";

    private static async Task<Lancado> EntrarAsync(HttpClient client, string token, Guid insumo, object body)
    {
        using var response = await SendAsync(client, HttpMethod.Post, Entradas(insumo), token, body);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<Lancado>())!;
    }

    private static async Task<Pagina> ExtratoAsync(HttpClient client, string token, Guid insumo, long? antes = null)
    {
        using var response = await SendAsync(client, HttpMethod.Get, antes is null ? Movimentos(insumo) : $"{Movimentos(insumo)}?antes={antes}", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<Pagina>())!;
    }

    private static async Task EsperarAsync(Func<Task<bool>> condicao)
    {
        for (var tentativa = 0; tentativa < 150; tentativa++)
        {
            if (await condicao())
            {
                return;
            }

            await Task.Delay(100);
        }

        Assert.Fail("The expected state did not happen within 15 s.");
    }
}
