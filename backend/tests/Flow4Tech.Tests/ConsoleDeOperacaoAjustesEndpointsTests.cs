using System.Diagnostics;
using System.Net;
using Flow4Tech.Api;
using Flow4Tech.Identidade.Application;
using Flow4Tech.Kernel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Flow4Tech.Tests;

/// <summary>F4-0267: the six adjustments of the operator console and of the credentials, in the same fixture (a real PostgreSQL, the console's own credential) as the rest of the class.</summary>
public sealed partial class ConsoleDeOperacaoEndpointsTests
{
    private async Task<string> DonoDeAsync(Criada c) =>
        (await QueryAsync(db.OwnerConnection, "SELECT id FROM contas WHERE organizacao_id = @o ORDER BY criada_em LIMIT 1", ("o", c.Organizacao))).Single();

    /// <summary>A second, operational account in the organization, inserted as the database owner (the product route needs an owner who already changed the credential; the console does not care how it got there).</summary>
    private async Task<Guid> CriarContaOperacionalAsync(Criada c)
    {
        var id = Guid.NewGuid();
        await QueryAsync(
            db.OwnerConnection,
            "INSERT INTO contas (id, organizacao_id, tipo, nome, usuario, criada_em) VALUES (@i, @o, 'operacional', 'Pessoa', 'op' || substr(replace(@i::text, '-', ''), 1, 12), now()) RETURNING 1",
            ("i", id),
            ("o", c.Organizacao));
        return id;
    }

    private async Task<string> EstadoDaContaAsync(Guid conta) =>
        (await QueryAsync(db.OwnerConnection, "SELECT ativa::text FROM contas WHERE id = @c", ("c", conta))).Single();

    // ---- 5. the usage line lists every command -------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_usage_line_lists_every_command_the_dispatcher_knows_and_the_runbook_documents_each_one()
    {
        var (exit, output) = await RunAsync("explodir", "--operador", Operador);
        Assert.Equal(2, exit);
        var usage = output.Split('\n').Single(l => l.StartsWith("usage:", StringComparison.Ordinal));
        Assert.NotEmpty(ConsoleDeOperacao.Comandos);
        var runbook = await File.ReadAllTextAsync(Path.Combine(Path.GetDirectoryName(SessoesEndpointsTests.MigrationsDirectory())!, "..", "docs", "runbooks", "console-de-operacao.md"));
        foreach (var command in ConsoleDeOperacao.Comandos)
        {
            Assert.Contains(command, usage, StringComparison.Ordinal);
            Assert.Contains($"`{command}`", runbook, StringComparison.Ordinal);
            // the list and the dispatcher agree: a listed command is never answered as unknown
            var (code, text) = await RunAsync(command, "--operador", Operador);
            Assert.Equal(2, code);
            Assert.DoesNotContain("unknown command", text, StringComparison.Ordinal);
        }

        Assert.Contains("reemitir-credencial", usage, StringComparison.Ordinal);
    }

    // ---- 4. revoking the sessions of an account that does not exist fails ------------------------------------------------------------------------------------

    [Fact]
    public async Task Revoking_the_sessions_of_an_account_that_does_not_exist_in_the_organization_fails_but_an_account_without_sessions_is_a_success()
    {
        var uma = await CriarAsync();
        var outra = await CriarAsync();

        var (inexistente, textoInexistente) = await RunAsync("revogar-sessoes", "--operador", Operador, "--organizacao", uma.Organizacao.ToString("D"), "--conta", Guid.NewGuid().ToString("D"));
        var (deOutraOrganizacao, _) = await RunAsync("revogar-sessoes", "--operador", Operador, "--organizacao", uma.Organizacao.ToString("D"), "--conta", await DonoDeAsync(outra));
        Assert.Empty(await AuditAsync(uma.Organizacao, "sessao:revogar-por-operador")); // the failures left no trace
        var (semSessao, textoSemSessao) = await RunAsync("revogar-sessoes", "--operador", Operador, "--organizacao", uma.Organizacao.ToString("D"), "--conta", await DonoDeAsync(uma));

        Assert.Equal(1, inexistente);
        Assert.Contains("account not found", textoInexistente, StringComparison.Ordinal);
        Assert.DoesNotContain("sessoes revogadas", textoInexistente, StringComparison.Ordinal);
        Assert.Equal(1, deOutraOrganizacao);
        Assert.Equal(0, semSessao);
        Assert.Contains("sessoes revogadas: 0 em 1", textoSemSessao, StringComparison.Ordinal);
        Assert.Single(await AuditAsync(uma.Organizacao, "sessao:revogar-por-operador"));
        Assert.Empty(await AuditAsync(outra.Organizacao, "sessao:revogar-por-operador"));
    }

