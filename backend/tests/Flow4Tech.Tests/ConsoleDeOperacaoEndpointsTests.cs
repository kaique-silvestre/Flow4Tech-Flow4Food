using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Flow4Tech.Api;
using Flow4Tech.Identidade.Application;
using Flow4Tech.Identidade.Infrastructure;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Flow4Tech.Infrastructure.Migrator;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;
using Testcontainers.PostgreSql;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0250: the operator console against real PostgreSQL. Two separate hosts play the two processes: the API (application credential, RLS) answers HTTP, the console (its own credential,
/// <c>flow4tech_operador</c>) runs the commands. Everything is observed from outside: HTTP status of the next call, rows in the database, the exit code and the output.
/// </summary>
public sealed partial class ConsoleDeOperacaoEndpointsTests(ConsoleDeOperacaoDatabase db) : IClassFixture<ConsoleDeOperacaoDatabase>
{
    private const string NovaSenha = "senha-longa-do-dono-2026";
    private const string Operador = "ana.operadora";
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private sealed record SessaoDto(string AccessToken, bool DeveTrocarSenha, Guid? UnidadeAtivaId);

    private sealed record Criada(int Exit, string Output, Guid Organizacao, string Email, string Credencial);

    [GeneratedRegex(@"^credencial-temporaria: (\S+)$", RegexOptions.Multiline)]
    private static partial Regex CredencialRegex();

    [GeneratedRegex(@"^organizacao: ([0-9a-f-]{36})$", RegexOptions.Multiline)]
    private static partial Regex OrganizacaoRegex();

    private async Task<(int Exit, string Output)> RunAsync(params string[] args)
    {
        using var output = new StringWriter();
        var exit = await ConsoleDeOperacao.RunAsync(db.Console.Services, args, output, true, CancellationToken.None);
        return (exit, output.ToString());
    }

    private async Task<Criada> CriarAsync(string? chave = null, string? email = null)
    {
        chave ??= "org-" + Guid.NewGuid().ToString("N")[..12];
        email ??= $"dono-{Guid.NewGuid():N}@bar.test";
        var (exit, output) = await RunAsync("criar-organizacao", "--operador", Operador, "--chave", chave, "--nome", "Bar " + chave, "--unidade", "Centro", "--dono-email", email, "--dono-nome", "Dona do Bar");
        Assert.Equal(0, exit);
        var organizacao = Guid.Parse(OrganizacaoRegex().Match(output).Groups[1].Value);
        return new Criada(exit, output, organizacao, email, CredencialRegex().Match(output).Groups[1].Value);
    }

    private static HttpRequestMessage Post(string path, object? body = null, string? token = null, string? cookie = null)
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
        return request;
    }

    private static async Task<(HttpStatusCode Status, SessaoDto? Sessao, string? Cookie)> LoginAsync(HttpClient client, string email, string senha)
    {
        using var request = Post("/login", new { email, senha });
        using var response = await client.SendAsync(request);
        return (response.StatusCode, response.IsSuccessStatusCode ? await response.Content.ReadFromJsonAsync<SessaoDto>(Web) : null, RefreshCookie(response));
    }

    private static string? RefreshCookie(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var values) ? values.FirstOrDefault(v => v.StartsWith("__Host-f4t_refresh=", StringComparison.Ordinal))?.Split(';')[0] : null;

    private static async Task<HttpStatusCode> GetAsync(HttpClient client, string path, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(path, UriKind.Relative));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await client.SendAsync(request);
        return response.StatusCode;
    }

    /// <summary>The owner signs in with the printed temporary credential, changes it (forced) and returns the new normal session.</summary>
    private static async Task<(SessaoDto Sessao, string Cookie)> EntrarComoDonoAsync(HttpClient client, Criada criada)
    {
        var (status, temporaria, _) = await LoginAsync(client, criada.Email, criada.Credencial);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.True(temporaria!.DeveTrocarSenha);
        using var troca = Post("/sessao/trocar-senha", new { senhaAtual = criada.Credencial, novaSenha = NovaSenha }, temporaria.AccessToken);
        using var response = await client.SendAsync(troca);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return ((await response.Content.ReadFromJsonAsync<SessaoDto>(Web))!, RefreshCookie(response)!);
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

    /// <summary>Counts inside the organization's own context (RLS applies to the application credential).</summary>
    private async Task<long> CountAsync(Guid organizacao, string table)
    {
        await using var source = NpgsqlDataSource.Create(db.AppConnection);
        await using var tx = await new TenantDatabase(source).BeginAsync(new Flow4Tech.Kernel.OrganizationContext(organizacao, Guid.Empty));
        await using var command = new NpgsqlCommand($"SELECT count(*) FROM {table}", tx.Connection, tx.Transaction);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private async Task<List<string>> AuditAsync(Guid organizacao, string action)
    {
        await using var source = NpgsqlDataSource.Create(db.AppConnection);
        await using var tx = await new TenantDatabase(source).BeginAsync(new Flow4Tech.Kernel.OrganizationContext(organizacao, Guid.Empty));
        await using var command = new NpgsqlCommand("SELECT depois::text FROM auditoria_registros WHERE acao = @a ORDER BY sequencia", tx.Connection, tx.Transaction);
        command.Parameters.AddWithValue("a", action);
        var rows = new List<string>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            rows.Add(reader.GetString(0));
        }

        return rows;
    }

    [Fact]
    public async Task A_created_organization_lets_the_owner_sign_in_and_forces_the_change_of_the_temporary_credential()
    {
        var criada = await CriarAsync();
        Assert.False(string.IsNullOrEmpty(criada.Credencial));
        using var client = db.Api.CreateClient();

        var (status, temporaria, _) = await LoginAsync(client, criada.Email, criada.Credencial);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.True(temporaria!.DeveTrocarSenha);
        Assert.Equal(HttpStatusCode.Forbidden, await GetAsync(client, "/unidades", temporaria.AccessToken)); // nothing but the password change

        var (normal, _) = await EntrarComoDonoAsync(client, criada);
        Assert.False(normal.DeveTrocarSenha);
        Assert.NotNull(normal.UnidadeAtivaId); // the owner is linked to the first unit
        Assert.Equal(HttpStatusCode.OK, await GetAsync(client, "/unidades", normal.AccessToken));
        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(client, criada.Email, criada.Credencial)).Status); // the temporary credential died with the change
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(client, criada.Email, NovaSenha)).Status);
    }

    [Fact]
    public async Task Repeating_the_creation_with_the_same_key_makes_nothing_new_and_shows_no_credential()
    {
        var chave = "repetida-" + Guid.NewGuid().ToString("N")[..8];
        var primeira = await CriarAsync(chave);
        var (exit, output) = await RunAsync("criar-organizacao", "--operador", Operador, "--chave", chave, "--nome", "Bar " + chave, "--unidade", "Centro", "--dono-email", primeira.Email, "--dono-nome", "Dona do Bar");

        Assert.Equal(0, exit);
        Assert.Contains(primeira.Organizacao.ToString("D"), output, StringComparison.Ordinal);
        Assert.DoesNotContain("credencial-temporaria", output, StringComparison.Ordinal);
        Assert.Equal(1, await CountAsync(primeira.Organizacao, "organizacoes"));
        Assert.Equal(1, await CountAsync(primeira.Organizacao, "unidades"));
        Assert.Equal(1, await CountAsync(primeira.Organizacao, "contas"));
        Assert.Equal(1, await CountAsync(primeira.Organizacao, "usuario_unidades"));
        Assert.Single(await AuditAsync(primeira.Organizacao, "operacao:criar-organizacao"));
        Assert.Equal(["1"], await QueryAsync(db.OperatorConnection, "SELECT count(*) FROM operacao_organizacoes WHERE chave = @k", ("k", chave)));
    }

    [Fact]
    public async Task Two_simultaneous_creations_with_the_same_key_make_one_organization_and_one_credential()
    {
        var chave = "simultanea-" + Guid.NewGuid().ToString("N")[..8];
        string[] Args(string email) => ["criar-organizacao", "--operador", Operador, "--chave", chave, "--nome", "Bar", "--unidade", "Centro", "--dono-email", email, "--dono-nome", "Dona"];

        var results = await Task.WhenAll(RunAsync(Args("a@bar.test")), RunAsync(Args("a@bar.test")));

        Assert.All(results, r => Assert.Equal(0, r.Exit));
        Assert.Single(results, r => r.Output.Contains("credencial-temporaria", StringComparison.Ordinal));
        var organizacao = Guid.Parse(OrganizacaoRegex().Match(results[0].Output).Groups[1].Value);
        Assert.Equal(1, await CountAsync(organizacao, "unidades"));
        Assert.Equal(1, await CountAsync(organizacao, "contas"));
    }

    [Fact]
    public async Task A_revoked_session_is_refused_on_the_next_call_and_its_refresh_dies_with_it()
    {
        var criada = await CriarAsync();
        using var client = db.Api.CreateClient();
        var (sessao, cookie) = await EntrarComoDonoAsync(client, criada);
        var dono = (await QueryAsync(db.OwnerConnection, "SELECT id FROM contas WHERE organizacao_id = @o", ("o", criada.Organizacao))).Single();
        var outra = await EntrarComoDonoAsync(client, await CriarAsync()); // another organization: must stay signed in
        Assert.Equal(HttpStatusCode.OK, await GetAsync(client, "/unidades", sessao.AccessToken));

        var (exit, output) = await RunAsync("revogar-sessoes", "--operador", Operador, "--organizacao", criada.Organizacao.ToString("D"), "--conta", dono);

        Assert.Equal(0, exit);
        Assert.Contains("sessoes revogadas: 1", output, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Unauthorized, await GetAsync(client, "/unidades", sessao.AccessToken));
        using var refresh = Post("/refresh", cookie: cookie);
        using var refreshed = await client.SendAsync(refresh);
        Assert.Equal(HttpStatusCode.Unauthorized, refreshed.StatusCode);
        Assert.Equal(HttpStatusCode.OK, await GetAsync(client, "/unidades", outra.Sessao.AccessToken));
        var audit = Assert.Single(await AuditAsync(criada.Organizacao, "sessao:revogar-por-operador"));
        Assert.Contains(Operador, audit, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Revoking_a_whole_organization_ends_every_live_session_of_it_only()
    {
        var a = await CriarAsync();
        var b = await CriarAsync();
        using var client = db.Api.CreateClient();
        var (sa, _) = await EntrarComoDonoAsync(client, a);
        var (sb, _) = await EntrarComoDonoAsync(client, b);

        var (exit, _) = await RunAsync("revogar-sessoes", "--operador", Operador, "--organizacao", a.Organizacao.ToString("D"));

        Assert.Equal(0, exit);
        Assert.Equal(HttpStatusCode.Unauthorized, await GetAsync(client, "/unidades", sa.AccessToken));
        Assert.Equal(HttpStatusCode.OK, await GetAsync(client, "/unidades", sb.AccessToken));
    }

    [Fact]
    public async Task Revoking_everyone_needs_the_explicit_confirmation_and_then_ends_every_session()
    {
        var a = await CriarAsync();
        using var client = db.Api.CreateClient();
        var (sessao, _) = await EntrarComoDonoAsync(client, a);

        var (semConfirmacao, output) = await RunAsync("revogar-sessoes", "--operador", Operador, "--todas");
        Assert.Equal(2, semConfirmacao);
        Assert.Contains(ConsoleDeOperacao.ConfirmacaoDeTodas, output, StringComparison.Ordinal);
        Assert.Equal(2, (await RunAsync("revogar-sessoes", "--operador", Operador, "--todas", "--confirmo", "sim")).Exit);
        Assert.Equal(HttpStatusCode.OK, await GetAsync(client, "/unidades", sessao.AccessToken)); // nothing happened yet

        var (confirmado, _) = await RunAsync("revogar-sessoes", "--operador", Operador, "--todas", "--confirmo", ConsoleDeOperacao.ConfirmacaoDeTodas);
        Assert.Equal(0, confirmado);
        Assert.Equal(HttpStatusCode.Unauthorized, await GetAsync(client, "/unidades", sessao.AccessToken));
    }

    [Fact]
    public async Task A_suspended_organization_is_refused_on_every_request_login_and_refresh_loses_nothing_and_comes_back_on_reactivation()
    {
        var criada = await CriarAsync();
        using var client = db.Api.CreateClient();
        var (sessao, cookie) = await EntrarComoDonoAsync(client, criada);
        var vizinha = await EntrarComoDonoAsync(client, await CriarAsync());
        var contasAntes = await CountAsync(criada.Organizacao, "contas");
        Assert.Equal(HttpStatusCode.OK, await GetAsync(client, "/unidades", sessao.AccessToken));

        var (exit, _) = await RunAsync("suspender-organizacao", "--operador", Operador, "--organizacao", criada.Organizacao.ToString("D"), "--motivo", "falta de pagamento");

        Assert.Equal(0, exit);
        Assert.Equal(HttpStatusCode.Unauthorized, await GetAsync(client, "/unidades", sessao.AccessToken)); // every request
        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(client, criada.Email, NovaSenha)).Status); // login, right password
        using (var refresh = Post("/refresh", cookie: cookie))
        {
            using var refreshed = await client.SendAsync(refresh);
            Assert.Equal(HttpStatusCode.Unauthorized, refreshed.StatusCode); // refresh
        }

        Assert.Equal(HttpStatusCode.OK, await GetAsync(client, "/unidades", vizinha.Sessao.AccessToken)); // other organizations are not touched
        Assert.Equal(contasAntes, await CountAsync(criada.Organizacao, "contas")); // no data lost
        Assert.Equal(["1"], await QueryAsync(db.OwnerConnection, "SELECT count(*) FROM organizacoes WHERE id = @o AND suspensa_em IS NOT NULL AND suspensao_motivo = 'falta de pagamento'", ("o", criada.Organizacao)));
        Assert.Contains("ja estava suspensa", (await RunAsync("suspender-organizacao", "--operador", Operador, "--organizacao", criada.Organizacao.ToString("D"), "--motivo", "de novo")).Output, StringComparison.Ordinal);

        Assert.Equal(0, (await RunAsync("reativar-organizacao", "--operador", Operador, "--organizacao", criada.Organizacao.ToString("D"))).Exit);

        Assert.Equal(HttpStatusCode.OK, await GetAsync(client, "/unidades", sessao.AccessToken)); // the same token works again
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(client, criada.Email, NovaSenha)).Status);
        using var refreshAgain = Post("/refresh", cookie: cookie);
        using var back = await client.SendAsync(refreshAgain);
        Assert.Equal(HttpStatusCode.OK, back.StatusCode);
        Assert.Contains(Operador, Assert.Single(await AuditAsync(criada.Organizacao, "operacao:suspender-organizacao")), StringComparison.Ordinal);
        Assert.Contains(Operador, Assert.Single(await AuditAsync(criada.Organizacao, "operacao:reativar-organizacao")), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Every_command_requires_the_operator_and_refuses_bad_arguments_without_writing_anything()
    {
        var antes = await QueryAsync(db.OperatorConnection, "SELECT count(*) FROM operacao_organizacoes");

        Assert.Equal(2, (await RunAsync("criar-organizacao", "--chave", "sem-operador", "--nome", "X", "--unidade", "U", "--dono-email", "x@x.test", "--dono-nome", "X")).Exit);
        Assert.Equal(2, (await RunAsync("criar-organizacao", "--operador", "x", "--chave", "operador-curto", "--nome", "X", "--unidade", "U", "--dono-email", "x@x.test", "--dono-nome", "X")).Exit);
        Assert.Equal(2, (await RunAsync("criar-organizacao", "--operador", Operador, "--chave", "ab", "--nome", "X", "--unidade", "U", "--dono-email", "x@x.test", "--dono-nome", "X")).Exit);
        Assert.Equal(2, (await RunAsync("criar-organizacao", "--operador", Operador, "--chave", "sem-email", "--nome", "X", "--unidade", "U", "--dono-nome", "X")).Exit);
        Assert.Equal(2, (await RunAsync("explodir", "--operador", Operador)).Exit);
        Assert.Equal(2, (await RunAsync("suspender-organizacao", "--operador", Operador, "--organizacao", "nao-e-id", "--motivo", "m")).Exit);
        Assert.Equal(2, (await RunAsync("suspender-organizacao", "--operador", Operador, "--organizacao", Guid.NewGuid().ToString("D"))).Exit);
        Assert.Equal(1, (await RunAsync("suspender-organizacao", "--operador", Operador, "--organizacao", Guid.NewGuid().ToString("D"), "--motivo", "m")).Exit); // unknown organization
        Assert.Equal(1, (await RunAsync("reativar-organizacao", "--operador", Operador, "--organizacao", Guid.NewGuid().ToString("D"))).Exit);
        Assert.Equal(antes, await QueryAsync(db.OperatorConnection, "SELECT count(*) FROM operacao_organizacoes"));
    }

    [Fact]
    public async Task The_temporary_credential_is_shown_once_and_appears_in_no_log_audit_record_or_table()
    {
        using var logs = new CapturedLogs();
        await using var console = new ApiFactory(db.OperatorConnection, logs);
        using var output = new StringWriter();
        var email = $"dono-{Guid.NewGuid():N}@bar.test";
        var exit = await ConsoleDeOperacao.RunAsync(console.Services, ["criar-organizacao", "--operador", Operador, "--chave", "sem-vazar-" + Guid.NewGuid().ToString("N")[..8], "--nome", "Bar", "--unidade", "Centro", "--dono-email", email, "--dono-nome", "Dona"], output, true, CancellationToken.None);
        Assert.Equal(0, exit);
        var credencial = CredencialRegex().Match(output.ToString()).Groups[1].Value;
        Assert.True(credencial.Length > 6);

        Assert.DoesNotContain(credencial, string.Join('\n', logs.Lines), StringComparison.Ordinal);
        foreach (var table in new[] { "auditoria_registros", "contas", "credenciais", "outbox_eventos", "sessoes", "organizacoes", "unidades" })
        {
            var dump = await QueryAsync(db.OwnerConnection, $"SELECT row_to_json(t)::text FROM {table} t");
            Assert.DoesNotContain(credencial, string.Join('\n', dump), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task The_application_credential_gains_no_privilege_and_the_console_credential_is_restricted()
    {
        var criada = await CriarAsync();
        await using var source = NpgsqlDataSource.Create(db.AppConnection);
        await using var tx = await new TenantDatabase(source).BeginAsync(new Flow4Tech.Kernel.OrganizationContext(criada.Organizacao, Guid.Empty));

        async Task<string> SqlStateAsync(string sql)
        {
            await using var savepoint = new NpgsqlCommand("SAVEPOINT s", tx.Connection, tx.Transaction);
            await savepoint.ExecuteNonQueryAsync();
            try
            {
                await using var command = new NpgsqlCommand(sql, tx.Connection, tx.Transaction);
                await command.ExecuteNonQueryAsync();
                return "ok";
            }
            catch (PostgresException ex)
            {
                await using var rollback = new NpgsqlCommand("ROLLBACK TO SAVEPOINT s", tx.Connection, tx.Transaction);
                await rollback.ExecuteNonQueryAsync();
                return ex.SqlState;
            }
        }

        Assert.Equal("42501", await SqlStateAsync("UPDATE organizacoes SET suspensa_em = now(), suspensao_motivo = 'x'"));
        Assert.Equal("42501", await SqlStateAsync("SELECT * FROM operacao_organizacoes"));
        Assert.Equal("42501", await SqlStateAsync("INSERT INTO operacao_organizacoes (organizacao_id, chave) VALUES (gen_random_uuid(), 'invasora')"));
        Assert.Equal("ok", await SqlStateAsync("UPDATE organizacoes SET nome = nome")); // what it always did
        Assert.Empty(await AppRole.FindProblemsAsync(db.OperatorConnection));
        Assert.Empty(await AppRole.FindProblemsAsync(db.AppConnection));
        Assert.Equal(["False", "True", "False", "False"], await QueryAsync(
            db.OwnerConnection,
            """
            SELECT has_column_privilege('flow4tech_app', 'public.organizacoes', 'suspensa_em', 'UPDATE')
            UNION ALL SELECT has_column_privilege('flow4tech_operador', 'public.organizacoes', 'suspensa_em', 'UPDATE')
            UNION ALL SELECT has_table_privilege('flow4tech_operador', 'public.organizacoes', 'TRUNCATE')
            UNION ALL SELECT has_table_privilege('flow4tech_app', 'public.operacao_organizacoes', 'SELECT')
            """));
    }

    [Fact]
    public async Task The_command_line_of_the_real_process_uses_its_own_credential_and_takes_effect_on_the_running_api()
    {
        var criada = await CriarAsync();
        using var client = db.Api.CreateClient();
        var (sessao, _) = await EntrarComoDonoAsync(client, criada);
        Assert.Equal(HttpStatusCode.OK, await GetAsync(client, "/unidades", sessao.AccessToken));

        var (semCredencial, outputSem) = await RunProcessAsync(null, "suspender-organizacao", "--operador", Operador, "--organizacao", criada.Organizacao.ToString("D"), "--motivo", "teste");
        Assert.Equal(2, semCredencial);
        Assert.Contains("OPERATOR_DATABASE_URL", outputSem, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, await GetAsync(client, "/unidades", sessao.AccessToken));

        var (exit, output) = await RunProcessAsync(db.OperatorUrl, "suspender-organizacao", "--operador", Operador, "--organizacao", criada.Organizacao.ToString("D"), "--motivo", "teste");
        Assert.True(exit == 0, output);
        Assert.Equal(HttpStatusCode.Unauthorized, await GetAsync(client, "/unidades", sessao.AccessToken)); // another process, no cache: the very next call

        // The application credential in the console's variable is not enough (it has no update on the suspension).
        var (comAplicacao, _) = await RunProcessAsync(db.AppUrl, "reativar-organizacao", "--operador", Operador, "--organizacao", criada.Organizacao.ToString("D"));
        Assert.Equal(1, comAplicacao);
        Assert.Equal(HttpStatusCode.Unauthorized, await GetAsync(client, "/unidades", sessao.AccessToken));
    }

    private static async Task<(int Exit, string Output)> RunOnAsync(ApiFactory host, bool interactive, params string[] args)
    {
        using var output = new StringWriter();
        var exit = await ConsoleDeOperacao.RunAsync(host.Services, args, output, interactive, CancellationToken.None);
        return (exit, output.ToString());
    }

    private static string[] CriarArgs(string chave, string email) => ["criar-organizacao", "--operador", Operador, "--chave", chave, "--nome", "Bar " + chave, "--unidade", "Centro", "--dono-email", email, "--dono-nome", "Dona"];

    private async Task ReservarSoAChaveAsync(string chave, Guid id) =>
        await QueryAsync(db.OperatorConnection, "INSERT INTO operacao_organizacoes (organizacao_id, chave) VALUES (@i, @k) RETURNING 1", ("i", id), ("k", chave));

    [Fact]
    public async Task Revoking_everyone_skips_a_reserved_id_that_has_no_organization_and_still_reaches_the_others()
    {
        await ReservarSoAChaveAsync("orfa-" + Guid.NewGuid().ToString("N")[..8], Guid.NewGuid());
        var criada = await CriarAsync();
        using var client = db.Api.CreateClient();
        var (sessao, _) = await EntrarComoDonoAsync(client, criada);

        var (exit, output) = await RunAsync("revogar-sessoes", "--operador", Operador, "--todas", "--confirmo", ConsoleDeOperacao.ConfirmacaoDeTodas);

        Assert.True(exit == 0, output);
        Assert.Equal(HttpStatusCode.Unauthorized, await GetAsync(client, "/unidades", sessao.AccessToken));
    }

    [Fact]
    public async Task Revoking_everyone_goes_on_after_an_organization_fails_and_names_it_with_exit_1()
    {
        var ruim = await CriarAsync();
        var boa = await CriarAsync();
        using var client = db.Api.CreateClient();
        var (sessaoBoa, _) = await EntrarComoDonoAsync(client, boa);
        await using var host = new ApiFactory(db.OperatorConnection, null, services =>
        {
            var real = services.First(d => d.ServiceType == typeof(IAuditLog));
            services.Replace(ServiceDescriptor.Singleton<IAuditLog>(p => new FalhaDeAuditoria((IAuditLog)ActivatorUtilities.CreateInstance(p, real.ImplementationType!), ruim.Organizacao)));
        });

        var (exit, output) = await RunOnAsync(host, true, "revogar-sessoes", "--operador", Operador, "--todas", "--confirmo", ConsoleDeOperacao.ConfirmacaoDeTodas);

        Assert.Equal(1, exit);
        Assert.Contains(ruim.Organizacao.ToString("D"), output, StringComparison.Ordinal);
        Assert.DoesNotContain(boa.Organizacao.ToString("D"), output, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Unauthorized, await GetAsync(client, "/unidades", sessaoBoa.AccessToken)); // the others were done
    }

    private sealed class FalhaDeAuditoria(IAuditLog inner, Guid organizacaoRuim) : IAuditLog
    {
        public Task RecordAsync(OrganizationContext organization, AuditEntry entry, CancellationToken cancellationToken = default) =>
            entry.Action == "sessao:revogar-por-operador" && organization.OrganizationId == organizacaoRuim ? throw new InvalidOperationException("audit store unavailable") : inner.RecordAsync(organization, entry, cancellationToken);

        public Task RecordDetachedAsync(OrganizationContext organization, AuditEntry entry, CancellationToken cancellationToken = default) => inner.RecordDetachedAsync(organization, entry, cancellationToken);
    }

    private sealed class FalhaAoVincular(IOrganizacoesDaPlataforma inner) : IOrganizacoesDaPlataforma
    {
        private int _falhas = 1;

        public Task<bool> CriarSeAusenteAsync(Guid organizacaoId, string nome, CancellationToken cancellationToken) => inner.CriarSeAusenteAsync(organizacaoId, nome, cancellationToken);

        public Task<Guid> GarantirUnidadeAsync(Guid organizacaoId, string nome, CancellationToken cancellationToken) => inner.GarantirUnidadeAsync(organizacaoId, nome, cancellationToken);

        public Task VincularAsync(Guid organizacaoId, Guid contaId, Guid unidadeId, CancellationToken cancellationToken) =>
            _falhas-- > 0 ? throw new InvalidOperationException("interrupted before the link") : inner.VincularAsync(organizacaoId, contaId, unidadeId, cancellationToken);

        public Task ReporVinculoDoDonoUnicoAsync(Guid organizacaoId, Guid unidadeId, CancellationToken cancellationToken) => inner.ReporVinculoDoDonoUnicoAsync(organizacaoId, unidadeId, cancellationToken);

        public Task<CadastroDaOrganizacao> ObterCadastroAsync(Guid organizacaoId, CancellationToken cancellationToken) => inner.ObterCadastroAsync(organizacaoId, cancellationToken);

        public Task<EstadoDaOrganizacao?> ObterAsync(Guid organizacaoId, CancellationToken cancellationToken) => inner.ObterAsync(organizacaoId, cancellationToken);

        public Task<bool> SuspenderAsync(Guid organizacaoId, string motivo, DateTimeOffset agora, CancellationToken cancellationToken) => inner.SuspenderAsync(organizacaoId, motivo, agora, cancellationToken);

        public Task<bool> ReativarAsync(Guid organizacaoId, CancellationToken cancellationToken) => inner.ReativarAsync(organizacaoId, cancellationToken);
    }

    private async Task AssertPrimeiroLoginFuncionaAsync(string email, string credencial)
    {
        using var client = db.Api.CreateClient();
        var (status, temporaria, _) = await LoginAsync(client, email, credencial);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.True(temporaria!.DeveTrocarSenha);
        using var troca = Post("/sessao/trocar-senha", new { senhaAtual = credencial, novaSenha = NovaSenha }, temporaria.AccessToken);
        using var response = await client.SendAsync(troca);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var normal = (await response.Content.ReadFromJsonAsync<SessaoDto>(Web))!;
        Assert.NotNull(normal.UnidadeAtivaId); // linked to the unit
        Assert.Equal(HttpStatusCode.OK, await GetAsync(client, "/unidades", normal.AccessToken));
    }

    [Fact]
    public async Task A_creation_interrupted_after_the_reservation_is_continued_by_repeating_it()
    {
        var chave = "int-reserva-" + Guid.NewGuid().ToString("N")[..8];
        var id = Guid.NewGuid();
        await ReservarSoAChaveAsync(chave, id);
        var email = $"dono-{Guid.NewGuid():N}@bar.test";

        var (exit, output) = await RunAsync(CriarArgs(chave, email));

        Assert.Equal(0, exit);
        Assert.Contains(id.ToString("D"), output, StringComparison.Ordinal);
        await AssertPrimeiroLoginFuncionaAsync(email, CredencialRegex().Match(output).Groups[1].Value);
    }

    [Fact]
    public async Task A_creation_interrupted_after_the_organization_is_continued_by_repeating_it()
    {
        var chave = "int-org-" + Guid.NewGuid().ToString("N")[..8];
        var id = Guid.NewGuid();
        await ReservarSoAChaveAsync(chave, id);
        await using (var source = NpgsqlDataSource.Create(db.AppConnection))
        await using (var tx = await new TenantDatabase(source).BeginAsync(new OrganizationContext(id, Guid.Empty)))
        {
            foreach (var sql in new[] { $"INSERT INTO organizacoes (id, nome) VALUES (@o, 'Bar {chave}')", "INSERT INTO unidades (id, organizacao_id, nome) VALUES (gen_random_uuid(), @o, 'Centro')" })
            {
                await using var command = new NpgsqlCommand(sql, tx.Connection, tx.Transaction);
                command.Parameters.AddWithValue("o", id);
                await command.ExecuteNonQueryAsync();
            }

            await tx.CommitAsync();
        }

        var email = $"dono-{Guid.NewGuid():N}@bar.test";
        var (exit, output) = await RunAsync(CriarArgs(chave, email));

        Assert.Equal(0, exit);
        Assert.Equal(1, await CountAsync(id, "unidades")); // the unit that was there is reused
        await AssertPrimeiroLoginFuncionaAsync(email, CredencialRegex().Match(output).Groups[1].Value);
    }

    [Fact]
    public async Task The_owner_and_the_link_are_one_unit_of_work_so_a_failure_before_the_link_leaves_no_owner_and_the_repeat_works()
    {
        var chave = "int-dono-" + Guid.NewGuid().ToString("N")[..8];
        var email = $"dono-{Guid.NewGuid():N}@bar.test";
        await using (var host = new ApiFactory(db.OperatorConnection, null, services =>
        {
            services.Replace(ServiceDescriptor.Singleton<IOrganizacoesDaPlataforma>(new FalhaAoVincular(new PostgresOrganizacoesDaPlataforma())));
        }))
        {
            var (exit, output) = await RunOnAsync(host, true, CriarArgs(chave, email));
            Assert.Equal(1, exit);
            Assert.DoesNotContain("credencial-temporaria", output, StringComparison.Ordinal);
        }

        var org = Guid.Parse((await QueryAsync(db.OperatorConnection, "SELECT organizacao_id FROM operacao_organizacoes WHERE chave = @k", ("k", chave))).Single());
        Assert.Equal(0, await CountAsync(org, "contas")); // rolled back with the failed link

        var (repeat, repeatOutput) = await RunAsync(CriarArgs(chave, email));

        Assert.Equal(0, repeat);
        await AssertPrimeiroLoginFuncionaAsync(email, CredencialRegex().Match(repeatOutput).Groups[1].Value);
    }

    [Fact]
    public async Task Repeating_the_creation_repairs_a_missing_owner_link_and_the_lost_credential_is_re_issued_once()
    {
        var criada = await CriarAsync();
        await using (var source = NpgsqlDataSource.Create(db.AppConnection))
        await using (var tx = await new TenantDatabase(source).BeginAsync(new OrganizationContext(criada.Organizacao, Guid.Empty)))
        {
            await using var command = new NpgsqlCommand("DELETE FROM usuario_unidades", tx.Connection, tx.Transaction);
            await command.ExecuteNonQueryAsync();
            await tx.CommitAsync();
        }

        var chave = (await QueryAsync(db.OperatorConnection, "SELECT chave FROM operacao_organizacoes WHERE organizacao_id = @o", ("o", criada.Organizacao))).Single();
        var (exit, output) = await RunAsync(CriarArgs(chave, criada.Email));
        Assert.Equal(0, exit);
        Assert.DoesNotContain("credencial-temporaria", output, StringComparison.Ordinal);
        Assert.Equal(1, await CountAsync(criada.Organizacao, "usuario_unidades")); // repaired

        var dono = (await QueryAsync(db.OwnerConnection, "SELECT id FROM contas WHERE organizacao_id = @o", ("o", criada.Organizacao))).Single();
        var (reexit, reoutput) = await RunAsync("reemitir-credencial", "--operador", Operador, "--organizacao", criada.Organizacao.ToString("D"), "--conta", dono);
        Assert.Equal(0, reexit);
        var nova = CredencialRegex().Match(reoutput).Groups[1].Value;
        Assert.NotEqual(criada.Credencial, nova);
        using var client = db.Api.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(client, criada.Email, criada.Credencial)).Status); // the earlier one died
        await AssertPrimeiroLoginFuncionaAsync(criada.Email, nova);
        Assert.Contains(Operador, Assert.Single(await AuditAsync(criada.Organizacao, "conta:reemitir-credencial")), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Re_issuing_a_credential_is_refused_for_every_account_that_is_not_a_never_signed_in_temporary_one()
    {
        var jaTrocou = await CriarAsync();
        var jaEntrou = await CriarAsync();
        using var client = db.Api.CreateClient();
        await EntrarComoDonoAsync(client, jaTrocou); // changed the credential: in use
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(client, jaEntrou.Email, jaEntrou.Credencial)).Status); // signed in with the temporary one: has a session
        async Task<string> DonoAsync(Criada c) => (await QueryAsync(db.OwnerConnection, "SELECT id FROM contas WHERE organizacao_id = @o", ("o", c.Organizacao))).Single();

        foreach (var c in new[] { jaTrocou, jaEntrou })
        {
            var (exit, output) = await RunAsync("reemitir-credencial", "--operador", Operador, "--organizacao", c.Organizacao.ToString("D"), "--conta", await DonoAsync(c));
            Assert.Equal(1, exit);
            Assert.DoesNotContain("credencial-temporaria", output, StringComparison.Ordinal);
        }

        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(client, jaTrocou.Email, NovaSenha)).Status); // untouched
        Assert.Equal(1, (await RunAsync("reemitir-credencial", "--operador", Operador, "--organizacao", jaTrocou.Organizacao.ToString("D"), "--conta", Guid.NewGuid().ToString("D"))).Exit);
        Assert.Equal(2, (await RunAsync("reemitir-credencial", "--operador", Operador, "--organizacao", jaTrocou.Organizacao.ToString("D"))).Exit);
    }

    [Fact]
    public async Task The_commands_that_show_a_credential_refuse_a_standard_output_that_is_not_a_terminal_unless_told_otherwise()
    {
        var chave = "pipe-" + Guid.NewGuid().ToString("N")[..8];
        var antes = await QueryAsync(db.OperatorConnection, "SELECT count(*) FROM operacao_organizacoes");

        var (recusado, output) = await RunOnAsync(db.Console, false, CriarArgs(chave, $"dono-{Guid.NewGuid():N}@bar.test"));
        Assert.Equal(2, recusado);
        Assert.Contains("not a terminal", output, StringComparison.Ordinal);
        Assert.Equal(antes, await QueryAsync(db.OperatorConnection, "SELECT count(*) FROM operacao_organizacoes")); // nothing written
        Assert.Equal(2, (await RunOnAsync(db.Console, false, "reemitir-credencial", "--operador", Operador, "--organizacao", Guid.NewGuid().ToString("D"), "--conta", Guid.NewGuid().ToString("D"))).Exit);

        var (permitido, _) = await RunOnAsync(db.Console, false, [.. CriarArgs(chave, $"dono-{Guid.NewGuid():N}@bar.test"), "--" + ConsoleDeOperacao.FlagSaidaRedirecionada]);
        Assert.Equal(0, permitido);
    }

    [Fact]
    public async Task A_restored_database_that_lost_the_console_role_membership_gets_it_back_from_the_migrator_and_the_console_works()
    {
        var criada = await CriarAsync();
        var id = criada.Organizacao.ToString("D");
        // What a restore does: pg_dump carries the GRANTs on tables but NOT role memberships, and the journal already says 0270 is applied.
        await using (var owner = NpgsqlDataSource.Create(db.OwnerConnection))
        await using (var revoke = owner.CreateCommand("REVOKE flow4tech_app FROM flow4tech_operador"))
        {
            await revoke.ExecuteNonQueryAsync();
        }

        var (broken, _) = await RunAsync("reativar-organizacao", "--operador", Operador, "--organizacao", id);
        Assert.Equal(1, broken); // the console fails during the incident: this is the state the fix prevents from lasting

        using var output = new StringWriter();
        var code = await MigratorHost.RunAsync(name => db.MigratorEnvironment.GetValueOrDefault(name), output, CancellationToken.None);
        Assert.True(code == 0, output.ToString());

        var (fixedExit, text) = await RunAsync("reativar-organizacao", "--operador", Operador, "--organizacao", id);
        Assert.True(fixedExit == 0, text);
    }

    [Fact]
    public async Task Repeating_a_key_with_other_values_says_which_argument_differs_keeps_the_stored_values_and_writes_nothing()
    {
        var chave = "divergente-" + Guid.NewGuid().ToString("N")[..8];
        var email = $"dono-{Guid.NewGuid():N}@bar.test";
        var primeira = await RunAsync(CriarArgs(chave, email));
        Assert.Equal(0, primeira.Exit);
        var org = Guid.Parse(OrganizacaoRegex().Match(primeira.Output).Groups[1].Value);
        var auditoriasAntes = await AuditAsync(org, "operacao:criar-organizacao");

        var (diferenteEmail, saidaEmail) = await RunAsync(CriarArgs(chave, "outro-" + email));
        var (diferenteNome, saidaNome) = await RunAsync(["criar-organizacao", "--operador", Operador, "--chave", chave, "--nome", "Outro nome", "--unidade", "Centro", "--dono-email", email, "--dono-nome", "Dona"]);
        var (diferenteUnidade, saidaUnidade) = await RunAsync(["criar-organizacao", "--operador", Operador, "--chave", chave, "--nome", "Bar " + chave, "--unidade", "Outra unidade", "--dono-email", email, "--dono-nome", "Dona"]);

        Assert.All(new[] { diferenteEmail, diferenteNome, diferenteUnidade }, exit => Assert.NotEqual(0, exit));
        Assert.Contains("--dono-email", saidaEmail, StringComparison.Ordinal);
        Assert.Contains("--nome", saidaNome, StringComparison.Ordinal);
        Assert.Contains("--unidade", saidaUnidade, StringComparison.Ordinal);
        Assert.Contains("kept", saidaNome, StringComparison.Ordinal);
        Assert.Equal(1, await CountAsync(org, "contas"));
        Assert.Equal(1, await CountAsync(org, "unidades"));
        Assert.Equal(auditoriasAntes, await AuditAsync(org, "operacao:criar-organizacao"));
        Assert.Equal(["Bar " + chave], await QueryAsync(db.OwnerConnection, "SELECT nome FROM organizacoes WHERE id = @o", ("o", org)));
        Assert.Equal(0, (await RunAsync(CriarArgs(chave, email))).Exit); // the same values are still a harmless repeat
    }

    private static async Task<(int Exit, string Output)> RunProcessAsync(Uri? operatorUrl, params string[] args)
    {
        var dll = typeof(Program).Assembly.Location;
        var start = new ProcessStartInfo("dotnet") { WorkingDirectory = Path.GetDirectoryName(dll)!, RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add(dll);
        start.ArgumentList.Add("operar");
        foreach (var arg in args)
        {
            start.ArgumentList.Add(arg);
        }

        start.Environment["ASPNETCORE_ENVIRONMENT"] = "Testing";
        start.Environment["Flow4Tech__Tokens__AppKey"] = "chave-de-teste-nao-usar-em-producao-0123456789";
        start.Environment.Remove("DATABASE_URL");
        start.Environment.Remove("OPERATOR_DATABASE_URL");
        if (operatorUrl is not null)
        {
            start.Environment["OPERATOR_DATABASE_URL"] = operatorUrl.OriginalString;
        }

        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        return (process.ExitCode, await stdout + await stderr);
    }

    private sealed class CapturedLogs : ILoggerProvider
    {
        public List<string> Lines { get; } = [];

        public ILogger CreateLogger(string categoryName) => new Logger(this);

        public void Dispose()
        {
        }

        private sealed class Logger(CapturedLogs owner) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                ArgumentNullException.ThrowIfNull(formatter);
                lock (owner.Lines)
                {
                    owner.Lines.Add(formatter(state, exception) + " " + state + " " + exception);
                }
            }
        }
    }
}

