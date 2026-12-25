using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Flow4Tech.Api;
using Flow4Tech.Identidade.Application;
using Flow4Tech.Infrastructure.Migrator;
using Flow4Tech.Plataforma.Application;
using Flow4Tech.Plataforma.Domain;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0280: the global parameters and the allow list of the Control Tower through the real HTTP routes, against real PostgreSQL. The state is shared by the tests of the class (the versions are
/// append-only), so every test reads the version it starts from and leaves the caller's own address in the list.
/// </summary>
public sealed partial class PlataformaConfiguracoesEndpointsTests(PlataformaDatabase db) : IClassFixture<PlataformaDatabase>
{
    private const string Ip = "203.0.113.7";
    private const string OutroIp = "198.51.100.9";
    private const string Senha = "senha-longa-do-super-2026";
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    private static readonly SemaphoreSlim Trava = new(1, 1);
    private static (string Email, string Credencial)? _super;

    private sealed record Vigentes(int Versao, ParametrosDaPlataforma Parametros);

    private sealed record Erro(string Codigo, List<Problema> Problemas, int? VersaoAtual);

    private sealed record Problema(string Campo, string Codigo);

    private sealed record Linha(int Versao, string Motivo, string AdministradorNome, int? RestauraVersao, List<string> Alterados, ParametrosDaPlataforma Parametros);

    private sealed record Sessao(string Token);

    [GeneratedRegex(@"^credencial-temporaria: (\S+)$", RegexOptions.Multiline)]
    private static partial Regex CredencialRegex();

    private static HttpRequestMessage Pedido(HttpMethod metodo, string caminho, string? token, object? corpo = null, string ip = Ip)
    {
        var pedido = new HttpRequestMessage(metodo, new Uri(caminho, UriKind.Relative));
        if (corpo is not null)
        {
            pedido.Content = JsonContent.Create(corpo);
        }

        if (token is not null)
        {
            pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        pedido.Headers.Add("X-F4T-Csrf", "1");
        pedido.Headers.Add(IpDoTeste.Header, ip);
        return pedido;
    }

    private static async Task<HttpResponseMessage> EnviarAsync(HttpClient client, HttpMethod metodo, string caminho, string? token, object? corpo = null, string ip = Ip)
    {
        using var pedido = Pedido(metodo, caminho, token, corpo, ip);
        return await client.SendAsync(pedido);
    }

    private static async Task<string> LoginAsync(HttpClient client, string email, string senha)
    {
        using var resposta = await EnviarAsync(client, HttpMethod.Post, "/control/login", null, new { email, senha });
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        return (await resposta.Content.ReadFromJsonAsync<Sessao>(Web))!.Token;
    }

    /// <summary>The super admin (one per platform: the first test creates it) signed in with a normal session.</summary>
    private async Task<string> SuperAsync(HttpClient client)
    {
        await Trava.WaitAsync();
        try
        {
            if (_super is null)
            {
                using var saida = new StringWriter();
                var email = $"super-{Guid.NewGuid():N}@flow4.test";
                var exit = await ConsoleDeOperacao.RunAsync(db.Console.Services, ["criar-super-admin", "--operador", "ana.operadora", "--nome", "Super Admin", "--email", email], saida, true, CancellationToken.None);
                Assert.Equal(0, exit);
                _super = (email, CredencialRegex().Match(saida.ToString()).Groups[1].Value);
                using var primeira = await EnviarAsync(client, HttpMethod.Post, "/control/login", null, new { email, senha = _super.Value.Credencial });
                var temporaria = (await primeira.Content.ReadFromJsonAsync<Sessao>(Web))!.Token;
                using var troca = await EnviarAsync(client, HttpMethod.Post, "/control/trocar-senha", temporaria, new { senhaAtual = _super.Value.Credencial, novaSenha = Senha });
                Assert.Equal(HttpStatusCode.OK, troca.StatusCode);
            }
        }
        finally
        {
            Trava.Release();
        }

        return await LoginAsync(client, _super.Value.Email, Senha);
    }

    /// <summary>An administrator of another profile (no route creates one yet), inserted as the owner of the database.</summary>
    private async Task<string> AdministradorAsync(HttpClient client, string perfil)
    {
        var email = $"{perfil}-{Guid.NewGuid():N}@flow4.test";
        var hash = await db.Api.Services.GetRequiredService<IPasswordHasher>().HashAsync(SenhaDeAdministrador.Normalizar(Senha));
        await using var fonte = NpgsqlDataSource.Create(db.OwnerConnection);
        await using var comando = fonte.CreateCommand(
            "INSERT INTO plataforma_administradores (id, nome, email, perfil, super_admin, ativo, senha_hash, deve_trocar_senha, criado_em) VALUES (@id, @nome, @email, @perfil, false, true, @hash, false, now())");
        comando.Parameters.AddWithValue("id", Guid.NewGuid());
        comando.Parameters.AddWithValue("nome", $"Admin {perfil}");
        comando.Parameters.AddWithValue("email", email);
        comando.Parameters.AddWithValue("perfil", perfil);
        comando.Parameters.AddWithValue("hash", hash);
        await comando.ExecuteNonQueryAsync();
        return await LoginAsync(client, email, Senha);
    }

    private static async Task<Vigentes> LerAsync(HttpClient client, string token, string ip = Ip)
    {
        using var resposta = await EnviarAsync(client, HttpMethod.Get, "/control/api/parametros", token, null, ip);
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        return (await resposta.Content.ReadFromJsonAsync<Vigentes>(Web))!;
    }

    private static Task<HttpResponseMessage> SalvarAsync(HttpClient client, string token, int versaoBase, string? motivo, ParametrosDaPlataforma parametros, string ip = Ip) =>
        EnviarAsync(client, HttpMethod.Put, "/control/api/parametros", token, new { versaoBase, motivo, parametros }, ip);

    private static ParametrosDaPlataforma ComIps(ParametrosDaPlataforma p, params string[] ips) =>
        p with { Acesso = new ParametrosDeAcesso { Ips = [.. ips.Select(ip => new IpPermitido { Endereco = ip, Descricao = "teste" })] } };

    private static string Json(object valor) => JsonSerializer.Serialize(valor, Web);

    private async Task<long> ContarAsync(string sql)
    {
        await using var fonte = NpgsqlDataSource.Create(db.OwnerConnection);
        await using var comando = fonte.CreateCommand(sql);
        return Convert.ToInt64(await comando.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    [Fact]
    public async Task The_routes_answer_nothing_without_a_session_and_nothing_from_an_address_outside_the_list()
    {
        using var client = db.Api.CreateClient();
        foreach (var (metodo, caminho) in new[] { (HttpMethod.Get, "/control/api/parametros"), (HttpMethod.Put, "/control/api/parametros"), (HttpMethod.Get, "/control/api/parametros/historico"), (HttpMethod.Post, "/control/api/parametros/restaurar") })
        {
            using var semSessao = await EnviarAsync(client, metodo, caminho, null, new { });
            Assert.Equal(HttpStatusCode.Unauthorized, semSessao.StatusCode);
        }

        var token = await SuperAsync(client);
        using var deFora = await EnviarAsync(client, HttpMethod.Get, "/control/api/parametros", token, null, "192.0.2.50");
        Assert.Equal(HttpStatusCode.Unauthorized, deFora.StatusCode);
        Assert.Equal(string.Empty, await deFora.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task A_save_with_a_reason_makes_a_version_that_the_history_and_the_audit_trail_show()
    {
        using var client = db.Api.CreateClient();
        var token = await SuperAsync(client);
        var antes = await LerAsync(client, token);
        var novos = antes.Parametros with
        {
            Assinaturas = antes.Parametros.Assinaturas with { TesteDias = 45 },
            Plataforma = antes.Parametros.Plataforma with { ContatoTelefone = "(48) 99999-0000" },
        };

        using var salva = await SalvarAsync(client, token, antes.Versao, "  Teste mais longo para o piloto ", novos);
        Assert.Equal(HttpStatusCode.OK, salva.StatusCode);
        var vigentes = (await salva.Content.ReadFromJsonAsync<Vigentes>(Web))!;
        Assert.Equal(antes.Versao + 1, vigentes.Versao);
        Assert.Equal(45, vigentes.Parametros.Assinaturas.TesteDias);

        var lido = await LerAsync(client, token);
        Assert.Equal(Json(vigentes), Json(lido));

        using var historico = await EnviarAsync(client, HttpMethod.Get, "/control/api/parametros/historico", token);
        var linhas = (await historico.Content.ReadFromJsonAsync<List<Linha>>(Web))!;
        Assert.Equal((vigentes.Versao, "Teste mais longo para o piloto", "Super Admin", null), (linhas[0].Versao, linhas[0].Motivo, linhas[0].AdministradorNome, linhas[0].RestauraVersao));
        Assert.Equal(["assinaturas.testeDias", "plataforma.contatoTelefone"], linhas[0].Alterados);

        Assert.Equal(1, await ContarAsync($"SELECT count(*) FROM plataforma_auditoria WHERE acao = 'configuracao-plataforma:salvar' AND objeto_id = '{vigentes.Versao}' AND depois LIKE '%Teste mais longo para o piloto%'"));
        Assert.True((await db.Api.Services.GetRequiredService<IAuditoriaDaPlataforma>().VerificarAsync(CancellationToken.None)).Integra);
    }

    [Fact]
    public async Task The_retention_periods_are_saved_audited_and_refused_outside_their_range()
    {
        using var client = db.Api.CreateClient();
        var token = await SuperAsync(client);
        var antes = await LerAsync(client, token);

        using var invalida = await SalvarAsync(client, token, antes.Versao, "Prazo fora da faixa", antes.Parametros with { Retencao = antes.Parametros.Retencao with { QuenteMeses = 0, AvisoDias = 90 } });
        Assert.Equal(HttpStatusCode.BadRequest, invalida.StatusCode);
        Assert.Equal([new Problema("retencao.quenteMeses", "fora-da-faixa"), new Problema("retencao.avisoDias", "fora-da-faixa")], (await invalida.Content.ReadFromJsonAsync<Erro>(Web))!.Problemas);

        using var salva = await SalvarAsync(client, token, antes.Versao, "Quente de 18 meses para todos", antes.Parametros with { Retencao = antes.Parametros.Retencao with { QuenteMeses = 18, NotificacoesDias = 60 } });
        Assert.Equal(HttpStatusCode.OK, salva.StatusCode);
        var vigentes = (await salva.Content.ReadFromJsonAsync<Vigentes>(Web))!;
        Assert.Equal((18, 60, 60), (vigentes.Parametros.Retencao.QuenteMeses, vigentes.Parametros.Retencao.NotificacoesDias, vigentes.Parametros.Retencao.FinanceiroMeses));
        Assert.Equal(Json(vigentes), Json(await LerAsync(client, token)));
        Assert.Equal(1, await ContarAsync($"SELECT count(*) FROM plataforma_auditoria WHERE acao = 'configuracao-plataforma:salvar' AND objeto_id = '{vigentes.Versao}' AND depois LIKE '%retencao.quenteMeses%'"));
    }

    [Fact]
    public async Task A_save_without_a_reason_over_a_stale_version_or_with_nothing_changed_writes_nothing()
    {
        using var client = db.Api.CreateClient();
        var token = await SuperAsync(client);
        var antes = await LerAsync(client, token);
        var mudado = antes.Parametros with { Plataforma = antes.Parametros.Plataforma with { LimiteUnidades = antes.Parametros.Plataforma.LimiteUnidades + 1 } };

        foreach (var motivo in new[] { null, "", "   ", "abc" })
        {
            using var semMotivo = await SalvarAsync(client, token, antes.Versao, motivo, mudado);
            Assert.Equal(HttpStatusCode.BadRequest, semMotivo.StatusCode);
            var erro = (await semMotivo.Content.ReadFromJsonAsync<Erro>(Web))!;
            Assert.Equal("invalido", erro.Codigo);
            Assert.Contains(erro.Problemas, p => p.Campo == "motivo");
        }

        using var igual = await SalvarAsync(client, token, antes.Versao, "Nada mudou aqui", antes.Parametros);
        Assert.Equal(HttpStatusCode.BadRequest, igual.StatusCode);
        Assert.Equal("sem-mudanca", (await igual.Content.ReadFromJsonAsync<Erro>(Web))!.Codigo);

        using var velha = await SalvarAsync(client, token, antes.Versao + 7, "Versao que o servidor nao tem", mudado);
        Assert.Equal(HttpStatusCode.Conflict, velha.StatusCode);
        var conflito = (await velha.Content.ReadFromJsonAsync<Erro>(Web))!;
        Assert.Equal(("versao-desatualizada", antes.Versao), (conflito.Codigo, conflito.VersaoAtual));
        Assert.Equal(antes.Versao, (await LerAsync(client, token)).Versao);
    }

    [Fact]
    public async Task Restoring_an_old_version_makes_a_new_version_with_the_old_values()
    {
        using var client = db.Api.CreateClient();
        var token = await SuperAsync(client);
        var inicio = await LerAsync(client, token);
        var a = inicio.Parametros with { Plataforma = inicio.Parametros.Plataforma with { TextoSuspensa = "Texto A da tela de suspensa" } };
        using var v1 = await SalvarAsync(client, token, inicio.Versao, "Texto A para os clientes", a);
        var versaoA = (await v1.Content.ReadFromJsonAsync<Vigentes>(Web))!.Versao;
        var b = a with { Plataforma = a.Plataforma with { TextoSuspensa = "Texto B da tela de suspensa" } };
        using var v2 = await SalvarAsync(client, token, versaoA, "Texto B para os clientes", b);
        var versaoB = (await v2.Content.ReadFromJsonAsync<Vigentes>(Web))!.Versao;

        using var restaurada = await EnviarAsync(client, HttpMethod.Post, "/control/api/parametros/restaurar", token, new { versao = versaoA, versaoBase = versaoB, motivo = "Voltar ao texto A" });
        Assert.Equal(HttpStatusCode.OK, restaurada.StatusCode);
        var vigentes = (await restaurada.Content.ReadFromJsonAsync<Vigentes>(Web))!;
        Assert.Equal(versaoB + 1, vigentes.Versao);
        Assert.Equal("Texto A da tela de suspensa", vigentes.Parametros.Plataforma.TextoSuspensa);

        using var historico = await EnviarAsync(client, HttpMethod.Get, "/control/api/parametros/historico", token);
        var linhas = (await historico.Content.ReadFromJsonAsync<List<Linha>>(Web))!;
        Assert.Equal((versaoA, "Voltar ao texto A"), (linhas[0].RestauraVersao, linhas[0].Motivo));
        Assert.Equal(["plataforma.textoSuspensa"], linhas[0].Alterados);
        Assert.Equal(1, await ContarAsync($"SELECT count(*) FROM plataforma_auditoria WHERE acao = 'configuracao-plataforma:restaurar' AND objeto_id = '{vigentes.Versao}'"));

        using var inexistente = await EnviarAsync(client, HttpMethod.Post, "/control/api/parametros/restaurar", token, new { versao = 9999, versaoBase = vigentes.Versao, motivo = "Versao que nao existe" });
        Assert.Equal(HttpStatusCode.NotFound, inexistente.StatusCode);
        using var velha = await EnviarAsync(client, HttpMethod.Post, "/control/api/parametros/restaurar", token, new { versao = versaoA, versaoBase = versaoB, motivo = "Com a versao de antes" });
        Assert.Equal(HttpStatusCode.Conflict, velha.StatusCode);
    }

    [Fact]
    public async Task The_server_refuses_to_remove_the_callers_own_address_to_empty_the_list_or_to_save_an_invalid_one()
    {
        using var client = db.Api.CreateClient();
        var token = await SuperAsync(client);
        var antes = await LerAsync(client, token);

        async Task<Erro> RecusaAsync(params string[] ips)
        {
            using var resposta = await SalvarAsync(client, token, antes.Versao, "Mexer na lista de enderecos", ComIps(antes.Parametros, ips));
            Assert.Equal(HttpStatusCode.BadRequest, resposta.StatusCode);
            return (await resposta.Content.ReadFromJsonAsync<Erro>(Web))!;
        }

        Assert.Contains(new Problema("acesso.ips", "remove-o-proprio-ip"), (await RecusaAsync("198.51.100.0/24")).Problemas);
        Assert.Contains(new Problema("acesso.ips", "lista-vazia"), (await RecusaAsync()).Problemas);
        Assert.Contains(new Problema("acesso.ips[1].endereco", "invalido"), (await RecusaAsync(Ip, "isto-nao-e-ip")).Problemas);
        Assert.Equal(Json(antes), Json(await LerAsync(client, token)));

        // Another address from the same caller: the one that signed in from OUTRO_IP is that caller's own, so a list without it is refused even though the old one had it.
        var comOutro = await SalvarAsync(client, token, antes.Versao, "Incluir um segundo endereco", ComIps(antes.Parametros, Ip, OutroIp));
        Assert.Equal(HttpStatusCode.OK, comOutro.StatusCode);
        var versao = (await comOutro.Content.ReadFromJsonAsync<Vigentes>(Web))!.Versao;
        using var semOProprio = await SalvarAsync(client, token, versao, "Tirar o endereco de quem salva", ComIps(antes.Parametros, Ip), OutroIp);
        Assert.Equal(HttpStatusCode.BadRequest, semOProprio.StatusCode);
        Assert.Contains(new Problema("acesso.ips", "remove-o-proprio-ip"), (await semOProprio.Content.ReadFromJsonAsync<Erro>(Web))!.Problemas);
    }

    [Fact]
    public async Task A_change_of_the_list_applies_on_the_very_next_request()
    {
        using var client = db.Api.CreateClient();
        var token = await SuperAsync(client);
        var antes = await LerAsync(client, token);

        using var liberada = await SalvarAsync(client, token, antes.Versao, "Liberar o escritorio novo", ComIps(antes.Parametros, Ip, OutroIp));
        Assert.Equal(HttpStatusCode.OK, liberada.StatusCode);
        var versao = (await liberada.Content.ReadFromJsonAsync<Vigentes>(Web))!.Versao;
        using var daRedeNova = await EnviarAsync(client, HttpMethod.Get, "/control/api/parametros", token, null, OutroIp);
        Assert.Equal(HttpStatusCode.OK, daRedeNova.StatusCode);

        using var fechada = await SalvarAsync(client, token, versao, "Fechar o escritorio novo", ComIps(antes.Parametros, Ip));
        Assert.Equal(HttpStatusCode.OK, fechada.StatusCode);
        using var recusada = await EnviarAsync(client, HttpMethod.Get, "/control/api/parametros", token, null, OutroIp);
        Assert.Equal(HttpStatusCode.Unauthorized, recusada.StatusCode);
        Assert.Equal(string.Empty, await recusada.Content.ReadAsStringAsync());
        using var login = await EnviarAsync(client, HttpMethod.Post, "/control/login", null, new { email = _super!.Value.Email, senha = Senha }, OutroIp);
        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
    }

    [Theory]
    [InlineData(PerfisDaPlataforma.Financeiro)]
    [InlineData(PerfisDaPlataforma.Leitura)]
    public async Task Reading_needs_only_the_platform_view_and_writing_needs_the_edit_permission(string perfil)
    {
        using var client = db.Api.CreateClient();
        var super = await SuperAsync(client);
        var vigentes = await LerAsync(client, super);
        var token = await AdministradorAsync(client, perfil);

        Assert.Equal(Json(vigentes), Json(await LerAsync(client, token)));
        using var historico = await EnviarAsync(client, HttpMethod.Get, "/control/api/parametros/historico", token);
        Assert.Equal(HttpStatusCode.OK, historico.StatusCode);
        var mudado = vigentes.Parametros with { Plataforma = vigentes.Parametros.Plataforma with { LimiteUsuarios = vigentes.Parametros.Plataforma.LimiteUsuarios + 1 } };
        using var salvar = await SalvarAsync(client, token, vigentes.Versao, "Tentativa sem permissao", mudado);
        Assert.Equal(HttpStatusCode.Forbidden, salvar.StatusCode);
        using var restaurar = await EnviarAsync(client, HttpMethod.Post, "/control/api/parametros/restaurar", token, new { versao = 1, versaoBase = vigentes.Versao, motivo = "Tentativa sem permissao" });
        Assert.Equal(HttpStatusCode.Forbidden, restaurar.StatusCode);
        Assert.Equal(vigentes.Versao, (await LerAsync(client, super)).Versao);
    }

    [Fact]
    public async Task The_versions_are_append_only_and_out_of_reach_of_the_application_credential()
    {
        using var client = db.Api.CreateClient();
        var token = await SuperAsync(client);
        var inicio = await LerAsync(client, token);
        using var salva = await SalvarAsync(client, token, inicio.Versao, "Garantir uma versao", inicio.Parametros with { Plataforma = inicio.Parametros.Plataforma with { ContatoTelefone = Guid.NewGuid().ToString("N")[..10] } });
        Assert.Equal(HttpStatusCode.OK, salva.StatusCode);

        await using (var plataforma = NpgsqlDataSource.Create(db.PlatformConnection))
        {
            foreach (var sql in new[] { "UPDATE plataforma_parametros_versoes SET motivo = 'adulterado'", "DELETE FROM plataforma_parametros_versoes" })
            {
                await using var comando = plataforma.CreateCommand(sql);
                var erro = await Assert.ThrowsAsync<PostgresException>(() => comando.ExecuteNonQueryAsync());
                Assert.Equal("42501", erro.SqlState);
            }
        }

        await using var aplicacao = NpgsqlDataSource.Create(db.AppConnection);
        await using var leitura = aplicacao.CreateCommand("SELECT count(*) FROM plataforma_parametros_versoes");
        Assert.Equal("42501", (await Assert.ThrowsAsync<PostgresException>(() => leitura.ExecuteScalarAsync())).SqlState);
    }
}

/// <summary>F4-0280: the very first read and the first save, which need a database nobody saved to yet (the versions are append-only, so this class has one of its own).</summary>
public sealed partial class PlataformaConfiguracaoSementeEndpointsTests(PlataformaDatabase db) : IClassFixture<PlataformaDatabase>
{
    private const string Senha = "senha-longa-do-super-2026";
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private sealed record Vigentes(int Versao, ParametrosDaPlataforma Parametros);

    private sealed record Sessao(string Token);

    [GeneratedRegex(@"^credencial-temporaria: (\S+)$", RegexOptions.Multiline)]
    private static partial Regex CredencialRegex();

    private static HttpRequestMessage Pedido(HttpMethod metodo, string caminho, string? token, object? corpo, string ip)
    {
        var pedido = new HttpRequestMessage(metodo, new Uri(caminho, UriKind.Relative)) { Content = corpo is null ? null : JsonContent.Create(corpo) };
        if (token is not null)
        {
            pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        pedido.Headers.Add("X-F4T-Csrf", "1");
        pedido.Headers.Add(IpDoTeste.Header, ip);
        return pedido;
    }

    [Fact]
    public async Task Before_any_save_the_defaults_and_the_host_list_apply_and_the_first_save_moves_the_list_to_the_database()
    {
        using var client = db.Api.CreateClient();
        using var saida = new StringWriter();
        var email = $"super-{Guid.NewGuid():N}@flow4.test";
        Assert.Equal(0, await ConsoleDeOperacao.RunAsync(db.Console.Services, ["criar-super-admin", "--operador", "ana.operadora", "--nome", "Super Admin", "--email", email], saida, true, CancellationToken.None));
        var temporaria = CredencialRegex().Match(saida.ToString()).Groups[1].Value;
        using var primeira = Pedido(HttpMethod.Post, "/control/login", null, new { email, senha = temporaria }, "203.0.113.7");
        var token1 = (await (await client.SendAsync(primeira)).Content.ReadFromJsonAsync<Sessao>(Web))!.Token;
        using var troca = Pedido(HttpMethod.Post, "/control/trocar-senha", token1, new { senhaAtual = temporaria, novaSenha = Senha }, "203.0.113.7");
        var token = (await (await client.SendAsync(troca)).Content.ReadFromJsonAsync<Sessao>(Web))!.Token;

        // Version 0: the approved defaults and the list the host started with (a range, here).
        using var ler = Pedido(HttpMethod.Get, "/control/api/parametros", token, null, "203.0.113.50");
        var zero = (await (await client.SendAsync(ler)).Content.ReadFromJsonAsync<Vigentes>(Web))!;
        Assert.Equal(0, zero.Versao);
        Assert.Equal((30, 5, "suspensa", "somente-leitura", 90), (zero.Parametros.Assinaturas.TesteDias, zero.Parametros.Assinaturas.ToleranciaDias, zero.Parametros.Assinaturas.FimDoTeste, zero.Parametros.Assinaturas.AcessoDaSuspensa, zero.Parametros.Assinaturas.JanelaDeLeituraDias));
        Assert.Equal((30, 15, 60, 15, 20), (zero.Parametros.Assinaturas.Limites.ProrrogarTesteFinanceiroDias, zero.Parametros.Assinaturas.Limites.ProrrogarTesteOperacoesDias, zero.Parametros.Assinaturas.Limites.CortesiaDias, zero.Parametros.Assinaturas.Limites.ExcecaoDias, zero.Parametros.Assinaturas.Limites.AjustePercentual));
        Assert.Equal(["203.0.113.0/24"], zero.Parametros.Acesso.Ips.Select(i => i.Endereco));
        using var historicoVazio = Pedido(HttpMethod.Get, "/control/api/parametros/historico", token, null, "203.0.113.7");
        Assert.Equal("[]", await (await client.SendAsync(historicoVazio)).Content.ReadAsStringAsync());

        // The first save, from 203.0.113.7, keeps only that address: from then on the host's range is ignored.
        var so = zero.Parametros with { Acesso = new ParametrosDeAcesso { Ips = [new IpPermitido { Endereco = "203.0.113.7", Descricao = "Escritorio" }] } };
        using var salvar = Pedido(HttpMethod.Put, "/control/api/parametros", token, new { versaoBase = 0, motivo = "Primeira versao: so o escritorio", parametros = so }, "203.0.113.7");
        using var salva = await client.SendAsync(salvar);
        Assert.Equal(HttpStatusCode.OK, salva.StatusCode);
        Assert.Equal(1, (await salva.Content.ReadFromJsonAsync<Vigentes>(Web))!.Versao);
        using var daFaixa = Pedido(HttpMethod.Get, "/control/api/parametros", token, null, "203.0.113.50");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(daFaixa)).StatusCode);
        using var doEscritorio = Pedido(HttpMethod.Get, "/control/api/parametros", token, null, "203.0.113.7");
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(doEscritorio)).StatusCode);
    }
}