    // ---- 3. deactivating an account ----------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Deactivating_an_owner_ends_the_sessions_audits_the_operator_and_the_reason_and_says_it_cannot_be_undone_while_another_owner_remains()
    {
        var criada = await CriarAsync();
        using var client = db.Api.CreateClient();
        var (sessao, cookie) = await EntrarComoDonoAsync(client, criada);
        var dono = Guid.Parse(await DonoDeAsync(criada));
        var outroDono = Guid.NewGuid(); // a second active owner (an account with e-mail), so the first may leave
        await QueryAsync(db.OwnerConnection, "INSERT INTO contas (id, organizacao_id, tipo, nome, email, dono, criada_em) VALUES (@i, @o, 'email', 'Outro dono', @e, true, now()) RETURNING 1", ("i", outroDono), ("o", criada.Organizacao), ("e", $"outro-{outroDono:N}@bar.test"));
        Assert.Equal(HttpStatusCode.OK, await GetAsync(client, "/unidades", sessao.AccessToken));

        var (exit, output) = await RunAsync("desativar-conta", "--operador", Operador, "--organizacao", criada.Organizacao.ToString("D"), "--conta", dono.ToString("D"), "--motivo", "pessoa desligada do bar");

        Assert.True(exit == 0, output);
        Assert.Contains("conta desativada", output, StringComparison.Ordinal);
        Assert.Contains("nao ha como desfazer", output, StringComparison.Ordinal);
        Assert.Equal("false", await EstadoDaContaAsync(dono));
        Assert.Equal("true", await EstadoDaContaAsync(outroDono));
        Assert.Equal(HttpStatusCode.Unauthorized, await GetAsync(client, "/unidades", sessao.AccessToken)); // the very next call
        using (var refresh = Post("/refresh", cookie: cookie))
        using (var renewed = await client.SendAsync(refresh))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, renewed.StatusCode);
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(client, criada.Email, NovaSenha)).Status);
        var registro = Assert.Single(await AuditAsync(criada.Organizacao, "conta:desativar-por-operador"));
        Assert.Contains(Operador, registro, StringComparison.Ordinal);
        Assert.Contains("pessoa desligada do bar", registro, StringComparison.Ordinal);
        Assert.Contains("\"ativa\"", registro, StringComparison.Ordinal);
        Assert.Single(await AuditAsync(criada.Organizacao, "sessao:revogar-por-operador"));
    }

    [Fact]
    public async Task Deactivating_an_account_revokes_the_pending_invitations_it_created_and_its_recovery_tokens_in_the_same_unit_and_says_what_it_does_not_undo()
    {
        var criada = await CriarAsync();
        var dono = Guid.Parse(await DonoDeAsync(criada));
        var intrusa = await CriarContaOperacionalAsync(criada);
        async Task<Guid> ConviteAsync(Guid criador, string estado)
        {
            var id = Guid.NewGuid();
            await QueryAsync(
                db.OwnerConnection,
                $"INSERT INTO convites (id, organizacao_id, email, nome, token_hash, criado_por, criado_em, expira_em, revogado_em) VALUES (@i, @o, @e, 'Convidado', decode(md5(@i::text) || md5(@e), 'hex'), @c, now() - interval '1 hour', now() + interval '1 day', {(estado == "revogado" ? "now()" : "NULL")}) RETURNING 1",
                ("i", id),
                ("o", criada.Organizacao),
                ("e", $"conv-{id:N}@bar.test"),
                ("c", criador));
            return id;
        }

        var pendente1 = await ConviteAsync(intrusa, "pendente");
        var pendente2 = await ConviteAsync(intrusa, "pendente");
        var jaRevogado = await ConviteAsync(intrusa, "revogado");
        var deOutra = await ConviteAsync(dono, "pendente");
        var recuperacao = Guid.NewGuid();
        await QueryAsync(
            db.OwnerConnection,
            "INSERT INTO recuperacoes (id, organizacao_id, conta_id, token_hash, criado_em, expira_em) VALUES (@i, @o, @c, decode(md5(@i::text) || md5('r'), 'hex'), now(), now() + interval '1 hour') RETURNING 1",
            ("i", recuperacao),
            ("o", criada.Organizacao),
            ("c", intrusa));
        Task<string> RevogadoEmAsync(Guid convite) => QueryAsync(db.OwnerConnection, "SELECT (revogado_em IS NOT NULL)::text FROM convites WHERE id = @i", ("i", convite)).ContinueWith(t => t.Result.Single(), TaskScheduler.Default);

        var (exit, output) = await RunAsync("desativar-conta", "--operador", Operador, "--organizacao", criada.Organizacao.ToString("D"), "--conta", intrusa.ToString("D"), "--motivo", "intruso");

        Assert.True(exit == 0, output);
        Assert.Contains("revogados: 2", output, StringComparison.Ordinal);
        Assert.Contains("NAO desfaz", output, StringComparison.Ordinal);
        Assert.Equal("true", await RevogadoEmAsync(pendente1));
        Assert.Equal("true", await RevogadoEmAsync(pendente2));
        Assert.Equal("true", await RevogadoEmAsync(jaRevogado));
        Assert.Equal("false", await RevogadoEmAsync(deOutra)); // an invitation of another account is not touched
        Assert.Equal("true", (await QueryAsync(db.OwnerConnection, "SELECT (usado_em IS NOT NULL)::text FROM recuperacoes WHERE id = @i", ("i", recuperacao))).Single());
        Assert.Contains("\"convitesRevogados\": 2", Assert.Single(await AuditAsync(criada.Organizacao, "conta:desativar-por-operador")), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Deactivating_the_last_active_owner_is_refused_and_writes_nothing()
    {
        var criada = await CriarAsync();
        var dono = Guid.Parse(await DonoDeAsync(criada));

        var (exit, output) = await RunAsync("desativar-conta", "--operador", Operador, "--organizacao", criada.Organizacao.ToString("D"), "--conta", dono.ToString("D"), "--motivo", "teste");

        Assert.Equal(1, exit);
        Assert.Contains("last active owner", output, StringComparison.Ordinal);
        Assert.Equal("true", await EstadoDaContaAsync(dono));
        var recusa = Assert.Single(await AuditAsync(criada.Organizacao, "conta:desativar-por-operador")); // the refusal is audited, as the product path does
        Assert.Contains("UltimoDono", recusa, StringComparison.Ordinal);
        Assert.Contains(Operador, recusa, StringComparison.Ordinal);
        Assert.Equal("negado", (await QueryAsync(db.OwnerConnection, "SELECT resultado FROM auditoria_registros WHERE organizacao_id = @o AND acao = 'conta:desativar-por-operador'", ("o", criada.Organizacao))).Single());
        Assert.Empty(await AuditAsync(criada.Organizacao, "sessao:revogar-por-operador"));
    }

    [Fact]
    public async Task Deactivating_an_account_answers_clearly_for_an_unknown_one_one_of_another_organization_and_one_already_inactive()
    {
        var criada = await CriarAsync();
        var outra = await CriarAsync();
        var contaDaOutra = Guid.Parse(await DonoDeAsync(outra));
        var comum = await CriarContaOperacionalAsync(criada);
        string[] Args(Guid org, Guid conta) => ["desativar-conta", "--operador", Operador, "--organizacao", org.ToString("D"), "--conta", conta.ToString("D"), "--motivo", "teste"];

        var (primeira, textoPrimeira) = await RunAsync(Args(criada.Organizacao, comum));
        var (repetida, textoRepetida) = await RunAsync(Args(criada.Organizacao, comum));
        var (desconhecida, textoDesconhecida) = await RunAsync(Args(criada.Organizacao, Guid.NewGuid()));
        var (deOutra, textoDeOutra) = await RunAsync(Args(criada.Organizacao, contaDaOutra));
        var (orgDesconhecida, textoOrg) = await RunAsync(Args(Guid.NewGuid(), comum));

        Assert.Equal(0, primeira);
        Assert.Contains("conta desativada", textoPrimeira, StringComparison.Ordinal);
        Assert.Equal(0, repetida); // a repeat is harmless, like every command that finds the wanted state
        Assert.Contains("ja estava inativa", textoRepetida, StringComparison.Ordinal);
        Assert.Equal(1, desconhecida);
        Assert.Contains("account not found", textoDesconhecida, StringComparison.Ordinal);
        Assert.Equal(1, deOutra);
        Assert.Contains("account not found", textoDeOutra, StringComparison.Ordinal);
        Assert.Equal("true", await EstadoDaContaAsync(contaDaOutra)); // the other organization is untouched
        Assert.Equal(1, orgDesconhecida);
        Assert.Contains("organization not found", textoOrg, StringComparison.Ordinal);
        Assert.Single(await AuditAsync(criada.Organizacao, "conta:desativar-por-operador")); // only the first run left a record
    }

    [Fact]
    public async Task Deactivating_an_account_needs_the_operator_the_organization_the_account_and_a_reason()
    {
        var criada = await CriarAsync();
        var comum = await CriarContaOperacionalAsync(criada);
        var org = criada.Organizacao.ToString("D");

        Assert.Equal(2, (await RunAsync("desativar-conta", "--organizacao", org, "--conta", comum.ToString("D"), "--motivo", "m")).Exit);
        Assert.Equal(2, (await RunAsync("desativar-conta", "--operador", Operador, "--conta", comum.ToString("D"), "--motivo", "m")).Exit);
        Assert.Equal(2, (await RunAsync("desativar-conta", "--operador", Operador, "--organizacao", org, "--motivo", "m")).Exit);
        Assert.Equal(2, (await RunAsync("desativar-conta", "--operador", Operador, "--organizacao", org, "--conta", comum.ToString("D"))).Exit);
        Assert.Equal(2, (await RunAsync("desativar-conta", "--operador", Operador, "--organizacao", org, "--conta", comum.ToString("D"), "--motivo", new string('x', 501))).Exit);
        Assert.Equal("true", await EstadoDaContaAsync(comum));
    }

    // ---- 2. verifying the audit chain ------------------------------------------------------------------------------------------------------------------

    private async Task<string> AdulterarAsync(Guid organizacao, long sequencia)
    {
        var original = (await QueryAsync(db.OwnerConnection, "SELECT depois::text FROM auditoria_registros WHERE organizacao_id = @o AND sequencia = @s", ("o", organizacao), ("s", sequencia))).Single();
        await QueryAsync(db.OwnerConnection, "UPDATE auditoria_registros SET depois = '{\"conteudo\":\"valor-que-nao-deve-aparecer\"}'::jsonb WHERE organizacao_id = @o AND sequencia = @s RETURNING 1", ("o", organizacao), ("s", sequencia));
        return original;
    }

    private async Task RestaurarAsync(Guid organizacao, long sequencia, string original) =>
        await QueryAsync(db.OwnerConnection, "UPDATE auditoria_registros SET depois = @d::jsonb WHERE organizacao_id = @o AND sequencia = @s RETURNING 1", ("o", organizacao), ("s", sequencia), ("d", original));

    private async Task<string> EventosDeViolacaoAsync(Guid organizacao) =>
        (await QueryAsync(db.OwnerConnection, "SELECT count(*) FROM outbox_eventos WHERE organizacao_id = @o AND tipo = 'auditoria.integridade-violada'", ("o", organizacao))).Single();

    [Fact]
    public async Task Verifying_the_audit_chain_of_one_organization_prints_a_short_result_and_exits_nonzero_on_a_violation_without_showing_audit_content()
    {
        var criada = await CriarAsync();
        var outra = await CriarAsync();
        var org = criada.Organizacao.ToString("D");

        var (valida, textoValido) = await RunAsync("verificar-auditoria", "--operador", Operador, "--organizacao", org);
        Assert.True(valida == 0, textoValido);
        Assert.Contains($"{org}: ok", textoValido, StringComparison.Ordinal);
        Assert.DoesNotContain(outra.Organizacao.ToString("D"), textoValido, StringComparison.Ordinal);

        var original = await AdulterarAsync(criada.Organizacao, 1);
        try
        {
            var (violada, texto) = await RunAsync("verificar-auditoria", "--operador", Operador, "--organizacao", org);
            Assert.Equal(1, violada);
            Assert.Contains($"{org}: VIOLATION", texto, StringComparison.Ordinal);
            Assert.Contains("Altered", texto, StringComparison.Ordinal);
            Assert.Contains("sequence 1", texto, StringComparison.Ordinal);
            Assert.DoesNotContain("valor-que-nao-deve-aparecer", texto, StringComparison.Ordinal);
            Assert.DoesNotContain("conteudo", texto, StringComparison.Ordinal);

            // the verifier's own state follows the existing rules: one outbox event for the violation, none for a repeat of the same one
            Assert.Equal("1", await EventosDeViolacaoAsync(criada.Organizacao));
            Assert.Equal(1, (await RunAsync("verificar-auditoria", "--operador", Operador, "--organizacao", org)).Exit);
            Assert.Equal("1", await EventosDeViolacaoAsync(criada.Organizacao));
        }
        finally
        {
            await RestaurarAsync(criada.Organizacao, 1, original);
        }

        Assert.Equal(0, (await RunAsync("verificar-auditoria", "--operador", Operador, "--organizacao", org)).Exit);
    }

    [Fact]
    public async Task Verifying_every_organization_reports_each_one_names_the_broken_one_and_goes_on_to_the_others()
    {
        var quebrada = await CriarAsync();
        var boa = await CriarAsync();
        var (antes, textoAntes) = await RunAsync("verificar-auditoria", "--operador", Operador, "--todas");
        Assert.True(antes == 0, textoAntes);

        var original = await AdulterarAsync(quebrada.Organizacao, 1);
        try
        {
            var (exit, texto) = await RunAsync("verificar-auditoria", "--operador", Operador, "--todas");

            Assert.Equal(1, exit);
            Assert.Contains($"{quebrada.Organizacao:D}: VIOLATION", texto, StringComparison.Ordinal);
            Assert.Contains($"{boa.Organizacao:D}: ok", texto, StringComparison.Ordinal);
            Assert.DoesNotContain("valor-que-nao-deve-aparecer", texto, StringComparison.Ordinal);
        }
        finally
        {
            await RestaurarAsync(quebrada.Organizacao, 1, original);
        }
    }

    private sealed class VerificadorFalso(Func<Guid, ResumoDaVerificacao> resposta) : IVerificadorDeAuditoria
    {
        public Task<ResumoDaVerificacao> VerificarAsync(OrganizationContext organizacao, CancellationToken cancellationToken) => Task.FromResult(resposta(organizacao.OrganizationId));
    }

    private ApiFactory ConsoleComVerificador(IVerificadorDeAuditoria falso) =>
        new(db.OperatorConnection, null, services => services.Replace(ServiceDescriptor.Singleton(falso)));

    [Fact]
    public async Task A_violation_count_that_reached_the_verifier_limit_is_printed_as_a_lower_bound()
    {
        var criada = await CriarAsync();
        await using var host = ConsoleComVerificador(new VerificadorFalso(_ => new ResumoDaVerificacao(false, 500, 100, 7, "Altered", true)));

        var (exit, texto) = await RunOnAsync(host, true, "verificar-auditoria", "--operador", Operador, "--organizacao", criada.Organizacao.ToString("D"));

        Assert.Equal(1, exit);
        Assert.Contains("100 or more violation(s)", texto, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Verifying_every_organization_exits_nonzero_when_one_fails_with_an_unexpected_error_and_still_checks_the_others()
    {
        var quebrada = await CriarAsync();
        var boa = await CriarAsync();
        await using var host = ConsoleComVerificador(new VerificadorFalso(id => id == quebrada.Organizacao ? throw new TimeoutException("o armazenamento nao respondeu") : new ResumoDaVerificacao(true, 3, 0, null, null)));

        var (exit, texto) = await RunOnAsync(host, true, "verificar-auditoria", "--operador", Operador, "--todas");

        Assert.Equal(1, exit);
        Assert.Contains($"{quebrada.Organizacao:D}: FAILED", texto, StringComparison.Ordinal);
        Assert.Contains($"{boa.Organizacao:D}: ok", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("armazenamento", texto, StringComparison.Ordinal); // the message of the error is not echoed
    }

    [Fact]
    public async Task Verifying_the_audit_chain_needs_one_target_and_an_existing_organization()
    {
        Assert.Equal(2, (await RunAsync("verificar-auditoria", "--operador", Operador)).Exit);
        Assert.Equal(2, (await RunAsync("verificar-auditoria", "--operador", Operador, "--organizacao", "nao-e-id")).Exit);
        Assert.Equal(2, (await RunAsync("verificar-auditoria", "--operador", Operador, "--organizacao", Guid.NewGuid().ToString("D"), "--todas")).Exit);
        var (exit, texto) = await RunAsync("verificar-auditoria", "--operador", Operador, "--organizacao", Guid.NewGuid().ToString("D"));
        Assert.Equal(1, exit);
        Assert.Contains("organization not found", texto, StringComparison.Ordinal);
    }

    // ---- 6. the signing key is required at startup ---------------------------------------------------------------------------------------------------

    private static async Task<(int Exit, string Output)> RunHostAsync(IReadOnlyDictionary<string, string?> environment, params string[] args)
    {
        var dll = typeof(Program).Assembly.Location;
        var start = new ProcessStartInfo("dotnet") { WorkingDirectory = Path.GetDirectoryName(dll)!, RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add(dll);
        foreach (var arg in args)
        {
            start.ArgumentList.Add(arg);
        }

        start.Environment.Remove("DATABASE_URL");
        start.Environment.Remove("OPERATOR_DATABASE_URL");
        start.Environment.Remove("Flow4Tech__Tokens__AppKey");
        foreach (var (name, value) in environment)
        {
            if (value is null)
            {
                start.Environment.Remove(name);
            }
            else
            {
                start.Environment[name] = value;
            }
        }

        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        try
        {
            await process.WaitForExitAsync(limit.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            Assert.Fail("the host did not stop: it kept running without a valid signing key");
        }

        return (process.ExitCode, await stdout + await stderr);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("chave-curta-demais-123")]
    public async Task A_missing_or_short_signing_key_stops_the_host_at_startup_with_a_clear_message_and_never_shows_the_key(string? chave)
    {
        var (exit, output) = await RunHostAsync(new Dictionary<string, string?> { ["ASPNETCORE_ENVIRONMENT"] = "Production", ["Flow4Tech__Tokens__AppKey"] = chave });

        Assert.Equal(2, exit);
        Assert.Contains("Flow4Tech:Tokens:AppKey", output, StringComparison.Ordinal);
        Assert.DoesNotContain("   at ", output, StringComparison.Ordinal); // a message, not a stack trace
        Assert.DoesNotContain("Unhandled exception", output, StringComparison.Ordinal);
        if (!string.IsNullOrEmpty(chave))
        {
            Assert.DoesNotContain(chave, output, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task A_short_previous_key_also_stops_the_host_and_is_not_shown()
    {
        var (exit, output) = await RunHostAsync(new Dictionary<string, string?> { ["ASPNETCORE_ENVIRONMENT"] = "Production", ["Flow4Tech__Tokens__AppKey"] = "chave-de-teste-nao-usar-em-producao-0123456789", ["Flow4Tech__Tokens__AppKeyPrevious"] = "anterior-curta" });

        Assert.Equal(2, exit);
        Assert.Contains("AppKeyPrevious", output, StringComparison.Ordinal);
        Assert.DoesNotContain("anterior-curta", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_short_control_key_also_stops_the_host_and_is_not_shown()
    {
        var (exit, output) = await RunHostAsync(new Dictionary<string, string?> { ["ASPNETCORE_ENVIRONMENT"] = "Production", ["Flow4Tech__Tokens__AppKey"] = "chave-de-teste-nao-usar-em-producao-0123456789", ["Flow4Tech__Tokens__ControlKey"] = "controle-curta" });

        Assert.Equal(2, exit);
        Assert.Contains("ControlKey", output, StringComparison.Ordinal);
        Assert.DoesNotContain("controle-curta", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_operator_console_does_not_need_the_signing_key_to_run()
    {
        var (exit, output) = await RunHostAsync(
            new Dictionary<string, string?> { ["ASPNETCORE_ENVIRONMENT"] = "Production", ["OPERATOR_DATABASE_URL"] = db.OperatorUrl.OriginalString },
            "operar",
            "reativar-organizacao",
            "--operador",
            Operador,
            "--organizacao",
            Guid.NewGuid().ToString("D"));

        Assert.Equal(1, exit);
        Assert.Contains("organization not found", output, StringComparison.Ordinal);
    }
}