internal sealed class ApiFactory(string connectionString, ILoggerProvider? logs = null, Action<IServiceCollection>? services = null) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureLogging(logging =>
        {
            if (logs is not null)
            {
                logging.AddProvider(logs);
            }
        });
        if (services is not null)
        {
            builder.ConfigureTestServices(services);
        }

        builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = connectionString,
                ["Flow4Tech:Tokens:AppKey"] = "chave-de-teste-nao-usar-em-producao-0123456789",
                ["Flow4Tech:Identidade:TempoMinimoDeLoginMs"] = "0",
                ["Flow4Tech:Outbox:IntervaloSegundos"] = "0",
            }));
    }
}

/// <summary>One migrated PostgreSQL for the class: the migrator provisions both logins (application and console), then two hosts open it, one per credential.</summary>
public sealed class ConsoleDeOperacaoDatabase : IAsyncLifetime, IDisposable
{
    private readonly PostgreSqlContainer _postgres = PostgresDeTeste.Builder().Build();
    private ApiFactory? _api;
    private ApiFactory? _console;

    public string OwnerConnection { get; private set; } = "";

    public Dictionary<string, string?> MigratorEnvironment { get; private set; } = [];

    public string AppConnection { get; private set; } = "";

    public string OperatorConnection { get; private set; } = "";

