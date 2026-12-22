using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Flow4Tech.Api;
using Flow4Tech.Identidade.Application;
using Flow4Tech.Identidade.Infrastructure;
using Flow4Tech.Infrastructure.Migrator;
using Flow4Tech.Kernel.Authorization;
using Flow4Tech.Plataforma.Application;
using Flow4Tech.Plataforma.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Testcontainers.PostgreSql;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0275: the entry of the Control Tower against real PostgreSQL, through the real HTTP route. Two hosts play the two processes: the API (application credential for the app, platform credential for
/// <c>/control</c>) answers HTTP; the operator console (its own credential, member of the platform role) creates the super admin. Everything is observed from outside: status codes, bodies, rows,
/// the exit code and the output of the console.
/// </summary>
public sealed partial class PlataformaEntradaEndpointsTests(PlataformaDatabase db) : IClassFixture<PlataformaDatabase>
{
    private const string Operador = "ana.operadora";
    private const string NovaSenha = "senha-longa-do-super-2026";
    private const string IpPermitido = "203.0.113.7";
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private sealed record SessaoDto(string Token, DateTimeOffset ExpiraEm, bool DeveTrocarSenha);

    private sealed record EuDto(Guid Id, string Nome, string Email, string Perfil, List<string> Permissoes, string? Ip, string Ambiente);

    private sealed record AppSessaoDto(string AccessToken);

    [GeneratedRegex(@"^credencial-temporaria: (\S+)$", RegexOptions.Multiline)]
    private static partial Regex CredencialRegex();

    [GeneratedRegex(@"^organizacao: ([0-9a-f-]{36})$", RegexOptions.Multiline)]
    private static partial Regex OrganizacaoRegex();

    private async Task<(int Exit, string Output)> ConsoleAsync(params string[] args)
    {
        using var output = new StringWriter();
        var exit = await ConsoleDeOperacao.RunAsync(db.Console.Services, args, output, true, CancellationToken.None);
        return (exit, output.ToString());
    }

    private static string NovoEmail() => $"super-{Guid.NewGuid():N}@flow4.test";

    /// <summary>The platform has ONE super admin: the first test creates it, the others read it.</summary>
    private static readonly SemaphoreSlim Trava = new(1, 1);
    private static (string Email, string Credencial)? _super;

    private async Task<(string Email, string Credencial)> SuperAsync()
    {
        await Trava.WaitAsync();
        try
        {
            if (_super is { } existente)
            {
                return existente;
            }

            var email = NovoEmail();
            var (exit, output) = await ConsoleAsync("criar-super-admin", "--operador", Operador, "--nome", "Super Admin", "--email", email);
            Assert.Equal(0, exit);
            _super = (email, CredencialRegex().Match(output).Groups[1].Value);
            return _super.Value;
        }
        finally
        {
            Trava.Release();
        }
    }

    /// <summary>Signs the super admin in (changing the temporary credential once) and returns a normal session of the control realm.</summary>
    private async Task<(SessaoDto Sessao, string Cookie)> SuperLogadoAsync(HttpClient client)
    {
        var (email, credencial) = await SuperAsync();
        var (status, sessao, cookie) = await LoginAsync(client, email, NovaSenha);
        if (status == HttpStatusCode.OK)
        {
            return (sessao!, cookie!);
        }

        var (primeiro, temporaria, _) = await LoginAsync(client, email, credencial);
        Assert.Equal(HttpStatusCode.OK, primeiro);
        using var troca = Post("/control/trocar-senha", new { senhaAtual = credencial, novaSenha = NovaSenha }, temporaria!.Token);
        using var resposta = await client.SendAsync(troca);
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        return ((await resposta.Content.ReadFromJsonAsync<SessaoDto>(Web))!, CookieDoControl(resposta)!);
    }

    private static HttpRequestMessage Post(string path, object? body = null, string? token = null, string? cookie = null, string ip = IpPermitido)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, new Uri(path, UriKind.Relative));
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (cookie is not null)
        {
            request.Headers.Add("Cookie", cookie);
        }

        request.Headers.Add("X-F4T-Csrf", "1");
        request.Headers.Add(IpDoTeste.Header, ip);
        return request;
    }

    private static HttpRequestMessage Get(string path, string? token, string ip = IpPermitido)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, new Uri(path, UriKind.Relative));
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        request.Headers.Add(IpDoTeste.Header, ip);
        return request;
    }

    private static string? CookieDoControl(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var values)
            ? values.FirstOrDefault(v => v.StartsWith(ControlEndpoints.RefreshCookieName + "=", StringComparison.Ordinal))?.Split(';')[0]
            : null;

    private static async Task<(HttpStatusCode Status, SessaoDto? Sessao, string? Cookie)> LoginAsync(HttpClient client, string email, string senha, string ip = IpPermitido)
    {
        using var request = Post("/control/login", new { email, senha }, ip: ip);
        using var response = await client.SendAsync(request);
        return (response.StatusCode, response.IsSuccessStatusCode ? await response.Content.ReadFromJsonAsync<SessaoDto>(Web) : null, CookieDoControl(response));
    }


    private static async Task<HttpStatusCode> GetStatusAsync(HttpClient client, string path, string? token, string ip = IpPermitido)
    {
        using var response = await GetAsync(client, path, token, ip);
        return response.StatusCode;
    }

    private static async Task<HttpStatusCode> PostStatusAsync(HttpClient client, string path, object? body = null, string? token = null, string? cookie = null, string ip = IpPermitido)
    {
        using var response = await PostAsync(client, path, body, token, cookie, ip);
        return response.StatusCode;
    }

    private static async Task<HttpResponseMessage> GetAsync(HttpClient client, string path, string? token, string ip = IpPermitido)
    {
        using var request = Get(path, token, ip);
        return await client.SendAsync(request);
    }

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string path, object? body = null, string? token = null, string? cookie = null, string ip = IpPermitido)
    {
        using var request = Post(path, body, token, cookie, ip);
        return await client.SendAsync(request);
    }

    private static async Task<HttpStatusCode> StatusAsync(HttpClient client, HttpRequestMessage request)
    {
        using (request)
        using (var response = await client.SendAsync(request))
        {
            return response.StatusCode;
        }
    }

    private static async Task<List<string>> QueryAsync(string connection, string sql, params (string Name, object Value)[] args)
    {
        await using var source = NpgsqlDataSource.Create(connection);
        await using var command = source.CreateCommand(sql);
        foreach (var (name, value) in args)
        {
            command.Parameters.AddWithValue(name, value);
        }

        var rows = new List<string>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            rows.Add(Convert.ToString(reader.GetValue(0), System.Globalization.CultureInfo.InvariantCulture)!);
        }

        return rows;
    }

    private static async Task<string?> SqlStateAsync(string connection, string sql)
    {
        try
        {
            await QueryAsync(connection, sql);
            return null;
        }
        catch (PostgresException ex)
        {
            return ex.SqlState;
        }
    }

    // ---- the first super admin comes only from the console ----

    [Fact]
    public async Task The_console_creates_the_one_super_admin_idempotently_and_refuses_another()
    {
        var (email, credencial) = await SuperAsync();
        Assert.False(string.IsNullOrEmpty(credencial));
        Assert.Equal(["1"], await QueryAsync(db.OwnerConnection, "SELECT count(*) FROM plataforma_administradores WHERE super_admin"));

        var (exitIgual, saidaIgual) = await ConsoleAsync("criar-super-admin", "--operador", Operador, "--nome", "Super Admin", "--email", email);
        Assert.Equal(0, exitIgual);
        Assert.DoesNotContain("credencial-temporaria", saidaIgual, StringComparison.Ordinal);

        var (exitOutro, saidaOutro) = await ConsoleAsync("criar-super-admin", "--operador", Operador, "--nome", "Outro", "--email", NovoEmail());
        Assert.Equal(1, exitOutro);
        Assert.DoesNotContain("credencial-temporaria", saidaOutro, StringComparison.Ordinal);
        Assert.Equal(["1"], await QueryAsync(db.OwnerConnection, "SELECT count(*) FROM plataforma_administradores WHERE super_admin"));
        Assert.Equal(["1"], await QueryAsync(db.OwnerConnection, "SELECT count(*) FROM plataforma_auditoria WHERE acao = 'administrador:criar-super'"));
        Assert.Equal(["0"], await QueryAsync(db.OwnerConnection, "SELECT count(*) FROM plataforma_administradores WHERE senha_hash = @c", ("c", credencial))); // only the hash is stored

        var (exitInvalido, _) = await ConsoleAsync("criar-super-admin", "--operador", Operador, "--nome", "Sem email");
        Assert.Equal(2, exitInvalido);
    }

    [Fact]
    public async Task The_super_admin_cannot_be_demoted_deactivated_or_removed_not_even_by_the_platform_role()
    {
        await SuperAsync();
        Assert.Equal("42501", await SqlStateAsync(db.PlatformConnection, "UPDATE plataforma_administradores SET perfil = 'leitura', super_admin = false WHERE super_admin"));
        Assert.Equal("42501", await SqlStateAsync(db.PlatformConnection, "UPDATE plataforma_administradores SET ativo = false WHERE super_admin"));
        Assert.Equal("42501", await SqlStateAsync(db.PlatformConnection, "DELETE FROM plataforma_administradores WHERE super_admin"));
    }

    // ---- login, forced change, session ----

    [Fact]
    public async Task The_super_admin_signs_in_changes_the_temporary_credential_and_gets_the_profile_and_the_35_permissions()
    {
        var (email, credencial) = await SuperAsync();
        using var client = db.Api.CreateClient();

        var (sessao, _) = await SuperLogadoAsync(client);
        Assert.False(sessao.DeveTrocarSenha);
        Assert.True(sessao.ExpiraEm > DateTimeOffset.UtcNow.AddMinutes(-1));

        using var eu = await GetAsync(client, "/control/eu", sessao.Token);
        Assert.Equal(HttpStatusCode.OK, eu.StatusCode);
        Assert.Equal("no-store", eu.Headers.CacheControl?.ToString());
        var corpo = (await eu.Content.ReadFromJsonAsync<EuDto>(Web))!;
        Assert.Equal(email, corpo.Email);
        Assert.Equal("super", corpo.Perfil);
        Assert.Equal(35, corpo.Permissoes.Count);
        Assert.Equal(IpPermitido, corpo.Ip);
        Assert.Equal("producao", corpo.Ambiente);
        Assert.NotEqual("0", (await QueryAsync(db.OwnerConnection, "SELECT count(*) FROM plataforma_sessoes")).Single());

        // The temporary credential died with the change.
        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(client, email, credencial)).Status);
    }

    [Fact]
    public async Task A_session_that_must_change_the_password_reaches_only_the_change_and_the_exit()
    {
        var email = NovoEmail();
        var (sessao, _) = await TemporariaDeOutroAsync(email);
        using var client = db.Api.CreateClient();
        Assert.True(sessao.DeveTrocarSenha);
        Assert.Equal(HttpStatusCode.Forbidden, await GetStatusAsync(client, "/control/eu", sessao.Token));
        using var curta = await PostAsync(client, "/control/trocar-senha", new { senhaAtual = "qualquer-coisa-aqui", novaSenha = "curta" }, sessao.Token);
        Assert.Equal(HttpStatusCode.BadRequest, curta.StatusCode); // reached the route: the wrong current password is a business answer, not a door
    }

    /// <summary>A second administrator, created by the owner credential with a known password (there is no route that creates one yet), still on its temporary credential.</summary>
    private async Task<(SessaoDto Sessao, string Senha)> TemporariaDeOutroAsync(string email, string perfil = "leitura", bool deveTrocar = true, string senha = "temporaria-de-teste-1")
    {
        await InserirAdministradorAsync(email, perfil, deveTrocar, senha);
        using var client = db.Api.CreateClient();
        var (status, sessao, _) = await LoginAsync(client, email, senha);
        Assert.Equal(HttpStatusCode.OK, status);
        return (sessao!, senha);
    }

    private async Task InserirAdministradorAsync(string email, string perfil, bool deveTrocar, string senha)
    {
        var hash = await db.Api.Services.GetRequiredService<IPasswordHasher>().HashAsync(senha);
        await QueryAsync(
            db.OwnerConnection,
            "INSERT INTO plataforma_administradores (id, nome, email, perfil, super_admin, ativo, senha_hash, deve_trocar_senha, versao_credencial, criado_em) VALUES (@id, 'Pessoa', @e, @p, false, true, @h, @d, 1, now()) RETURNING 1",
            ("id", Guid.NewGuid()), ("e", email), ("p", perfil), ("h", hash), ("d", deveTrocar));
    }

    // ---- the two realms never mix ----

    [Fact]
    public async Task An_app_token_is_refused_on_control_and_a_control_token_is_refused_in_the_app()
    {
        using var client = db.Api.CreateClient();
        var (controle, _) = await SuperLogadoAsync(client);
        var appToken = await DonoDeUmaOrganizacaoAsync(client);

        // The app token is valid in the app ...
        using var noApp = new HttpRequestMessage(HttpMethod.Get, new Uri("/unidades", UriKind.Relative));
        noApp.Headers.Authorization = new AuthenticationHeaderValue("Bearer", appToken);
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(client, noApp));
        // ... and refused by every route of the Control Tower.
        Assert.Equal(HttpStatusCode.Unauthorized, await GetStatusAsync(client, "/control/eu", appToken));
        Assert.Equal(HttpStatusCode.Unauthorized, await PostStatusAsync(client, "/control/trocar-senha", new { senhaAtual = "x", novaSenha = "y" }, appToken));

        // The control token is valid on control and refused by the app.
        Assert.Equal(HttpStatusCode.OK, await GetStatusAsync(client, "/control/eu", controle.Token));
        using var controleNoApp = new HttpRequestMessage(HttpMethod.Get, new Uri("/unidades", UriKind.Relative));
        controleNoApp.Headers.Authorization = new AuthenticationHeaderValue("Bearer", controle.Token);
        Assert.Equal(HttpStatusCode.Unauthorized, await StatusAsync(client, controleNoApp));
    }

    private async Task<string> DonoDeUmaOrganizacaoAsync(HttpClient client)
    {
        var chave = "org-" + Guid.NewGuid().ToString("N")[..12];
        var email = $"dono-{Guid.NewGuid():N}@bar.test";
        var (exit, output) = await ConsoleAsync("criar-organizacao", "--operador", Operador, "--chave", chave, "--nome", "Bar " + chave, "--unidade", "Centro", "--dono-email", email, "--dono-nome", "Dona do Bar");
        Assert.Equal(0, exit);
        Assert.NotEmpty(OrganizacaoRegex().Match(output).Groups[1].Value);
        var credencial = CredencialRegex().Match(output).Groups[1].Value;
        using var login = new HttpRequestMessage(HttpMethod.Post, new Uri("/login", UriKind.Relative)) { Content = JsonContent.Create(new { email, senha = credencial }) };
        login.Headers.Add("X-F4T-Csrf", "1");
        using var temporaria = await client.SendAsync(login);
        Assert.Equal(HttpStatusCode.OK, temporaria.StatusCode);
        var token = (await temporaria.Content.ReadFromJsonAsync<AppSessaoDto>(Web))!.AccessToken;
        using var troca = new HttpRequestMessage(HttpMethod.Post, new Uri("/sessao/trocar-senha", UriKind.Relative)) { Content = JsonContent.Create(new { senhaAtual = credencial, novaSenha = "senha-longa-do-dono-2026" }) };
        troca.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        troca.Headers.Add("X-F4T-Csrf", "1");
        using var normal = await client.SendAsync(troca);
        Assert.Equal(HttpStatusCode.OK, normal.StatusCode);
        return (await normal.Content.ReadFromJsonAsync<AppSessaoDto>(Web))!.AccessToken;
    }

    // ---- address list and the five attempts: the same generic answer ----

    [Fact]
    public async Task A_login_from_outside_the_address_list_is_refused_like_a_wrong_password()
    {
        var (email, _) = await SuperAsync();
        using var client = db.Api.CreateClient();

        var (_, sessaoDentro, _) = await SuperLogadoAsyncEmSilencio(client);
        Assert.NotNull(sessaoDentro);

        using var fora = Post("/control/login", new { email, senha = NovaSenha }, ip: "198.51.100.9");
        using var respostaFora = await client.SendAsync(fora);
        using var errada = Post("/control/login", new { email = NovoEmail(), senha = "senha-errada-qualquer" });
        using var respostaErrada = await client.SendAsync(errada);

        Assert.Equal(HttpStatusCode.Unauthorized, respostaFora.StatusCode);
        Assert.Equal(respostaErrada.StatusCode, respostaFora.StatusCode);
        Assert.Equal(await respostaErrada.Content.ReadAsStringAsync(), await respostaFora.Content.ReadAsStringAsync());
        Assert.Equal(string.Empty, await respostaFora.Content.ReadAsStringAsync());
        Assert.Null(CookieDoControl(respostaFora));

        // The right token from a wrong address is refused as well (the list guards every route, not only the login).
        var (sessao, _) = await SuperLogadoAsync(client);
        Assert.Equal(HttpStatusCode.Unauthorized, await GetStatusAsync(client, "/control/eu", sessao.Token, ip: "198.51.100.9"));
        // An address the host could not determine is never allowed.
        using var semEndereco = Get("/control/eu", sessao.Token);
        semEndereco.Headers.Remove(IpDoTeste.Header);
        Assert.Equal(HttpStatusCode.Unauthorized, await StatusAsync(client, semEndereco));
    }

    private async Task<(HttpStatusCode, SessaoDto?, string?)> SuperLogadoAsyncEmSilencio(HttpClient client)
    {
        var (sessao, cookie) = await SuperLogadoAsync(client);
        return (HttpStatusCode.OK, sessao, cookie);
    }

    [Fact]
    public async Task The_sixth_wrong_attempt_is_refused_with_the_same_answer_even_with_the_right_password()
    {
        var email = NovoEmail();
        await InserirAdministradorAsync(email, "leitura", deveTrocar: false, senha: "senha-certa-do-leitor-1");
        using var client = db.Api.CreateClient();

        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(client, email, "errada-" + i)).Status);
        }

        var (status, sessao, cookie) = await LoginAsync(client, email, "senha-certa-do-leitor-1");
        Assert.Equal(HttpStatusCode.Unauthorized, status);
        Assert.Null(sessao);
        Assert.Null(cookie);

        // An e-mail that does not exist is held exactly the same: the lock tells nothing about who exists.
        var desconhecido = NovoEmail();
        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(client, desconhecido, "errada-" + i)).Status);
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(client, desconhecido, "outra-tentativa-1")).Status);
        // The failures of the KNOWN administrator are in the platform trail; the unknown one's are not (no row to blame, no flooding of the trail).
        Assert.Equal(["5"], await QueryAsync(db.OwnerConnection, "SELECT count(*) FROM plataforma_auditoria WHERE acao = 'administrador:login-falhar' AND resultado = 'negado' AND objeto_id = (SELECT id::text FROM plataforma_administradores WHERE email = @e)", ("e", email)));
    }

    [Fact]
    public async Task A_deactivated_administrator_and_an_expired_temporary_credential_get_the_same_refusal()
    {
        var desativado = NovoEmail();
        await InserirAdministradorAsync(desativado, "suporte", deveTrocar: false, senha: "senha-do-desativado-1");
        await QueryAsync(db.OwnerConnection, "UPDATE plataforma_administradores SET ativo = false WHERE email = @e RETURNING 1", ("e", desativado));
        var vencido = NovoEmail();
        await InserirAdministradorAsync(vencido, "suporte", deveTrocar: true, senha: "senha-do-vencido-1");
        await QueryAsync(db.OwnerConnection, "UPDATE plataforma_administradores SET temporaria_expira_em = now() - interval '1 hour' WHERE email = @e RETURNING 1", ("e", vencido));
        using var client = db.Api.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(client, desativado, "senha-do-desativado-1")).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(client, vencido, "senha-do-vencido-1")).Status);
    }

    // ---- the platform credential is not the application credential ----

    [Fact]
    public async Task The_application_credential_reads_and_writes_none_of_the_platform_tables_and_the_platform_credential_reads_no_tenant_table()
    {
        await SuperAsync();
        foreach (var tabela in new[] { "plataforma_administradores", "plataforma_sessoes", "plataforma_auditoria" })
        {
            Assert.Equal("42501", await SqlStateAsync(db.AppConnection, $"SELECT * FROM {tabela}"));
            Assert.Equal("42501", await SqlStateAsync(db.AppConnection, $"DELETE FROM {tabela}"));
            Assert.Equal("42501", await SqlStateAsync(db.AppConnection, $"UPDATE {tabela} SET id = id"));
        }

        Assert.Equal("42501", await SqlStateAsync(db.AppConnection, "INSERT INTO plataforma_auditoria (id, sequencia, acao, resultado, em, hash_anterior, hash) VALUES (gen_random_uuid(), 999, 'x:y', 'sucesso', now(), '', '')"));
        // The operator credential is a member of the platform role (that is how the console creates the super admin) but the web credential is not.
        Assert.Equal(["True"], await QueryAsync(db.OwnerConnection, "SELECT pg_has_role('flow4tech_operador', 'flow4tech_plataforma', 'MEMBER')"));
        Assert.Equal(["False"], await QueryAsync(db.OwnerConnection, "SELECT pg_has_role('flow4tech_app', 'flow4tech_plataforma', 'MEMBER')"));
        // The platform role has no way into the organizations' data.
        foreach (var tabela in new[] { "contas", "credenciais", "sessoes", "auditoria_registros", "organizacoes", "comandas" })
        {
            Assert.Equal("42501", await SqlStateAsync(db.PlatformConnection, $"SELECT * FROM {tabela}"));
        }
    }

    // ---- the audit trail of the platform ----

    [Fact]
    public async Task Every_administrator_login_is_in_the_chained_append_only_trail_and_the_trail_verifies()
    {
        var email = NovoEmail();
        await InserirAdministradorAsync(email, "financeiro", deveTrocar: false, senha: "senha-do-financeiro-1");
        using var client = db.Api.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(client, email, "senha-do-financeiro-1")).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(client, email, "senha-errada-do-financeiro")).Status);

        var id = (await QueryAsync(db.OwnerConnection, "SELECT id::text FROM plataforma_administradores WHERE email = @e", ("e", email))).Single();
        Assert.Equal(["administrador:entrar"], await QueryAsync(db.OwnerConnection, "SELECT acao FROM plataforma_auditoria WHERE administrador_id = @i AND resultado = 'sucesso'", ("i", Guid.Parse(id))));
        Assert.Equal(["administrador:login-falhar"], await QueryAsync(db.OwnerConnection, "SELECT acao FROM plataforma_auditoria WHERE administrador_id = @i AND resultado = 'negado'", ("i", Guid.Parse(id))));
        var depois = (await QueryAsync(db.OwnerConnection, "SELECT depois FROM plataforma_auditoria WHERE administrador_id = @i AND resultado = 'sucesso'", ("i", Guid.Parse(id)))).Single();
        Assert.DoesNotContain("senha", depois, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("financeiro", depois, StringComparison.Ordinal);

        // Chained: sequence 1, 2, 3... and every record links to the hash of the previous one.
        Assert.Equal(["0"], await QueryAsync(db.OwnerConnection, "SELECT count(*) FROM plataforma_auditoria a LEFT JOIN plataforma_auditoria p ON p.sequencia = a.sequencia - 1 WHERE a.sequencia > 1 AND (p.hash IS NULL OR a.hash_anterior <> p.hash)"));
        var verificacao = await db.Api.Services.GetRequiredService<IAuditoriaDaPlataforma>().VerificarAsync(CancellationToken.None);
        Assert.True(verificacao.Integra);
        Assert.True(verificacao.Registros >= 3);

        // Append-only by privilege: not even the platform role changes or removes a record.
        Assert.Equal("42501", await SqlStateAsync(db.PlatformConnection, "UPDATE plataforma_auditoria SET resultado = 'sucesso'"));
        Assert.Equal("42501", await SqlStateAsync(db.PlatformConnection, "DELETE FROM plataforma_auditoria"));
        Assert.Equal("42501", await SqlStateAsync(db.PlatformConnection, "TRUNCATE plataforma_auditoria"));
    }

    [Fact]
    public async Task The_audit_record_commits_with_the_act_so_a_failed_act_leaves_no_record()
    {
        var emails = db.Api.Services.GetRequiredService<IUnidadeDaPlataforma>();
        var auditoria = db.Api.Services.GetRequiredService<IAuditoriaDaPlataforma>();
        var marca = "teste-atomicidade-" + Guid.NewGuid().ToString("N");
        await Assert.ThrowsAsync<InvalidOperationException>(() => emails.ExecutarAsync<bool>(async ct =>
        {
            await auditoria.RegistrarAsync(new Flow4Tech.Kernel.Audit.AuditEntry { Action = "administrador:entrar", ObjectType = "teste", ObjectId = marca }, null, ct);
            throw new InvalidOperationException("o ato falhou");
        }));
        Assert.Equal(["0"], await QueryAsync(db.OwnerConnection, "SELECT count(*) FROM plataforma_auditoria WHERE objeto_id = @m", ("m", marca)));

        // Outside a unit of work a record has no transaction of its own (it would split the act and its trace).
        await Assert.ThrowsAsync<InvalidOperationException>(() => auditoria.RegistrarAsync(new Flow4Tech.Kernel.Audit.AuditEntry { Action = "administrador:entrar" }, null, CancellationToken.None));
        // A secret never reaches the trail.
        await Assert.ThrowsAsync<Flow4Tech.Kernel.Audit.AuditSecretException>(() => emails.ExecutarAsync<bool>(async ct =>
        {
            await auditoria.RegistrarAsync(new Flow4Tech.Kernel.Audit.AuditEntry { Action = "administrador:entrar", After = new System.Text.Json.Nodes.JsonObject { ["senha"] = "x" } }, null, ct);
            return true;
        }));
    }

    [Fact]
    public async Task An_altered_record_is_found_by_the_verification()
    {
        var email = NovoEmail();
        await InserirAdministradorAsync(email, "operacoes", deveTrocar: false, senha: "senha-das-operacoes-1");
        using var client = db.Api.CreateClient();
        await LoginAsync(client, email, "senha-das-operacoes-1");
        var id = Guid.Parse((await QueryAsync(db.OwnerConnection, "SELECT id::text FROM plataforma_administradores WHERE email = @e", ("e", email))).Single());

        // Only the owner credential could tamper (the platform role has no UPDATE): it is exactly what the verification exists for.
        await QueryAsync(db.OwnerConnection, "UPDATE plataforma_auditoria SET depois = '{\"perfil\":\"super\"}' WHERE administrador_id = @i AND acao = 'administrador:entrar' RETURNING 1", ("i", id));
        var verificacao = await db.Api.Services.GetRequiredService<IAuditoriaDaPlataforma>().VerificarAsync(CancellationToken.None);
        Assert.False(verificacao.Integra);
        Assert.Equal(ViolacaoDaCadeia.Alterado, verificacao.Tipo);
        // Put it back so the other tests keep a whole chain.
        await QueryAsync(db.OwnerConnection, "UPDATE plataforma_auditoria SET depois = '{\"perfil\":\"operacoes\",\"trocaObrigatoria\":false}' WHERE administrador_id = @i AND acao = 'administrador:entrar' RETURNING 1", ("i", id));
        Assert.True((await db.Api.Services.GetRequiredService<IAuditoriaDaPlataforma>().VerificarAsync(CancellationToken.None)).Integra);
    }

    [Fact]
    public async Task The_super_admin_is_told_of_every_administrator_login()
    {
        await SuperAsync();
        var email = NovoEmail();
        await InserirAdministradorAsync(email, "suporte", deveTrocar: false, senha: "senha-do-suporte-1");
        var enviador = db.Api.Services.GetRequiredService<EnviadorDeEmailDeDesenvolvimento>();
        var antes = enviador.Enviadas.Count(m => m.Assunto.Contains("Control Tower", StringComparison.Ordinal));
        using var client = db.Api.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(client, email, "senha-do-suporte-1")).Status);

        var avisos = enviador.Enviadas.Where(m => m.Assunto.Contains("Control Tower", StringComparison.Ordinal)).ToList();
        Assert.Equal(antes + 1, avisos.Count);
        Assert.Equal(_super!.Value.Email, avisos[^1].Para);
        Assert.Contains("Pessoa", avisos[^1].Texto, StringComparison.Ordinal);
        Assert.Contains(IpPermitido, avisos[^1].Texto, StringComparison.Ordinal);
    }

    // ---- sessions: short, renewed, rotated, ended ----

    [Fact]
    public async Task The_refresh_cookie_renews_the_session_rotates_and_a_reused_token_kills_it()
    {
        using var client = db.Api.CreateClient();
        var (sessao, cookie) = await SuperLogadoAsync(client);

        using var renovar = Post("/control/renovar", cookie: cookie);
        using var renovada = await client.SendAsync(renovar);
        Assert.Equal(HttpStatusCode.OK, renovada.StatusCode);
        var nova = (await renovada.Content.ReadFromJsonAsync<SessaoDto>(Web))!;
        var novoCookie = CookieDoControl(renovada)!;
        Assert.NotEqual(cookie, novoCookie);
        Assert.Equal(HttpStatusCode.OK, await GetStatusAsync(client, "/control/eu", nova.Token));

        // The used token presented again: refused, and the session is gone with it (also the one just issued).
        Assert.Equal(HttpStatusCode.Unauthorized, await PostStatusAsync(client, "/control/renovar", cookie: cookie));
        Assert.Equal(HttpStatusCode.Unauthorized, await GetStatusAsync(client, "/control/eu", nova.Token));
        Assert.Equal(HttpStatusCode.Unauthorized, await PostStatusAsync(client, "/control/renovar", cookie: novoCookie));
        Assert.Equal(HttpStatusCode.Unauthorized, await GetStatusAsync(client, "/control/eu", sessao.Token));
        Assert.NotEmpty(await QueryAsync(db.OwnerConnection, "SELECT acao FROM plataforma_auditoria WHERE acao = 'administrador:refresh-reutilizado'"));
    }

    [Fact]
    public async Task Refresh_needs_the_control_cookie_and_the_csrf_header_and_an_app_cookie_does_nothing()
    {
        using var client = db.Api.CreateClient();
        var (_, cookie) = await SuperLogadoAsync(client);
        Assert.Equal(HttpStatusCode.Unauthorized, await PostStatusAsync(client, "/control/renovar"));
        Assert.Equal(HttpStatusCode.Unauthorized, await PostStatusAsync(client, "/control/renovar", cookie: "__Host-f4t_refresh=" + cookie.Split('=')[1]));
        using var semCsrf = Post("/control/renovar", cookie: cookie);
        semCsrf.Headers.Remove("X-F4T-Csrf");
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(client, semCsrf));
    }

    [Fact]
    public async Task Signing_out_ends_the_session_for_the_next_request()
    {
        var email = NovoEmail();
        await InserirAdministradorAsync(email, "leitura", deveTrocar: false, senha: "senha-de-quem-sai-1");
        using var client = db.Api.CreateClient();
        var (_, sessao, cookie) = await LoginAsync(client, email, "senha-de-quem-sai-1");
        Assert.Equal(HttpStatusCode.OK, await GetStatusAsync(client, "/control/eu", sessao!.Token));

        Assert.Equal(HttpStatusCode.NoContent, await PostStatusAsync(client, "/control/sair", cookie: cookie));
        Assert.Equal(HttpStatusCode.Unauthorized, await GetStatusAsync(client, "/control/eu", sessao.Token));
        Assert.Equal(HttpStatusCode.Unauthorized, await PostStatusAsync(client, "/control/renovar", cookie: cookie));
        Assert.Equal(HttpStatusCode.NoContent, await PostStatusAsync(client, "/control/sair")); // nothing tells whether there was a session
    }

    [Fact]
    public async Task Deactivating_an_administrator_ends_their_session_on_the_next_request_and_a_changed_password_ends_the_others()
    {
        var email = NovoEmail();
        await InserirAdministradorAsync(email, "leitura", deveTrocar: false, senha: "senha-do-desligado-1");
        using var client = db.Api.CreateClient();
        var (_, sessao, _) = await LoginAsync(client, email, "senha-do-desligado-1");
        Assert.Equal(HttpStatusCode.OK, await GetStatusAsync(client, "/control/eu", sessao!.Token));

        // Another session of the same person; changing the password through the first one ends it.
        var (_, outra, _) = await LoginAsync(client, email, "senha-do-desligado-1");
        using var troca = await PostAsync(client, "/control/trocar-senha", new { senhaAtual = "senha-do-desligado-1", novaSenha = "nova-senha-do-desligado-2" }, sessao.Token);
        Assert.Equal(HttpStatusCode.OK, troca.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, await GetStatusAsync(client, "/control/eu", outra!.Token));
        Assert.Equal(HttpStatusCode.Unauthorized, await GetStatusAsync(client, "/control/eu", sessao.Token));
        var nova = (await troca.Content.ReadFromJsonAsync<SessaoDto>(Web))!;
        Assert.Equal(HttpStatusCode.OK, await GetStatusAsync(client, "/control/eu", nova.Token));

        await QueryAsync(db.OwnerConnection, "UPDATE plataforma_administradores SET ativo = false WHERE email = @e RETURNING 1", ("e", email));
        Assert.Equal(HttpStatusCode.Unauthorized, await GetStatusAsync(client, "/control/eu", nova.Token));
    }

    [Fact]
    public async Task The_password_change_refuses_a_wrong_current_password_a_short_one_and_another_persons_session_is_not_a_path()
    {
        var email = NovoEmail();
        await InserirAdministradorAsync(email, "leitura", deveTrocar: false, senha: "senha-do-trocador-1");
        using var client = db.Api.CreateClient();
        var (_, sessao, _) = await LoginAsync(client, email, "senha-do-trocador-1");

        using var errada = await PostAsync(client, "/control/trocar-senha", new { senhaAtual = "nao-e-essa-nao", novaSenha = "nova-senha-longa-1" }, sessao!.Token);
        Assert.Equal(HttpStatusCode.BadRequest, errada.StatusCode);
        Assert.Contains("senha-atual-invalida", await errada.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        using var curta = await PostAsync(client, "/control/trocar-senha", new { senhaAtual = "senha-do-trocador-1", novaSenha = "curta" }, sessao.Token);
        Assert.Equal(HttpStatusCode.BadRequest, curta.StatusCode);
        Assert.Contains("senha-invalida", await curta.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        using var semCorpo = await PostAsync(client, "/control/trocar-senha", new { }, sessao.Token);
        Assert.Equal(HttpStatusCode.Forbidden, semCorpo.StatusCode); // no current password: refused without saying why
        Assert.Equal(HttpStatusCode.OK, await GetStatusAsync(client, "/control/eu", sessao.Token)); // nothing changed
    }

    // ---- the door as a unit: permission and the missing key ----

    [Fact]
    public async Task The_middleware_decides_the_platform_permission_for_the_profile_of_the_administrator()
    {
        var leitor = NovoEmail();
        await InserirAdministradorAsync(leitor, "leitura", deveTrocar: false, senha: "senha-do-leitor-2");
        var financeiro = NovoEmail();
        await InserirAdministradorAsync(financeiro, "financeiro", deveTrocar: false, senha: "senha-do-financeiro-2");
        using var client = db.Api.CreateClient();
        var (_, sessaoLeitor, _) = await LoginAsync(client, leitor, "senha-do-leitor-2");
        var (_, sessaoFinanceiro, _) = await LoginAsync(client, financeiro, "senha-do-financeiro-2");
        var (sessaoSuper, _) = await SuperLogadoAsync(client);

        // The same engine behind the same interface the organizations use, asked for each administrator.
        Assert.Equal(StatusDoMiddleware(HttpStatusCode.Forbidden), await RodarMiddlewareAsync(sessaoLeitor!.Token, PermissoesDaPlataforma.OrganizacaoCriar));
        Assert.Equal(StatusDoMiddleware(HttpStatusCode.OK), await RodarMiddlewareAsync(sessaoLeitor.Token, PermissoesDaPlataforma.CobrancaVer));
        Assert.Equal(StatusDoMiddleware(HttpStatusCode.OK), await RodarMiddlewareAsync(sessaoFinanceiro!.Token, PermissoesDaPlataforma.AssinaturaRegistrarPagamento));
        Assert.Equal(StatusDoMiddleware(HttpStatusCode.Forbidden), await RodarMiddlewareAsync(sessaoFinanceiro.Token, PermissoesDaPlataforma.AssinaturaBloquear));
        Assert.Equal(StatusDoMiddleware(HttpStatusCode.OK), await RodarMiddlewareAsync(sessaoSuper.Token, PermissoesDaPlataforma.SegurancaEmergencia));
        Assert.Equal(StatusDoMiddleware(HttpStatusCode.Unauthorized), await RodarMiddlewareAsync("token-invalido", PermissoesDaPlataforma.PlataformaVer));

        var engine = db.Api.Services.GetRequiredService<AutorizacaoDaPlataforma>();
        var idLeitor = Guid.Parse((await QueryAsync(db.OwnerConnection, "SELECT id::text FROM plataforma_administradores WHERE email = @e", ("e", leitor))).Single());
        Assert.False((await engine.DecidirAsync(new Subject(idLeitor, []), "inventada:permissao", new Scope(Guid.Empty), new DecisionContext())).IsAllowed);
        Assert.False((await engine.DecidirAsync(new Subject(Guid.NewGuid(), []), PermissoesDaPlataforma.PlataformaVer, new Scope(Guid.Empty), new DecisionContext())).IsAllowed);
        await QueryAsync(db.OwnerConnection, "UPDATE plataforma_administradores SET ativo = false WHERE id = @i RETURNING 1", ("i", idLeitor));
        Assert.False((await engine.DecidirAsync(new Subject(idLeitor, []), PermissoesDaPlataforma.PlataformaVer, new Scope(Guid.Empty), new DecisionContext())).IsAllowed);
    }

    private static int StatusDoMiddleware(HttpStatusCode status) => (int)status;

    /// <summary>Runs the real <see cref="ControlMiddleware"/> for a fake route that names <paramref name="permissao"/>, with the real services. 200 means it reached the next delegate.</summary>
    private async Task<int> RodarMiddlewareAsync(string token, string permissao)
    {
        using var escopo = db.Api.Services.CreateScope();
        var contexto = new DefaultHttpContext { RequestServices = escopo.ServiceProvider };
        contexto.Connection.RemoteIpAddress = IPAddress.Parse(IpPermitido);
        contexto.Request.Headers.Authorization = "Bearer " + token;
        contexto.SetEndpoint(new Microsoft.AspNetCore.Http.Endpoint(null, new EndpointMetadataCollection(new ControlRouteMetadata(permissao, true, false)), "teste"));
        var chegou = false;
        await new ControlMiddleware(_ =>
        {
            chegou = true;
            return Task.CompletedTask;
        }).InvokeAsync(contexto);
        return chegou ? 200 : contexto.Response.StatusCode;
    }

    [Fact]
    public async Task Without_a_control_signing_key_the_control_tower_is_not_there()
    {
        using var semChave = new ControlFactory(db, controlKey: null);
        using var client = semChave.CreateClient();
        Assert.Equal(HttpStatusCode.NotFound, await PostStatusAsync(client, "/control/login", new { email = "a@b.test", senha = "qualquer-senha-longa" }));
        Assert.Equal(HttpStatusCode.NotFound, await GetStatusAsync(client, "/control/eu", "x"));
    }

    [Fact]
    public async Task The_contract_names_every_control_route_with_a_stable_operation_id()
    {
        var endpoints = ((IEndpointRouteBuilderAcessor)new EndpointsAcessor(db.Api.Services)).Rotas();
        var nomes = endpoints.Where(e => e.Key.Contains("/control/", StringComparison.Ordinal)).ToDictionary(e => e.Key, e => e.Value);
        Assert.Equal("controlLogin", nomes["POST /control/login"]);
        Assert.Equal("controlRenovar", nomes["POST /control/renovar"]);
        Assert.Equal("controlSair", nomes["POST /control/sair"]);
        Assert.Equal("controlTrocarSenha", nomes["POST /control/trocar-senha"]);
        Assert.Equal("controlEu", nomes["GET /control/eu"]);
        await Task.CompletedTask;
    }

    private interface IEndpointRouteBuilderAcessor
    {
        Dictionary<string, string?> Rotas();
    }

    private sealed class EndpointsAcessor(IServiceProvider services) : IEndpointRouteBuilderAcessor
    {
        public Dictionary<string, string?> Rotas() =>
            services.GetRequiredService<Microsoft.AspNetCore.Routing.EndpointDataSource>().Endpoints
                .OfType<Microsoft.AspNetCore.Routing.RouteEndpoint>()
                .ToDictionary(e => RoutePermissions.KeyOf(e), e => e.Metadata.GetMetadata<Microsoft.AspNetCore.Routing.IEndpointNameMetadata>()?.EndpointName);
    }
}

/// <summary>Sets the address of the caller from a test header (TestServer has none): the Control Tower decides by the REAL address, so the tests choose it.</summary>
internal sealed class IpDoTeste : IStartupFilter
{
    public const string Header = "X-Test-Ip";

    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
    {
        ArgumentNullException.ThrowIfNull(next);
        return app =>
        {
            app.Use(async (context, proximo) =>
            {
                if (context.Request.Headers.TryGetValue(Header, out var valor) && IPAddress.TryParse(valor.ToString(), out var ip))
                {
                    context.Connection.RemoteIpAddress = ip;
                }

                await proximo();
            });
            next(app);
        };
    }
}

internal sealed class ControlFactory(PlataformaDatabase db, string? controlKey = "chave-de-controle-de-teste-0123456789-abcdef", bool console = false) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.UseEnvironment("Testing");
        builder.ConfigureTestServices(services => services.AddTransient<IStartupFilter, IpDoTeste>());
        builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                // The console runs with ITS OWN credential for everything, the platform tables included (the operator role is a member of the platform role); the API uses the application and the platform ones.
                ["ConnectionStrings:Default"] = console ? db.OperatorConnection : db.AppConnection,
                ["ConnectionStrings:Platform"] = console ? db.OperatorConnection : db.PlatformConnection,
                // The acts of the Control Tower on organizations (F4-0277) use the console role's credential, only inside their own door.
                ["Flow4Tech:Tokens:AppKey"] = "chave-de-teste-nao-usar-em-producao-0123456789",
                ["Flow4Tech:Tokens:ControlKey"] = controlKey,
                ["Flow4Tech:Plataforma:IpsPermitidos"] = "203.0.113.0/24",
                ["Flow4Tech:Identidade:TempoMinimoDeLoginMs"] = "0",
                ["Flow4Tech:Outbox:IntervaloSegundos"] = "0",
                // The routines of the subscription are called by the tests with the instant they choose, never by a timer.
                ["Flow4Tech:Plataforma:AssinaturaRotinaSegundos"] = "0",
            }));
    }
}

