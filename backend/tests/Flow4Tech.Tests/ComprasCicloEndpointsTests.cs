using System.Net;
using System.Net.Http.Json;

namespace Flow4Tech.Tests;

/// <summary>F4-0202: scheduled and on-credit purchases, partial receipt, cancel, reversal and price history through the real routes.</summary>
public sealed partial class InsumosEndpointsTests
{
    private const string Precos = "/compras/precos";

    private static readonly DateTimeOffset Previsto = new(2026, 12, 20, 13, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task A_scheduled_purchase_waits_and_is_received_in_parts_each_entering_the_stock_once()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var farinha = await CreateAsync(client, tokens.Estoquista, new { nome = "Farinha", categoria = "Mercearia", unidadeBase = "g", embalagens = new[] { new { nome = "Saco", quantidade = 5m, medida = "kg" } } });
        var fornecedor = await FornecedorAsync(client, tokens.Estoquista, new { nome = "Alvorada" });

        var compra = await ComprarAsync(client, tokens.Estoquista, Agendada(fornecedor.Id, farinha.Id, 4m, 8000, "Saco"));

        Assert.Equal(("agendada", "aguardando", (DateTimeOffset?)Previsto, 8000L, 0L), (compra.Tipo, compra.Situacao, compra.PrevistoPara, compra.TotalCentavos, compra.RecebidoCentavos));
        Assert.Empty((await ExtratoAsync(client, tokens.Estoquista, farinha.Id)).Movimentos);
        Assert.Empty(await QueryAsync("SELECT 1 FROM outbox_eventos WHERE tipo = 'compra.recebida'", r => r.GetInt32(0)));

        var chave = Guid.NewGuid();
        var corpo = new { chave, itens = new[] { new { linha = 1, quantidade = 1m } } };
        var respostas = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => SendAsync(client, HttpMethod.Post, Recebimentos(compra.Id), tokens.Estoquista, corpo)));
        Assert.All(respostas, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        foreach (var r in respostas)
        {
            r.Dispose();
        }

        var parcial = Assert.Single((await ListaDeComprasAsync(client, tokens.Estoquista)).Compras);
        Assert.Equal(("parcial", 2000L), (parcial.Situacao, parcial.RecebidoCentavos));
        Assert.Equal((5000m, (long?)2000, true), (parcial.Itens[0].QuantidadeRecebidaNaBase, parcial.Itens[0].ValorRecebidoCentavos, parcial.Itens[0].EntrouNoEstoque));
        await AssertErrorAsync(client, HttpMethod.Post, Recebimentos(compra.Id), tokens.Estoquista, new { chave, itens = new[] { new { linha = 1, quantidade = 2m } } }, HttpStatusCode.Conflict, "chave-reutilizada");

        // The rest, charged differently from the order.
        var fim = await AcaoAsync(client, tokens.Estoquista, Recebimentos(compra.Id), new { chave = Guid.NewGuid(), itens = new[] { new { linha = 1, quantidade = 3m, valorTotalCentavos = 6600 } } });

        Assert.Equal(("recebida", 8600L, 2), (fim.Situacao, fim.RecebidoCentavos, fim.Recebimentos.Count));
        var item = Assert.Single(await ListAsync(client, tokens.Estoquista));
        Assert.Equal(20000m, item.Saldo!.Quantidade);
        Assert.Equal(new Custo(8600, 430, "kg"), item.Custo);
        Assert.Equal(2, (await ExtratoAsync(client, tokens.Estoquista, farinha.Id)).Movimentos.Count);
        Assert.Equal(2, (await QueryAsync("SELECT 1 FROM outbox_eventos WHERE tipo = 'compra.recebida'", r => r.GetInt32(0))).Count);
        Assert.Equal(["compra:registrar", "compra:receber", "compra:receber"], await AcoesAsync(compra.Id));
        await AssertErrorAsync(client, HttpMethod.Post, Recebimentos(compra.Id), tokens.Estoquista, new { chave = Guid.NewGuid(), itens = new[] { new { linha = 1, quantidade = 1m } } }, HttpStatusCode.Conflict, "situacao-nao-permite");
    }

    [Fact]
    public async Task A_divergence_needs_a_note_and_the_purchase_may_be_closed_without_the_rest()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var limao = await CreateAsync(client, tokens.Estoquista, Novo("Limão"));
        var fornecedor = await FornecedorAsync(client, tokens.Estoquista, new { nome = "Alvorada" });
        var compra = await ComprarAsync(client, tokens.Estoquista, Agendada(fornecedor.Id, limao.Id, 300m, 21000));
        var url = Recebimentos(compra.Id);

        foreach (var corpo in new object[]
        {
            new { chave = Guid.NewGuid(), itens = Array.Empty<object>() },
            new { chave = Guid.NewGuid(), itens = Array.Empty<object>(), encerrar = true, observacao = "Nada veio" },
            new { chave = Guid.Empty, itens = new[] { new { linha = 1, quantidade = 1m } } },
            new { chave = Guid.NewGuid(), itens = new[] { new { linha = 2, quantidade = 1m } } },
            new { chave = Guid.NewGuid(), itens = new[] { new { linha = 1, quantidade = 0m } } },
            new { chave = Guid.NewGuid(), itens = new[] { new { linha = 1, quantidade = 1m }, new { linha = 1, quantidade = 1m } } },
            new { chave = Guid.NewGuid(), itens = new[] { new { linha = 1, quantidade = 301m } } },
            new { chave = Guid.NewGuid(), itens = new[] { new { linha = 1, quantidade = 200m } }, encerrar = true },
        })
        {
            await AssertErrorAsync(client, HttpMethod.Post, url, tokens.Estoquista, corpo, HttpStatusCode.BadRequest, "invalido");
        }

        await AcaoAsync(client, tokens.Estoquista, url, new { chave = Guid.NewGuid(), itens = new[] { new { linha = 1, quantidade = 200m } } });
        var fim = await AcaoAsync(client, tokens.Estoquista, url, new { chave = Guid.NewGuid(), encerrar = true, observacao = "Veio 200 de 300" });

        Assert.Equal(("recebida", 14000L, "Veio 200 de 300"), (fim.Situacao, fim.RecebidoCentavos, fim.Recebimentos[^1].Observacao));
        Assert.Equal(200m, Assert.Single(await ListAsync(client, tokens.Estoquista)).Saldo!.Quantidade);
    }

    [Fact]
    public async Task An_on_credit_purchase_is_received_at_once_and_keeps_its_due_date()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var limao = await CreateAsync(client, tokens.Estoquista, Novo("Limão"));
        var fornecedor = await FornecedorAsync(client, tokens.Estoquista, new { nome = "Alvorada" });
        var itens = new[] { new { insumoId = limao.Id, quantidade = 10m, valorTotalCentavos = 500 } };

        var compra = await ComprarAsync(client, tokens.Estoquista, new { fornecedorId = fornecedor.Id, chave = Guid.NewGuid(), tipo = "prazo", venceEm = "2027-01-05", itens });

        Assert.Equal(("prazo", "recebida", "2027-01-05", 500L), (compra.Tipo, compra.Situacao, compra.VenceEm, compra.RecebidoCentavos));
        Assert.Equal(10m, Assert.Single(await ListAsync(client, tokens.Estoquista)).Saldo!.Quantidade);
        Assert.Single(await QueryAsync("SELECT 1 FROM outbox_eventos o WHERE tipo = 'compra.recebida' AND o::text LIKE '%2027-01-05%'", r => r.GetInt32(0)));
        foreach (var corpo in new object[]
        {
            new { fornecedorId = fornecedor.Id, chave = Guid.NewGuid(), tipo = "prazo", itens },
            new { fornecedorId = fornecedor.Id, chave = Guid.NewGuid(), tipo = "agendada", itens },
            new { fornecedorId = fornecedor.Id, chave = Guid.NewGuid(), tipo = "vista", venceEm = "2027-01-05", itens },
            new { fornecedorId = fornecedor.Id, chave = Guid.NewGuid(), tipo = "prazo", venceEm = "2027-01-05", previstoPara = Previsto, itens },
            new { fornecedorId = fornecedor.Id, chave = Guid.NewGuid(), tipo = "outra", itens },
        })
        {
            await AssertErrorAsync(client, HttpMethod.Post, Compras, tokens.Estoquista, corpo, HttpStatusCode.BadRequest, "invalido");
        }
    }

    [Fact]
    public async Task Only_a_purchase_not_received_is_cancelled()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var limao = await CreateAsync(client, tokens.Estoquista, Novo("Limão"));
        var fornecedor = await FornecedorAsync(client, tokens.Estoquista, new { nome = "Alvorada" });
        var agendada = await ComprarAsync(client, tokens.Estoquista, Agendada(fornecedor.Id, limao.Id, 10m, 500));
        var parcial = await ComprarAsync(client, tokens.Estoquista, Agendada(fornecedor.Id, limao.Id, 10m, 500));
        await AcaoAsync(client, tokens.Estoquista, Recebimentos(parcial.Id), new { chave = Guid.NewGuid(), itens = new[] { new { linha = 1, quantidade = 4m } } });
        var recebida = await ComprarAsync(client, tokens.Estoquista, Pedido(fornecedor.Id, limao.Id));

        await AssertErrorAsync(client, HttpMethod.Post, Cancelamento(agendada.Id), tokens.Dono, new { motivo = "  " }, HttpStatusCode.BadRequest, "invalido");
        var cancelada = await AcaoAsync(client, tokens.Dono, Cancelamento(agendada.Id), new { motivo = "Sem estoque no fornecedor" });
        await AcaoAsync(client, tokens.Dono, Cancelamento(agendada.Id), new { motivo = "Sem estoque no fornecedor" });

        Assert.Equal(("cancelada", "Sem estoque no fornecedor"), (cancelada.Situacao, cancelada.MotivoDoFim));
        Assert.Equal(["compra:registrar", "compra:cancelar"], await AcoesAsync(agendada.Id));
        foreach (var id in new[] { parcial.Id, recebida.Id })
        {
            await AssertErrorAsync(client, HttpMethod.Post, Cancelamento(id), tokens.Dono, new { motivo = "Errado" }, HttpStatusCode.Conflict, "ja-recebida");
        }

        await AssertErrorAsync(client, HttpMethod.Post, Recebimentos(agendada.Id), tokens.Estoquista, new { chave = Guid.NewGuid(), itens = new[] { new { linha = 1, quantidade = 1m } } }, HttpStatusCode.Conflict, "situacao-nao-permite");
        await AssertErrorAsync(client, HttpMethod.Post, EstornoDaCompra(agendada.Id), tokens.Dono, new { motivo = "Errado" }, HttpStatusCode.Conflict, "situacao-nao-permite");
    }

    [Fact]
    public async Task Reversing_a_received_purchase_undoes_stock_and_average_cost_once_and_publishes_the_event()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var limao = await CreateAsync(client, tokens.Estoquista, Novo("Limão"));
        var fornecedor = await FornecedorAsync(client, tokens.Estoquista, new { nome = "Alvorada" });
        await ComprarAsync(client, tokens.Estoquista, new { fornecedorId = fornecedor.Id, chave = Guid.NewGuid(), itens = new[] { new { insumoId = limao.Id, quantidade = 10m, valorTotalCentavos = 1000 } } });
        var antes = Assert.Single(await ListAsync(client, tokens.Dono));
        var compra = await ComprarAsync(client, tokens.Estoquista, Agendada(fornecedor.Id, limao.Id, 10m, 3000));
        foreach (var quantidade in new[] { 4m, 6m })
        {
            await AcaoAsync(client, tokens.Estoquista, Recebimentos(compra.Id), new { chave = Guid.NewGuid(), itens = new[] { new { linha = 1, quantidade } } });
        }

        var respostas = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => SendAsync(client, HttpMethod.Post, EstornoDaCompra(compra.Id), tokens.Dono, new { motivo = "Nota errada" })));
        Assert.All(respostas, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        foreach (var r in respostas)
        {
            r.Dispose();
        }

        var depois = Assert.Single(await ListAsync(client, tokens.Dono));
        Assert.Equal((antes.Saldo!.Quantidade, antes.Custo), (depois.Saldo!.Quantidade, depois.Custo));
        Assert.Equal(["estorno", "estorno"], (await ExtratoAsync(client, tokens.Dono, limao.Id)).Movimentos.Take(2).Select(m => m.Tipo));
        Assert.Equal("estornada", (await ListaDeComprasAsync(client, tokens.Dono)).Compras[0].Situacao);
        Assert.Single(await QueryAsync($"SELECT 1 FROM outbox_eventos o WHERE tipo = 'compra.estornada' AND o::text LIKE '%{compra.Id:D}%'", r => r.GetInt32(0)));
        Assert.Equal(["compra:registrar", "compra:receber", "compra:receber", "compra:estornar"], await AcoesAsync(compra.Id));
    }

    [Fact]
    public async Task The_price_history_follows_what_was_received_by_item_and_supplier()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var farinha = await CreateAsync(client, tokens.Estoquista, new { nome = "Farinha", categoria = "X", unidadeBase = "g" });
        var alvorada = await FornecedorAsync(client, tokens.Estoquista, new { nome = "Alvorada" });
        var sul = await FornecedorAsync(client, tokens.Estoquista, new { nome = "Sul" });
        await ComprarAsync(client, tokens.Estoquista, new { fornecedorId = alvorada.Id, chave = Guid.NewGuid(), itens = new[] { new { insumoId = farinha.Id, quantidade = 2m, medida = "kg", valorTotalCentavos = 1000 } } });
        var estornada = await ComprarAsync(client, tokens.Estoquista, Pedido(sul.Id, farinha.Id));
        await AcaoAsync(client, tokens.Dono, EstornoDaCompra(estornada.Id), new { motivo = "Errado" });
        await ComprarAsync(client, tokens.Estoquista, Agendada(sul.Id, farinha.Id, 1m, 999));
        var daSul = await ComprarAsync(client, tokens.Estoquista, new { fornecedorId = sul.Id, chave = Guid.NewGuid(), itens = new[] { new { insumoId = farinha.Id, quantidade = 1m, medida = "kg", valorTotalCentavos = 700 } } });

        var porInsumo = await PrecosAsync(client, tokens.Estoquista, $"insumoId={farinha.Id}");

        Assert.Equal([("Sul", 700L, "kg", daSul.Numero), ("Alvorada", 500L, "kg", 1L)], porInsumo.Select(p => (p.Fornecedor, p.PrecoCentavos, p.Por, p.Numero)));
        Assert.Equal(["Alvorada"], (await PrecosAsync(client, tokens.Estoquista, $"fornecedorId={alvorada.Id}")).Select(p => p.Fornecedor));
        Assert.Equal(3, (await ListaDeComprasAsync(client, tokens.Estoquista, filtro: $"fornecedorId={sul.Id}")).Compras.Count);
        using var semFiltro = await SendAsync(client, HttpMethod.Get, Precos, tokens.Estoquista);
        Assert.Equal(HttpStatusCode.BadRequest, semFiltro.StatusCode);
        Assert.Empty(await PrecosAsync(client, tokens.DonoB, $"insumoId={farinha.Id}"));
    }

    [Fact]
    public async Task The_new_purchase_routes_need_session_permission_and_stay_in_their_organization()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var limao = await CreateAsync(client, tokens.Estoquista, Novo("Limão"));
        var fornecedor = await FornecedorAsync(client, tokens.Estoquista, new { nome = "Alvorada" });
        var agendada = await ComprarAsync(client, tokens.Estoquista, Agendada(fornecedor.Id, limao.Id, 10m, 500));
        var recebida = await ComprarAsync(client, tokens.Estoquista, Pedido(fornecedor.Id, limao.Id));
        var rotas = new (HttpMethod Method, string Path, object? Body)[]
        {
            (HttpMethod.Post, Recebimentos(agendada.Id), new { chave = Guid.NewGuid(), itens = new[] { new { linha = 1, quantidade = 1m } } }),
            (HttpMethod.Post, Cancelamento(agendada.Id), new { motivo = "Errado" }),
            (HttpMethod.Post, EstornoDaCompra(recebida.Id), new { motivo = "Errado" }),
            (HttpMethod.Get, $"{Precos}?insumoId={limao.Id}", null),
        };

        foreach (var (method, path, body) in rotas)
        {
            using var anonimo = await SendAsync(client, method, path, null, body);
            Assert.Equal(HttpStatusCode.Unauthorized, anonimo.StatusCode);
            using var garcom = await SendAsync(client, method, path, tokens.Garcom, body);
            Assert.Equal(HttpStatusCode.Forbidden, garcom.StatusCode);
            Assert.Empty(await garcom.Content.ReadAsStringAsync());
        }

        // The stock keeper neither cancels nor reverses (02d).
        foreach (var path in new[] { Cancelamento(agendada.Id), EstornoDaCompra(recebida.Id) })
        {
            using var estoquista = await SendAsync(client, HttpMethod.Post, path, tokens.Estoquista, new { motivo = "Errado" });
            Assert.Equal(HttpStatusCode.Forbidden, estoquista.StatusCode);
        }

        foreach (var (method, path, body) in rotas.Take(3))
        {
            await AssertErrorAsync(client, method, path, tokens.DonoB, body!, HttpStatusCode.NotFound, "nao-encontrado");
        }

        // Scheduling needs only compra:criar; buying on credit also receives. Without the price permission no value leaves.
        var soCria = await PerfilAsync(api, "So cria", "fornecedor:ver", "compra:criar");
        var semPreco = await ComprarAsync(client, soCria, Agendada(fornecedor.Id, limao.Id, 1m, 987654));
        Assert.Null(semPreco.TotalCentavos);
        Assert.Null(semPreco.RecebidoCentavos);
        using var prazo = await SendAsync(client, HttpMethod.Post, Compras, soCria, new { fornecedorId = fornecedor.Id, chave = Guid.NewGuid(), tipo = "prazo", venceEm = "2027-01-05", itens = new[] { new { insumoId = limao.Id, quantidade = 1m, valorTotalCentavos = 1 } } });
        Assert.Equal(HttpStatusCode.Forbidden, prazo.StatusCode);
        Assert.Equal(1m, Assert.Single(await ListAsync(client, tokens.Dono)).Saldo!.Quantidade);
    }

    private static string Recebimentos(Guid compra) => $"{Compras}/{compra}/recebimentos";

    private static string Cancelamento(Guid compra) => $"{Compras}/{compra}/cancelamento";

    private static string EstornoDaCompra(Guid compra) => $"{Compras}/{compra}/estorno";

    private static object Agendada(Guid fornecedor, Guid insumo, decimal quantidade, long valor, string? medida = null) =>
        new { fornecedorId = fornecedor, chave = Guid.NewGuid(), tipo = "agendada", previstoPara = Previsto, itens = new[] { new { insumoId = insumo, quantidade, medida, valorTotalCentavos = valor } } };

    private Task<List<string>> AcoesAsync(Guid compra) =>
        QueryAsync($"SELECT acao FROM auditoria_registros WHERE objeto_id = '{compra:D}' ORDER BY sequencia", r => r.GetString(0));

    private static async Task<CompraNaTela> AcaoAsync(HttpClient client, string token, string url, object body)
    {
        using var response = await SendAsync(client, HttpMethod.Post, url, token, body);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CompraNaTela>())!;
    }

    private static async Task<List<PrecoNaTela>> PrecosAsync(HttpClient client, string token, string filtro)
    {
        using var response = await SendAsync(client, HttpMethod.Get, $"{Precos}?{filtro}", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<List<PrecoNaTela>>())!;
    }

    private sealed record PrecoNaTela(long Numero, string Fornecedor, string Insumo, decimal QuantidadeNaBase, long ValorCentavos, long PrecoCentavos, string Por);

    private sealed record RecebimentoNaTela(string Quem, DateTimeOffset Quando, string? Observacao);
}