    public Uri AppUrl { get; private set; } = null!;

    public Uri OperatorUrl { get; private set; } = null!;

    internal ApiFactory Api => _api!;

    internal ApiFactory Console => _console!;

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        var owner = new NpgsqlConnectionStringBuilder(_postgres.GetConnectionString());
        OwnerConnection = owner.ConnectionString;
        var app = new NpgsqlConnectionStringBuilder(OwnerConnection) { Username = "flow4tech_app", Password = "app-secret-for-test" };
        var op = new NpgsqlConnectionStringBuilder(OwnerConnection) { Username = "flow4tech_operador", Password = "operador-secret-for-test" };
        AppConnection = app.ConnectionString;
        OperatorConnection = op.ConnectionString;
        AppUrl = new Uri($"postgres://{app.Username}:{app.Password}@{app.Host}:{app.Port}/{app.Database}");
        OperatorUrl = new Uri($"postgres://{op.Username}:{op.Password}@{op.Host}:{op.Port}/{op.Database}");
        using var output = new StringWriter();
        var env = new Dictionary<string, string?>
        {
            ["MIGRATION_DATABASE_URL"] = $"postgres://{owner.Username}:{Uri.EscapeDataString(owner.Password!)}@{owner.Host}:{owner.Port}/{owner.Database}",
            ["APP_DB_PASSWORD"] = app.Password,
            ["OPERATOR_DB_PASSWORD"] = op.Password,
            ["ConnectionStrings__Default"] = AppConnection,
            ["MIGRATIONS_DIR"] = SessoesEndpointsTests.MigrationsDirectory(),
        };
        MigratorEnvironment = env;
        Assert.True(await MigratorHost.RunAsync(name => env.GetValueOrDefault(name), output, CancellationToken.None) == 0, output.ToString());
        _api = new ApiFactory(AppConnection);
        _console = new ApiFactory(OperatorConnection);
    }

    public Task DisposeAsync() => _postgres.DisposeAsync().AsTask();

    public void Dispose()
    {
        _api?.Dispose();
        _console?.Dispose();
    }
}
