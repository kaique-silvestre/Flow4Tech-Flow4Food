using System.Net;
using System.Net.Http.Json;
using Flow4Tech.Compras.Infrastructure;
using Flow4Tech.Identidade.Application;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Authorization;
using Flow4Tech.Permissoes.Application;
using Flow4Tech.Permissoes.Domain;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Flow4Tech.Tests;

/// <summary>F4-0201: suppliers and the immediate purchase through the real routes (same fixture as the stock items).</summary>
public sealed partial class InsumosEndpointsTests
{
    private const string Fornecedores = "/compras/fornecedores";
    private const string Compras = "/compras";

    [Fact]
    public async Task A_supplier_is_registered_with_cnpj_contact_and_items_edited_deactivated_and_audited()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var limao = await CreateAsync(client, tokens.Estoquista, Novo("Limão"));
        var sal = await CreateAsync(client, tokens.Estoquista, Novo("Sal"));

        var criado = await FornecedorAsync(client, tokens.Estoquista, new { nome = "  Hortifruti Boa Safra ", cnpj = "11.222.333/0001-81", contato = "Rui", telefone = "(11) 99999-0000", email = "rui@boasafra.test", insumoIds = new[] { limao.Id, sal.Id, limao.Id } });

        Assert.Equal(("Hortifruti Boa Safra", "11222333000181", "Rui", "(11) 99999-0000", "rui@boasafra.test", true, 1), (criado.Nome, criado.Cnpj, criado.Contato, criado.Telefone, criado.Email, criado.Ativo, criado.Versao));
        Assert.Equal(new[] { limao.Id, sal.Id }.Order(), criado.InsumoIds.Order());

