using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Flow4Tech.Estoque.Infrastructure;
using Flow4Tech.Identidade.Application;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Infrastructure.Migrator;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Authorization;
using Flow4Tech.Permissoes.Application;
using Flow4Tech.Permissoes.Domain;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0197: the stock items through the real authenticated route. Real PostgreSQL, application credential (RLS on), real sessions, two organizations. The stock keeper holds exactly the rules of the
/// factory model "estoquista".
/// </summary>
public sealed partial class InsumosEndpointsTests : IAsyncLifetime
{
    private const string Key = "chave-de-teste-nao-usar-em-producao-0123456789";
    private const string Rota = "/estoque/insumos";

    private static readonly Guid OrgA = Guid.Parse("0197f000-0000-7000-8000-00000000000a");
    private static readonly Guid UnitA = Guid.Parse("0197f000-0000-7000-8000-0000000000a1");
    private static readonly Guid DonoA = Guid.Parse("0197f000-0000-7000-8000-0000000000d1");
    private static readonly Guid Estoquista = Guid.Parse("0197f000-0000-7000-8000-0000000000c1");
    private static readonly Guid SemCusto = Guid.Parse("0197f000-0000-7000-8000-0000000000c2");
    private static readonly Guid Garcom = Guid.Parse("0197f000-0000-7000-8000-0000000000c3");
    private static readonly Guid OrgB = Guid.Parse("0197f000-0000-7000-8000-00000000000b");
    private static readonly Guid UnitB = Guid.Parse("0197f000-0000-7000-8000-0000000000b1");
    private static readonly Guid DonoB = Guid.Parse("0197f000-0000-7000-8000-0000000000e1");

    /// <summary>An account of the whole organization A that every test starts with (F4-0299): paying a bill needs one.</summary>
    private static readonly Guid ContaFinanceiraPadrao = Guid.Parse("0197f000-0000-7000-8000-0000000000f1");

    private readonly BancoDeTeste _postgres = BancoMigrado.Novo();
    private string _appConnection = "";

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        var owner = new NpgsqlConnectionStringBuilder(_postgres.GetConnectionString());
        var app = new NpgsqlConnectionStringBuilder(owner.ConnectionString) { Username = "flow4tech_app", Password = "app-secret-for-test" };
        _appConnection = app.ConnectionString;