/// <summary>One migrated PostgreSQL for the class; the migrator gives the three logins (application, console, platform), two hosts open it (the API and the console).</summary>
public sealed class PlataformaDatabase : IAsyncLifetime, IDisposable
{
    private readonly PostgreSqlContainer _postgres = PostgresDeTeste.Builder().Build();
    private ControlFactory? _api;
    private ControlFactory? _console;

    public string OwnerConnection { get; private set; } = "";

    public string AppConnection { get; private set; } = "";

    public string OperatorConnection { get; private set; } = "";

    public string PlatformConnection { get; private set; } = "";

    internal ControlFactory Api => _api!;

    internal ControlFactory Console => _console!;

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        var owner = new NpgsqlConnectionStringBuilder(_postgres.GetConnectionString());
        OwnerConnection = owner.ConnectionString;
        var app = new NpgsqlConnectionStringBuilder(OwnerConnection) { Username = "flow4tech_app", Password = "app-secret-for-test" };
        var op = new NpgsqlConnectionStringBuilder(OwnerConnection) { Username = "flow4tech_operador", Password = "operador-secret-for-test-0123456789" };
        var platform = new NpgsqlConnectionStringBuilder(OwnerConnection) { Username = "flow4tech_plataforma", Password = "plataforma-secret-for-test-0123456789" };
        AppConnection = app.ConnectionString;
        OperatorConnection = op.ConnectionString;
        PlatformConnection = platform.ConnectionString;
        using var output = new StringWriter();
        var env = new Dictionary<string, string?>
        {
            ["MIGRATION_DATABASE_URL"] = $"postgres://{owner.Username}:{Uri.EscapeDataString(owner.Password!)}@{owner.Host}:{owner.Port}/{owner.Database}",
            ["APP_DB_PASSWORD"] = app.Password,
            ["OPERATOR_DB_PASSWORD"] = op.Password,
            ["PLATFORM_DB_PASSWORD"] = platform.Password,
            ["ConnectionStrings__Default"] = AppConnection,
            ["MIGRATIONS_DIR"] = SessoesEndpointsTests.MigrationsDirectory(),
        };
        Assert.True(await MigratorHost.RunAsync(name => env.GetValueOrDefault(name), output, CancellationToken.None) == 0, output.ToString());
        Assert.Contains("flow4tech_plataforma has LOGIN", output.ToString(), StringComparison.Ordinal);
        _api = new ControlFactory(this);
        _console = new ControlFactory(this, console: true);
    }

    public Task DisposeAsync() => _postgres.DisposeAsync().AsTask();

    public void Dispose()
    {
        _api?.Dispose();
        _console?.Dispose();
    }
}