        using var editado = await SendAsync(client, HttpMethod.Put, $"{Fornecedores}/{criado.Id}", tokens.Estoquista, new { nome = "Boa Safra", insumoIds = new[] { sal.Id }, ativo = false, versao = 1 });
        Assert.Equal(HttpStatusCode.OK, editado.StatusCode);
        var lido = Assert.Single(await FornecedoresAsync(client, tokens.Estoquista));
        Assert.Equal(("Boa Safra", null, null, false, 2), (lido.Nome, lido.Cnpj, lido.Contato, lido.Ativo, lido.Versao));
        Assert.Equal([sal.Id], lido.InsumoIds);
        Assert.Equal(["fornecedor:criar", "fornecedor:alterar"], await QueryAsync($"SELECT acao FROM auditoria_registros WHERE objeto_id = '{criado.Id:D}' ORDER BY sequencia", r => r.GetString(0)));
    }

    [Fact]
    public async Task Bad_supplier_input_a_repeated_name_or_cnpj_and_a_stale_version_change_nothing()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        await FornecedorAsync(client, tokens.Estoquista, new { nome = "Distribuidora Água", cnpj = "11222333000181" });
        var outro = await FornecedorAsync(client, tokens.Estoquista, new { nome = "Outro" });

        foreach (var (corpo, status, codigo) in new (object, HttpStatusCode, string)[]
        {
            (new { nome = "A" }, HttpStatusCode.BadRequest, "invalido"),
            (new { nome = "Sal", cnpj = "11222333000182" }, HttpStatusCode.BadRequest, "invalido"),
            (new { nome = "Sal", insumoIds = new[] { Guid.NewGuid() } }, HttpStatusCode.BadRequest, "invalido"),
            (new { nome = "DISTRIBUIDORA AGUA" }, HttpStatusCode.Conflict, "nome-em-uso"),
            (new { nome = "Sal", cnpj = "11.222.333/0001-81" }, HttpStatusCode.Conflict, "cnpj-em-uso"),
        })
        {
            await AssertErrorAsync(client, HttpMethod.Post, Fornecedores, tokens.Estoquista, corpo, status, codigo);
        }

        var url = $"{Fornecedores}/{outro.Id}";
        await AssertErrorAsync(client, HttpMethod.Put, url, tokens.Estoquista, new { nome = "Outro", versao = 9 }, HttpStatusCode.Conflict, "versao-desatualizada");
        await AssertErrorAsync(client, HttpMethod.Put, url, tokens.Estoquista, new { nome = "Outro", cnpj = "11222333000181", versao = 1 }, HttpStatusCode.Conflict, "cnpj-em-uso");
        Assert.Equal(2, (await QueryAsync("SELECT 1 FROM auditoria_registros WHERE acao LIKE 'fornecedor:%'", r => r.GetInt32(0))).Count);
    }

    [Fact]
    public async Task An_immediate_purchase_enters_the_stock_moves_the_average_cost_and_publishes_the_event()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var farinha = await CreateAsync(client, tokens.Estoquista, new { nome = "Farinha", categoria = "Mercearia", unidadeBase = "g", embalagens = new[] { new { nome = "Saco", quantidade = 5m, medida = "kg" } } });
        var gelo = await CreateAsync(client, tokens.Estoquista, new { nome = "Gelo", categoria = "X", unidadeBase = "un", controlaEstoque = false });
        var fornecedor = await FornecedorAsync(client, tokens.Estoquista, new { nome = "Alvorada" });

        var compra = await ComprarAsync(client, tokens.Estoquista, new
        {
            fornecedorId = fornecedor.Id,
            chave = Guid.NewGuid(),
            itens = new object[]
            {
                new { insumoId = farinha.Id, quantidade = 2m, medida = "Saco", valorTotalCentavos = 4000 },
                new { insumoId = farinha.Id, quantidade = 2.5m, medida = "kg", valorTotalCentavos = 2000 },
                new { insumoId = gelo.Id, quantidade = 3m, valorTotalCentavos = 900 },
            },
        });

        Assert.Equal((1L, "vista", "recebida", "Alvorada", "estoquista", 6900L), (compra.Numero, compra.Tipo, compra.Situacao, compra.Fornecedor, compra.Quem, compra.TotalCentavos));
        Assert.Equal([("Farinha", 10000m, (long?)4000, true), ("Farinha", 2500m, 2000, true), ("Gelo", 3m, 900, false)], compra.Itens.Select(i => (i.Insumo, i.QuantidadeNaBase, i.ValorTotalCentavos, i.EntrouNoEstoque)));
        var item = (await ListAsync(client, tokens.Estoquista)).Single(i => i.Id == farinha.Id);
        Assert.Equal(12500m, item.Saldo!.Quantidade);
        Assert.Equal(new Custo(6000, 480, "kg"), item.Custo);
        var movimentos = (await ExtratoAsync(client, tokens.Estoquista, farinha.Id)).Movimentos;
        Assert.Equal([("entrada-compra", "Compra #1, Alvorada"), ("entrada-compra", "Compra #1, Alvorada")], movimentos.Select(m => (m.Tipo, m.Motivo)));
        Assert.Empty((await ExtratoAsync(client, tokens.Estoquista, gelo.Id)).Movimentos);
        Assert.Equal([$"compra:{compra.Id:N}:1|compra|{compra.Id:D}", $"compra:{compra.Id:N}:2|compra|{compra.Id:D}"], await QueryAsync("SELECT chave || '|' || origem_tipo || '|' || origem_id::text FROM estoque_movimentos ORDER BY chave", r => r.GetString(0)));
        Assert.Single(await QueryAsync($"SELECT 1 FROM outbox_eventos o WHERE tipo = 'compra.recebida' AND o::text LIKE '%{compra.Id:D}%'", r => r.GetInt32(0)));
        Assert.Equal(["compra:registrar"], await QueryAsync($"SELECT acao FROM auditoria_registros WHERE objeto_id = '{compra.Id:D}'", r => r.GetString(0)));

        // A movement born of a purchase is not undone by hand.
        await AssertErrorAsync(client, HttpMethod.Post, Estorno(farinha.Id, movimentos[0].Id), tokens.Dono, new { motivo = "Errado", chave = Guid.NewGuid() }, HttpStatusCode.Conflict, "nao-estornavel");
        var segunda = await ComprarAsync(client, tokens.Estoquista, Pedido(fornecedor.Id, gelo.Id));
        var pagina = await ListaDeComprasAsync(client, tokens.Estoquista);
        Assert.Equal([segunda.Id, compra.Id], pagina.Compras.Select(c => c.Id));
        Assert.Equal(2L, segunda.Numero);
        Assert.Null(pagina.Proxima);
        Assert.Equal([compra.Id], (await ListaDeComprasAsync(client, tokens.Estoquista, antes: 2)).Compras.Select(c => c.Id));
    }

    [Fact]
    public async Task Repeating_the_key_buys_once_and_the_same_key_for_something_else_is_refused()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var limao = await CreateAsync(client, tokens.Estoquista, Novo("Limão"));
        var fornecedor = await FornecedorAsync(client, tokens.Estoquista, new { nome = "Alvorada" });
        var chave = Guid.NewGuid();
        var corpo = Pedido(fornecedor.Id, limao.Id, 10m, chave);

        var respostas = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => SendAsync(client, HttpMethod.Post, Compras, tokens.Estoquista, corpo)));

        Assert.Equal(1, respostas.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(5, respostas.Count(r => r.StatusCode == HttpStatusCode.OK));
        foreach (var r in respostas)
        {
            r.Dispose();
        }

        await AssertErrorAsync(client, HttpMethod.Post, Compras, tokens.Estoquista, Pedido(fornecedor.Id, limao.Id, 11m, chave), HttpStatusCode.Conflict, "chave-reutilizada");
        Assert.Equal(10m, Assert.Single(await ListAsync(client, tokens.Estoquista)).Saldo!.Quantidade);
        Assert.Single((await ListaDeComprasAsync(client, tokens.Estoquista)).Compras);
        Assert.Single(await QueryAsync("SELECT 1 FROM outbox_eventos WHERE tipo = 'compra.recebida'", r => r.GetInt32(0)));
    }

    [Fact]
    public async Task A_purchase_with_a_bad_line_or_an_inactive_supplier_or_item_writes_nothing()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var limao = await CreateAsync(client, tokens.Estoquista, Novo("Limão"));
        var velho = await CreateAsync(client, tokens.Estoquista, Novo("Velho"));
        using var desativado = await SendAsync(client, HttpMethod.Put, $"{Rota}/{velho.Id}/ativo", tokens.Estoquista, new { ativo = false, versao = 1 });
        var fornecedor = await FornecedorAsync(client, tokens.Estoquista, new { nome = "Alvorada" });
        var parado = await FornecedorAsync(client, tokens.Estoquista, new { nome = "Parado" });
        using var parou = await SendAsync(client, HttpMethod.Put, $"{Fornecedores}/{parado.Id}", tokens.Estoquista, new { nome = "Parado", ativo = false, versao = 1 });
        var boa = new { insumoId = limao.Id, quantidade = 1m, valorTotalCentavos = 100 };

        foreach (var itens in new object[][]
        {
            [],
            [boa, new { insumoId = limao.Id, quantidade = 0m, valorTotalCentavos = 100 }],
            [boa, new { insumoId = limao.Id, quantidade = 1.0001m, valorTotalCentavos = 100 }],
            [boa, new { insumoId = limao.Id, quantidade = 1m, medida = "kg", valorTotalCentavos = 100 }],
            [boa, new { insumoId = limao.Id, quantidade = 1m, valorTotalCentavos = -1 }],
            [boa, new { insumoId = Guid.NewGuid(), quantidade = 1m, valorTotalCentavos = 100 }],
            [.. Enumerable.Repeat((object)boa, 101)],
        })
        {
            await AssertErrorAsync(client, HttpMethod.Post, Compras, tokens.Estoquista, new { fornecedorId = fornecedor.Id, chave = Guid.NewGuid(), itens }, HttpStatusCode.BadRequest, "invalido");
        }

        await AssertErrorAsync(client, HttpMethod.Post, Compras, tokens.Estoquista, new { fornecedorId = fornecedor.Id, chave = Guid.NewGuid(), itens = new object[] { boa, new { insumoId = velho.Id, quantidade = 1m, valorTotalCentavos = 1 } } }, HttpStatusCode.Conflict, "insumo-inativo");
        await AssertErrorAsync(client, HttpMethod.Post, Compras, tokens.Estoquista, Pedido(parado.Id, limao.Id), HttpStatusCode.Conflict, "fornecedor-inativo");
        await AssertErrorAsync(client, HttpMethod.Post, Compras, tokens.Estoquista, Pedido(Guid.NewGuid(), limao.Id), HttpStatusCode.NotFound, "nao-encontrado");
        await AssertErrorAsync(client, HttpMethod.Post, Compras, tokens.Estoquista, Pedido(fornecedor.Id, limao.Id, chave: Guid.Empty), HttpStatusCode.BadRequest, "invalido");
        Assert.Empty(await QueryAsync("SELECT 1 FROM estoque_movimentos UNION ALL SELECT 1 FROM compras", r => r.GetInt32(0)));
    }

    [Fact]
    public async Task Purchase_prices_leave_the_server_only_with_the_permission()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var limao = await CreateAsync(client, tokens.Estoquista, Novo("Limão"));
        var fornecedor = await FornecedorAsync(client, tokens.Estoquista, new { nome = "Alvorada" });
        await ComprarAsync(client, tokens.Estoquista, new { fornecedorId = fornecedor.Id, chave = Guid.NewGuid(), itens = new[] { new { insumoId = limao.Id, quantidade = 1m, valorTotalCentavos = 987654 } } });
        var semPreco = await PerfilAsync(api, "Recebe sem preco", "fornecedor:ver", "compra:criar", "compra:receber");

        using var cru = await SendAsync(client, HttpMethod.Get, Compras, semPreco);
        Assert.Equal(HttpStatusCode.OK, cru.StatusCode);
        Assert.DoesNotContain("987654", await cru.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        var compra = await ComprarAsync(client, semPreco, Pedido(fornecedor.Id, limao.Id));
        Assert.Null(compra.TotalCentavos);
        Assert.All(compra.Itens, i => Assert.Null(i.ValorTotalCentavos));
    }

    [Fact]
    public async Task Purchases_need_session_permission_and_stay_in_their_organization()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var limao = await CreateAsync(client, tokens.Estoquista, Novo("Limão"));
        var fornecedor = await FornecedorAsync(client, tokens.Estoquista, new { nome = "Alvorada", cnpj = "11222333000181" });
        await ComprarAsync(client, tokens.Estoquista, Pedido(fornecedor.Id, limao.Id));
        var soCria = await PerfilAsync(api, "So cria", "fornecedor:ver", "compra:criar");
        var rotas = new (HttpMethod Method, string Path, object? Body)[]
        {
            (HttpMethod.Get, Fornecedores, null),
            (HttpMethod.Post, Fornecedores, new { nome = "Novo" }),
            (HttpMethod.Put, $"{Fornecedores}/{fornecedor.Id}", new { nome = "Meu", versao = 1 }),
            (HttpMethod.Get, Compras, null),
            (HttpMethod.Post, Compras, Pedido(fornecedor.Id, limao.Id)),
        };

        foreach (var (method, path, body) in rotas)
        {
            using var anonimo = await SendAsync(client, method, path, null, body);
            Assert.Equal(HttpStatusCode.Unauthorized, anonimo.StatusCode);
            using var garcom = await SendAsync(client, method, path, tokens.Garcom, body);
            Assert.Equal(HttpStatusCode.Forbidden, garcom.StatusCode);
            Assert.Empty(await garcom.Content.ReadAsStringAsync());
        }

        // Receiving at once also needs the permission to receive.
        using var semReceber = await SendAsync(client, HttpMethod.Post, Compras, soCria, Pedido(fornecedor.Id, limao.Id));
        Assert.Equal(HttpStatusCode.Forbidden, semReceber.StatusCode);
        Assert.Empty(await semReceber.Content.ReadAsStringAsync());

        Assert.Empty(await FornecedoresAsync(client, tokens.DonoB));
        Assert.Empty((await ListaDeComprasAsync(client, tokens.DonoB)).Compras);
        await AssertErrorAsync(client, HttpMethod.Put, $"{Fornecedores}/{fornecedor.Id}", tokens.DonoB, new { nome = "Meu", versao = 1 }, HttpStatusCode.NotFound, "nao-encontrado");
        await AssertErrorAsync(client, HttpMethod.Post, Compras, tokens.DonoB, Pedido(fornecedor.Id, limao.Id), HttpStatusCode.NotFound, "nao-encontrado");
        // Their own supplier cannot reach our item; names and CNPJ repeat across organizations.
        var deles = await FornecedorAsync(client, tokens.DonoB, new { nome = "Alvorada", cnpj = "11222333000181" });
        await AssertErrorAsync(client, HttpMethod.Post, Compras, tokens.DonoB, Pedido(deles.Id, limao.Id), HttpStatusCode.BadRequest, "invalido");
        Assert.Single((await ListaDeComprasAsync(client, tokens.Dono)).Compras);
        Assert.Equal(1m, Assert.Single(await ListAsync(client, tokens.Dono)).Saldo!.Quantidade);
    }

    [Fact]
    public async Task The_stock_keeper_learns_the_purchase_permissions_and_the_purchase_model_matches_the_schema()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);

        using var response = await SendAsync(client, HttpMethod.Get, "/sessao/permissoes", tokens.Estoquista);

        var corpo = (await response.Content.ReadFromJsonAsync<Permitidas>())!;
        Assert.Equal(["compra:criar", "compra:importar-nfe", "compra:receber", "compra:ver-precos", "fornecedor:gerenciar", "fornecedor:ver", "pedido-compra:criar", "pedido-compra:enviar"], corpo.Permissoes.Where(p => p.Contains("compra:", StringComparison.Ordinal) || p.StartsWith("fornecedor:", StringComparison.Ordinal)));
        await using var source = NpgsqlDataSource.Create(_appConnection);
        await using var tx = await new TenantDatabase(source).BeginAsync(new OrganizationContext(OrgA, UnitA));
        await using var context = new ComprasDbContext(tx);
        Assert.Empty(await SchemaDrift.FindAsync(context));
    }

    private sealed record FornecedorNaTela(Guid Id, string Nome, string? Cnpj, string? Contato, string? Telefone, string? Email, bool Ativo, int Versao, List<Guid> InsumoIds);

    private sealed record LinhaNaTela(Guid InsumoId, string Insumo, string UnidadeBase, decimal Quantidade, string? Medida, decimal QuantidadeNaBase, long? ValorTotalCentavos, bool EntrouNoEstoque, decimal QuantidadeRecebidaNaBase, long? ValorRecebidoCentavos, bool SemPreco);

    private sealed record CompraNaTela(Guid Id, long Numero, Guid FornecedorId, string Fornecedor, string Tipo, string Situacao, string Quem, DateTimeOffset Quando, long? TotalCentavos, List<LinhaNaTela> Itens, DateTimeOffset? PrevistoPara, string? VenceEm, long? RecebidoCentavos, string? MotivoDoFim, List<RecebimentoNaTela> Recebimentos, string? Pedido, int Versao, DateTimeOffset? EnviadoEm, string? Observacao);

    private sealed record ComprasNaTela(List<CompraNaTela> Compras, long? Proxima);

    /// <summary>F4-0268: the stock book writes a call in sets, so the second line must start from what the first one left, not from the balance read at the beginning.</summary>
    [Fact]
    public async Task Two_lines_of_the_same_supply_in_one_purchase_move_the_balance_one_after_the_other_and_so_does_their_reversal()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var (fornecedor, insumo) = await FornecedorEInsumoAsync(client, tokens.Estoquista);

        var compra = await ComprarAsync(client, tokens.Estoquista, new
        {
            fornecedorId = fornecedor,
            chave = Guid.NewGuid(),
            itens = new[] { new { insumoId = insumo, quantidade = 10m, valorTotalCentavos = 1000 }, new { insumoId = insumo, quantidade = 30m, valorTotalCentavos = 5000 } },
        });

        var movimentos = (await ExtratoAsync(client, tokens.Estoquista, insumo)).Movimentos;
        Assert.Equal(
            [(2L, 30m, 40m, 5000L, 6000L), (1L, 10m, 10m, 1000L, 1000L)],
            movimentos.Select(m => ((long)m.Sequencia, m.Quantidade, m.SaldoQuantidade, m.ValorCentavos!.Value, m.SaldoValorCentavos!.Value)));
        var item = Assert.Single(await ListAsync(client, tokens.Estoquista));
        Assert.Equal((40m, new Custo(6000, 150, "un")), (item.Saldo!.Quantidade, item.Custo));
        Assert.Equal(
            movimentos.Select(m => (m.Id, m.Quantidade)).ToHashSet(),
            (await QueryAsync("SELECT (payload->>'MovimentoId')::uuid, (payload->>'Quantidade')::numeric FROM outbox_eventos WHERE tipo = 'estoque.movimentado'", r => (r.GetGuid(0), r.GetDecimal(1)))).ToHashSet());
        Assert.Equal(2L, await ContarAsync("outbox_eventos WHERE tipo = 'estoque.movimentado'"));

        await AcaoAsync(client, tokens.Dono, EstornoDaCompra(compra.Id), new { motivo = "Nota errada" });
        Assert.Equal([(4L, 0m, 0L), (3L, 10m, 1000L)], (await ExtratoAsync(client, tokens.Estoquista, insumo)).Movimentos.Take(2).Select(m => ((long)m.Sequencia, m.SaldoQuantidade, m.SaldoValorCentavos!.Value)));
        Assert.Equal(0m, Assert.Single(await ListAsync(client, tokens.Estoquista)).Saldo!.Quantidade);
        Assert.Equal(4L, await ContarAsync("outbox_eventos WHERE tipo = 'estoque.movimentado'"));
    }

    private static object Pedido(Guid fornecedor, Guid insumo, decimal quantidade = 1m, Guid? chave = null) =>
        new { fornecedorId = fornecedor, chave = chave ?? Guid.NewGuid(), itens = new[] { new { insumoId = insumo, quantidade, valorTotalCentavos = 100 } } };

    private static async Task<FornecedorNaTela> FornecedorAsync(HttpClient client, string token, object body)
    {
        using var response = await SendAsync(client, HttpMethod.Post, Fornecedores, token, body);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<FornecedorNaTela>())!;
    }

    private static async Task<List<FornecedorNaTela>> FornecedoresAsync(HttpClient client, string token)
    {
        using var response = await SendAsync(client, HttpMethod.Get, Fornecedores, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<List<FornecedorNaTela>>())!;
    }

    private static async Task<CompraNaTela> ComprarAsync(HttpClient client, string token, object body)
    {
        using var response = await SendAsync(client, HttpMethod.Post, Compras, token, body);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CompraNaTela>())!;
    }

    private static async Task<ComprasNaTela> ListaDeComprasAsync(HttpClient client, string token, long? antes = null, string? filtro = null)
    {
        using var response = await SendAsync(client, HttpMethod.Get, antes is null ? $"{Compras}?{filtro}" : $"{Compras}?antes={antes}", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ComprasNaTela>())!;
    }

    /// <summary>Gives the look-only account these permissions too and signs it in.</summary>
    private Task<string> PerfilAsync(Api api, string nome, params string[] permissoes) => PerfilAsync(api, SemCusto, nome, permissoes);

    private async Task<string> PerfilAsync(Api api, Guid conta, string nome, params string[] permissoes)
    {
        var perfis = api.Services.GetRequiredService<GestaoDePerfis>();
        var dono = new FakeRequest(DonoA, new OrganizationContext(OrgA, UnitA));
        var perfil = await perfis.CriarAsync(dono, nome, [.. permissoes.Select(p => new RegraDeAcesso(RuleEffect.Allow, p))]);
        Assert.Equal(ResultadoGestao.Ok, await perfis.AtribuirAsync(dono, conta, perfil.Id!.Value));
        var versao = (await QueryAsync($"SELECT versao_credencial FROM contas WHERE id = '{conta:D}'", r => r.GetInt32(0))).Single();
        return (await api.Services.GetRequiredService<Sessoes>().IniciarAsync(conta, OrgA, versao, false, new ClienteDaSessao("127.0.0.1", "testes"))).AccessToken;
    }
}