        foreach (var (org, unit, dono, email) in new[] { (OrgA, UnitA, DonoA, "dono@a.test"), (OrgB, UnitB, DonoB, "dono@b.test") })
        {
            await AsOwnerAsync(org, unit, async tx =>
            {
                await Exec(tx, "INSERT INTO organizacoes (id, nome) VALUES (@o, 'Bar')", ("o", org));
                await Exec(tx, "INSERT INTO unidades (id, organizacao_id, nome) VALUES (@u, @o, 'Centro')", ("u", unit), ("o", org));
                await Exec(tx, "INSERT INTO contas (id, organizacao_id, tipo, nome, email, dono, criada_em) VALUES (@i, @o, 'email', 'Dono', @e, true, now())", ("i", dono), ("o", org), ("e", email));
                await Exec(tx, "INSERT INTO usuario_unidades (organizacao_id, usuario_id, unidade_id) VALUES (@o, @u, @n)", ("o", org), ("u", dono), ("n", unit));
                if (org == OrgA)
                {
                    await Exec(tx, "INSERT INTO contas_financeiras (id, organizacao_id, tipo, nome, saldo_inicial_centavos, saldo_inicial_em, saldo_centavos, criada_por, criada_em, atualizada_em) VALUES (@i, @o, 'caixa', 'Caixa de testes', 0, '2020-01-01', 0, @d, now(), now())", ("i", ContaFinanceiraPadrao), ("o", org), ("d", dono));
                    foreach (var (id, usuario) in new[] { (Estoquista, "estoquista"), (SemCusto, "semcusto"), (Garcom, "garcom") })
                    {
                        await Exec(tx, "INSERT INTO contas (id, organizacao_id, tipo, nome, usuario, criada_em) VALUES (@i, @o, 'operacional', @n, @n, now())", ("i", id), ("o", org), ("n", usuario));
                        await Exec(tx, "INSERT INTO usuario_unidades (organizacao_id, usuario_id, unidade_id) VALUES (@o, @u, @n)", ("o", org), ("u", id), ("n", unit));
                    }
                }
            });
        }
    }

    Task IAsyncLifetime.DisposeAsync() => _postgres.DisposeAsync().AsTask();

    [Fact]
    public async Task The_stock_keeper_registers_edits_and_deactivates_an_item_and_every_change_is_audited()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);

        var criado = await CreateAsync(client, tokens.Estoquista, new
        {
            nome = "  Farinha  ",
            categoria = "Mercearia",
            unidadeBase = "g",
            codigoDeBarras = "7891234567895",
            controlaEstoque = true,
            embalagens = new object[] { new { nome = "Saco", quantidade = 5m, medida = "kg" }, new { nome = "Fardo", quantidade = 12.5m, medida = "kg" } },
        });

        Assert.Equal("Farinha", criado.Nome);
        Assert.Equal([new Pacote("Saco", 5000m), new Pacote("Fardo", 12500m)], criado.Embalagens);
        Assert.True(criado.Ativo);
        Assert.Equal(1, criado.Versao);
        Assert.Equal(criado.Embalagens, Assert.Single(await ListAsync(client, tokens.Estoquista)).Embalagens);

        using var editado = await SendAsync(client, HttpMethod.Put, $"{Rota}/{criado.Id}", tokens.Estoquista, new { nome = "Farinha de trigo", categoria = "Secos", controlaEstoque = true, embalagens = new object[] { new { nome = "Saco", quantidade = 25m, medida = "kg" } }, versao = 1 });
        Assert.Equal(HttpStatusCode.OK, editado.StatusCode);
        var depois = (await editado.Content.ReadFromJsonAsync<Item>())!;
        Assert.Equal(("Farinha de trigo", "Secos", "g", null, 2), (depois.Nome, depois.Categoria, depois.UnidadeBase, depois.CodigoDeBarras, depois.Versao));
        Assert.Equal([new Pacote("Saco", 25000m)], depois.Embalagens);

        using var desativado = await SendAsync(client, HttpMethod.Put, $"{Rota}/{criado.Id}/ativo", tokens.Estoquista, new { ativo = false, versao = 2 });
        Assert.Equal(HttpStatusCode.OK, desativado.StatusCode);
        var inativo = Assert.Single(await ListAsync(client, tokens.Estoquista));
        Assert.False(inativo.Ativo);
        Assert.Equal([new Pacote("Saco", 25000m)], inativo.Embalagens);

        using var reativado = await SendAsync(client, HttpMethod.Put, $"{Rota}/{criado.Id}/ativo", tokens.Estoquista, new { ativo = true, versao = 3 });
        Assert.Equal(HttpStatusCode.OK, reativado.StatusCode);

        var trilha = await QueryAsync($"SELECT acao FROM auditoria_registros WHERE objeto_id = '{criado.Id:D}' ORDER BY sequencia", r => r.GetString(0));
        Assert.Equal(["insumo:criar", "insumo:alterar", "insumo:desativar", "insumo:reativar"], trilha);
    }

    [Fact]
    public async Task An_item_without_stock_control_is_accepted_and_the_application_can_never_delete_one()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);

        var guardanapo = await CreateAsync(client, tokens.Estoquista, new { nome = "Guardanapo", categoria = "Descartáveis", unidadeBase = "un", controlaEstoque = false });

        Assert.False(guardanapo.ControlaEstoque);
        Assert.Empty(guardanapo.Embalagens);
        await using var source = NpgsqlDataSource.Create(_appConnection);
        await using var tx = await new TenantDatabase(source).BeginAsync(new OrganizationContext(OrgA, UnitA));
        var recusa = await Assert.ThrowsAsync<PostgresException>(() => Exec(tx, "DELETE FROM insumos WHERE id = @i", ("i", guardanapo.Id)));
        Assert.Equal("42501", recusa.SqlState);
    }

    [Fact]
    public async Task Bad_input_repeated_name_or_barcode_and_a_stale_version_change_nothing()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var limao = await CreateAsync(client, tokens.Estoquista, Novo("Limão", "78912345"));
        var acucar = await CreateAsync(client, tokens.Estoquista, Novo("Açúcar"));

        foreach (var (corpo, status, codigo) in new (object, HttpStatusCode, string)[]
        {
            (Novo("L"), HttpStatusCode.BadRequest, "invalido"),
            (Novo("Sal", "12ab"), HttpStatusCode.BadRequest, "invalido"),
            (new { nome = "Sal", categoria = "X", unidadeBase = "kg" }, HttpStatusCode.BadRequest, "invalido"),
            (new { nome = "Sal", categoria = " ", unidadeBase = "g" }, HttpStatusCode.BadRequest, "invalido"),
            (new { nome = "Sal", categoria = "X", unidadeBase = "g", embalagens = new[] { new { nome = "Caixa", quantidade = 0m } } }, HttpStatusCode.BadRequest, "invalido"),
            (Novo("LIMAO"), HttpStatusCode.Conflict, "nome-em-uso"),
            (Novo("Lima", "78912345"), HttpStatusCode.Conflict, "codigo-de-barras-em-uso"),
        })
        {
            await AssertErrorAsync(client, HttpMethod.Post, Rota, tokens.Estoquista, corpo, status, codigo);
        }

        var url = $"{Rota}/{acucar.Id}";
        await AssertErrorAsync(client, HttpMethod.Put, url, tokens.Estoquista, new { nome = "limão", categoria = "X", versao = 1 }, HttpStatusCode.Conflict, "nome-em-uso");
        await AssertErrorAsync(client, HttpMethod.Put, url, tokens.Estoquista, new { nome = "Açúcar", categoria = "X", codigoDeBarras = "78912345", versao = 1 }, HttpStatusCode.Conflict, "codigo-de-barras-em-uso");
        await AssertErrorAsync(client, HttpMethod.Put, url, tokens.Estoquista, new { nome = "Açúcar", categoria = "X", versao = 9 }, HttpStatusCode.Conflict, "versao-desatualizada");
        await AssertErrorAsync(client, HttpMethod.Put, $"{url}/ativo", tokens.Estoquista, new { ativo = false, versao = 9 }, HttpStatusCode.Conflict, "versao-desatualizada");
        await AssertErrorAsync(client, HttpMethod.Put, url, tokens.Estoquista, new { nome = "A", categoria = "X", versao = 1 }, HttpStatusCode.BadRequest, "invalido");

        // Keeping its own name and barcode is not a repetition.
        using var mesmo = await SendAsync(client, HttpMethod.Put, $"{Rota}/{limao.Id}", tokens.Estoquista, new { nome = "Limão", categoria = "Hortifruti", codigoDeBarras = "78912345", versao = 1 });
        Assert.Equal(HttpStatusCode.OK, mesmo.StatusCode);
        Assert.Equal(["Açúcar", "Limão"], (await ListAsync(client, tokens.Estoquista)).Select(i => i.Nome));
        Assert.Equal(3, (await QueryAsync("SELECT acao FROM auditoria_registros WHERE acao LIKE 'insumo:%'", r => r.GetString(0))).Count);
    }

    [Fact]
    public async Task Cost_is_shown_only_to_who_may_see_it()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var farinha = await CreateAsync(client, tokens.Estoquista, new { nome = "Farinha", categoria = "Mercearia", unidadeBase = "g" });
        Assert.Null(Assert.Single(await ListAsync(client, tokens.Estoquista)).Custo);
        // The stored pair is seeded: here only who may see it matters.
        await AsOwnerAsync(OrgA, UnitA, tx => Exec(tx, "INSERT INTO estoque_saldos (organizacao_id, unidade_id, insumo_id, quantidade, valor_centavos) VALUES (@o, @u, @i, 4000, 2468)", ("o", OrgA), ("u", UnitA), ("i", farinha.Id)));

        Assert.Equal(new Custo(2468, 617, "kg"), Assert.Single(await ListAsync(client, tokens.Estoquista)).Custo);
        Assert.Equal(new Custo(2468, 617, "kg"), Assert.Single(await ListAsync(client, tokens.Dono)).Custo);
        Assert.Null(Assert.Single(await ListAsync(client, tokens.SemCusto)).Custo);
        using var cru = await SendAsync(client, HttpMethod.Get, Rota, tokens.SemCusto);
        var texto = await cru.Content.ReadAsStringAsync();
        Assert.DoesNotContain("2468", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("617", texto.Replace(farinha.Id.ToString("D"), "", StringComparison.Ordinal), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_session_or_permission_nothing_is_read_or_written()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var item = await CreateAsync(client, tokens.Estoquista, Novo("Limão"));
        var rotas = new (HttpMethod Method, string Path, object? Body)[]
        {
            (HttpMethod.Get, Rota, null),
            (HttpMethod.Post, Rota, Novo("Sal")),
            (HttpMethod.Put, $"{Rota}/{item.Id}", new { nome = "Sal", categoria = "X", versao = 1 }),
            (HttpMethod.Put, $"{Rota}/{item.Id}/ativo", new { ativo = false, versao = 1 }),
        };

        foreach (var (method, path, body) in rotas)
        {
            using var anonimo = await SendAsync(client, method, path, null, body);
            Assert.Equal(HttpStatusCode.Unauthorized, anonimo.StatusCode);
            using var garcom = await SendAsync(client, method, path, tokens.Garcom, body);
            Assert.Equal(HttpStatusCode.Forbidden, garcom.StatusCode);
            Assert.Empty(await garcom.Content.ReadAsStringAsync());
            if (method != HttpMethod.Get)
            {
                using var soVe = await SendAsync(client, method, path, tokens.SemCusto, body);
                Assert.Equal(HttpStatusCode.Forbidden, soVe.StatusCode);
            }
        }

        var intacto = Assert.Single(await ListAsync(client, tokens.SemCusto));
        Assert.Equal(("Limão", true, 1), (intacto.Nome, intacto.Ativo, intacto.Versao));
    }

    [Fact]
    public async Task Another_organization_sees_and_changes_nothing()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var item = await CreateAsync(client, tokens.Estoquista, Novo("Limão", "78912345"));

        Assert.Empty(await ListAsync(client, tokens.DonoB));
        await AssertErrorAsync(client, HttpMethod.Put, $"{Rota}/{item.Id}", tokens.DonoB, new { nome = "Meu", categoria = "X", versao = 1 }, HttpStatusCode.NotFound, "nao-encontrado");
        await AssertErrorAsync(client, HttpMethod.Put, $"{Rota}/{item.Id}/ativo", tokens.DonoB, new { ativo = false, versao = 1 }, HttpStatusCode.NotFound, "nao-encontrado");
        // Name and barcode are unique per organization, not across them.
        await CreateAsync(client, tokens.DonoB, Novo("Limão", "78912345"));
        var intacto = Assert.Single(await ListAsync(client, tokens.Dono));
        Assert.Equal((item.Id, true, 1), (intacto.Id, intacto.Ativo, intacto.Versao));
    }

    [Fact]
    public async Task The_screen_learns_the_stock_permissions_of_the_caller()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);

        using var response = await SendAsync(client, HttpMethod.Get, "/sessao/permissoes", tokens.Estoquista);

        var corpo = (await response.Content.ReadFromJsonAsync<Permitidas>())!;
        Assert.Equal(["estoque:alerta-configurar", "estoque:alerta-receber", "estoque:consumo-interno", "estoque:entrada-manual", "estoque:inventario-contar", "estoque:registrar-perda", "estoque:transferir", "estoque:ver", "estoque:ver-custo", "insumo:criar", "insumo:desativar", "insumo:editar"], corpo.Permissoes.Where(p => p.StartsWith("estoque:", StringComparison.Ordinal) || p.StartsWith("insumo:", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("LIMAO", null, "nome-em-uso")]
    [InlineData("Lima", "78912345", "codigo-de-barras-em-uso")]
    public async Task A_name_or_barcode_taken_by_a_concurrent_write_answers_conflict(string nome, string? codigo, string erro)
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var outro = await CreateAsync(client, tokens.Estoquista, Novo("Sal"));

        foreach (var (method, path, body) in new (HttpMethod, string, object)[]
        {
            (HttpMethod.Post, Rota, Novo(nome, codigo)),
            (HttpMethod.Put, $"{Rota}/{outro.Id}", new { nome, categoria = "X", codigoDeBarras = codigo, versao = 1 }),
        })
        {
            using var resposta = await DuringARivalInsertAsync(client, method, path, tokens.Estoquista, body);

            Assert.Equal(HttpStatusCode.Conflict, resposta.StatusCode);
            Assert.Equal(erro, (await resposta.Content.ReadFromJsonAsync<Erro>())!.Codigo);
        }
    }

    /// <summary>Another write of "Limão" is still uncommitted when the request looks it up, so the request's own write waits on the unique index. The rival row is removed afterwards.</summary>
    private async Task<HttpResponseMessage> DuringARivalInsertAsync(HttpClient client, HttpMethod method, string path, string token, object body)
    {
        var rivalId = Guid.CreateVersion7();
        await using var source = NpgsqlDataSource.Create(_postgres.GetConnectionString());
        await using var rival = await new TenantDatabase(source).BeginAsync(new OrganizationContext(OrgA, UnitA));
        await Exec(rival, "INSERT INTO insumos (id, organizacao_id, nome, categoria, unidade_base, codigo_barras, controla_estoque, ativo, versao, criado_em, atualizado_em) VALUES (@i, @o, 'Limão', 'X', 'un', '78912345', true, true, 1, now(), now())", ("i", rivalId), ("o", OrgA));
        var pedido = SendAsync(client, method, path, token, body);
        while (!pedido.IsCompleted && (await QueryAsync("SELECT 1 FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock'", r => r.GetInt32(0))).Count == 0)
        {
            await Task.Delay(20);
        }

        await rival.CommitAsync();
        var resposta = await pedido;
        await AsOwnerAsync(OrgA, UnitA, tx => Exec(tx, "DELETE FROM insumos WHERE id = @i", ("i", rivalId)));
        return resposta;
    }

    [Fact]
    public async Task Activating_without_the_field_is_refused_and_changes_nothing()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var item = await CreateAsync(client, tokens.Estoquista, Novo("Limão"));

        using var resposta = await SendAsync(client, HttpMethod.Put, $"{Rota}/{item.Id}/ativo", tokens.Estoquista, new { versao = 1 });

        Assert.Equal(HttpStatusCode.BadRequest, resposta.StatusCode);
        var intacto = Assert.Single(await ListAsync(client, tokens.Estoquista));
        Assert.Equal((true, 1), (intacto.Ativo, intacto.Versao));
    }

    [Fact]
    public async Task Reading_the_permissions_reserves_nothing_of_a_daily_cap()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var perfis = api.Services.GetRequiredService<GestaoDePerfis>();
        var dono = new FakeRequest(DonoA, new OrganizationContext(OrgA, UnitA));
        var perfil = await perfis.CriarAsync(dono, "Preco com teto", [new RegraDeAcesso(RuleEffect.Allow, "cardapio:preco-alterar", DailyCapCents: 1000)]);
        Assert.Equal(ResultadoGestao.Ok, await perfis.AtribuirAsync(dono, Garcom, perfil.Id!.Value));
        var versao = (await QueryAsync($"SELECT versao_credencial FROM contas WHERE id = '{Garcom:D}'", r => r.GetInt32(0))).Single();
        var token = (await api.Services.GetRequiredService<Sessoes>().IniciarAsync(Garcom, OrgA, versao, false, new ClienteDaSessao("127.0.0.1", "testes"))).AccessToken;

        using var response = await SendAsync(client, HttpMethod.Get, "/sessao/permissoes", token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("cardapio:preco-alterar", (await response.Content.ReadFromJsonAsync<Permitidas>())!.Permissoes);
        Assert.Empty(await QueryAsync("SELECT 1 FROM limites_consumo", r => r.GetInt32(0)));
    }

    [Fact]
    public async Task The_model_matches_the_migrated_schema()
    {
        await using var source = NpgsqlDataSource.Create(_appConnection);
        await using var tx = await new TenantDatabase(source).BeginAsync(new OrganizationContext(OrgA, UnitA));
        await using var context = new EstoqueDbContext(tx);

        Assert.Empty(await SchemaDrift.FindAsync(context));
    }

    private static object Novo(string nome, string? codigo = null) => new { nome, categoria = "Hortifruti", unidadeBase = "un", codigoDeBarras = codigo, controlaEstoque = true };

    private sealed record Pacote(string Nome, decimal Quantidade);

    private sealed record Custo(long ValorEmEstoqueCentavos, long CustoMedioCentavos, string CustoMedioPor);

    private sealed record Item(Guid Id, string Nome, string Categoria, string UnidadeBase, string? CodigoDeBarras, bool ControlaEstoque, bool Ativo, int Versao, List<Pacote> Embalagens, Custo? Custo, SaldoNaTela? Saldo);

    private sealed record Erro(string Codigo);

    private sealed record Permitidas(List<string> Permissoes);

    private sealed record Tokens(string Dono, string Estoquista, string SemCusto, string Garcom, string DonoB);

    private async Task<Tokens> SeedAsync(Api api)
    {
        var perfis = api.Services.GetRequiredService<GestaoDePerfis>();
        var dono = new FakeRequest(DonoA, new OrganizationContext(OrgA, UnitA));
        var modelo = ModelosDePerfil.Todos.Single(m => m.Chave == "estoquista");
        var sessoes = api.Services.GetRequiredService<Sessoes>();
        var cliente = new ClienteDaSessao("127.0.0.1", "testes");
        var versoes = new Dictionary<Guid, int>();
        foreach (var (conta, nome, regras) in new (Guid, string, List<RegraDeAcesso>)[]
        {
            (Estoquista, modelo.Nome, [.. ModelosDePerfil.Regras(modelo)]),
            (SemCusto, "Consulta", [new(RuleEffect.Allow, "estoque:ver")]),
            (Garcom, "Garcom", [new(RuleEffect.Allow, "produto:ver")]),
        })
        {
            var perfil = await perfis.CriarAsync(dono, nome, regras);
            Assert.Equal(ResultadoGestao.Ok, perfil.Resultado);
            Assert.Equal(ResultadoGestao.Ok, await perfis.AtribuirAsync(dono, conta, perfil.Id!.Value));
            versoes[conta] = (await QueryAsync($"SELECT versao_credencial FROM contas WHERE id = '{conta:D}'", r => r.GetInt32(0))).Single();
        }

        async Task<string> Entrar(Guid conta, Guid org, int versao) => (await sessoes.IniciarAsync(conta, org, versao, false, cliente)).AccessToken;
        return new Tokens(
            await Entrar(DonoA, OrgA, 1),
            await Entrar(Estoquista, OrgA, versoes[Estoquista]),
            await Entrar(SemCusto, OrgA, versoes[SemCusto]),
            await Entrar(Garcom, OrgA, versoes[Garcom]),
            await Entrar(DonoB, OrgB, 1));
    }

    private async Task AsOwnerAsync(Guid org, Guid unit, Func<TenantTransaction, Task> action)
    {
        await using var source = NpgsqlDataSource.Create(_postgres.GetConnectionString());
        await using var tx = await new TenantDatabase(source).BeginAsync(new OrganizationContext(org, unit));
        await action(tx);
        await tx.CommitAsync();
    }

    private async Task<List<T>> QueryAsync<T>(string sql, Func<NpgsqlDataReader, T> map)
    {
        await using var source = NpgsqlDataSource.Create(_appConnection);
        await using var tx = await new TenantDatabase(source).BeginAsync(new OrganizationContext(OrgA, UnitA));
        await using var command = new NpgsqlCommand(sql, tx.Connection, tx.Transaction);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<T>();
        while (await reader.ReadAsync())
        {
            rows.Add(map(reader));
        }

        return rows;
    }

    private static async Task Exec(TenantTransaction tx, string sql, params (string Name, object Value)[] args)
    {
        await using var command = new NpgsqlCommand(sql, tx.Connection, tx.Transaction);
        foreach (var (name, value) in args)
        {
            command.Parameters.AddWithValue(name, value);
        }

        await command.ExecuteNonQueryAsync();
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string path, string? token, object? body = null)
    {
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return await client.SendAsync(request);
    }

    private static async Task<Item> CreateAsync(HttpClient client, string token, object body)
    {
        using var response = await SendAsync(client, HttpMethod.Post, Rota, token, body);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<Item>())!;
    }

    private static async Task<List<Item>> ListAsync(HttpClient client, string token)
    {
        using var response = await SendAsync(client, HttpMethod.Get, Rota, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<List<Item>>())!;
    }

    private static async Task AssertErrorAsync(HttpClient client, HttpMethod method, string path, string token, object? body, HttpStatusCode status, string codigo)
    {
        using var response = await SendAsync(client, method, path, token, body);
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(codigo, (await response.Content.ReadFromJsonAsync<Erro>())!.Codigo);
    }

    private sealed class FakeRequest(Guid user, OrganizationContext organization) : IRequestContext
    {
        public Guid UserId => user;

        public Guid SessionId => Guid.NewGuid();

        public OrganizationContext Organization => organization;
    }

    private sealed class Api(string connection, string? intervalo = "0", bool frio = false, Action<IServiceCollection>? servicos = null) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Default"] = connection,
                    ["Flow4Tech:Tokens:AppKey"] = Key,
                    ["Flow4Tech:Identidade:TempoMinimoDeLoginMs"] = "0",
                    ["Flow4Tech:Outbox:IntervaloSegundos"] = intervalo,
                    ["ASSISTENTE_MASTER_KEY"] = Convert.ToBase64String(new byte[32]),
                }));
            if (servicos is not null)
            {
                builder.ConfigureTestServices(servicos);
            }

            if (frio)
            {
                // A host setting, not app configuration: Program.cs decides on the cold layer while it registers the services. The background round is off, so only the test prepares the packages.
                builder.UseSetting("COLD_STORAGE_MASTER_KEY", Convert.ToBase64String(new byte[32]));
                builder.UseSetting("COLD_STORAGE_DIR", Path.Combine(Path.GetTempPath(), "f4-frio-" + Guid.NewGuid().ToString("N")));
                builder.UseSetting("Flow4Tech:Relatorios:PacoteDoContadorSegundos", "0");
            }
        }
    }
}
