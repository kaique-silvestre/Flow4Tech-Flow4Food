using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Flow4Tech.Api;
using Flow4Tech.Identidade.Application;
using Flow4Tech.Plataforma.Application;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0281 and F4-0282 against real PostgreSQL through the real routes: the Operation panel (queues created by the test), every emergency button (the affected session is refused on the next call, CONFIRMAR and
/// reason, only the super admin), the global switch, the cockpit numbers against what the test seeded, and the platform credential reading aggregates only.
/// </summary>
public sealed partial class PlataformaOperacaoEndpointsTests(PlataformaDatabase db) : IClassFixture<PlataformaDatabase>
{
    private const string Operador = "ana.operadora";
    private const string NovaSenha = "senha-longa-do-super-2026";
    private const string IpPermitido = "203.0.113.7";
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    private static readonly SemaphoreSlim Trava = new(1, 1);
    private static (string Email, string Token)? _super;

    private sealed record CriadaDto(Guid OrganizacaoId, Guid? UnidadeId, Guid? DonoId, string? CredencialTemporaria);

    private sealed record SessaoDto(string Token);

    private sealed record AppSessaoDto(string AccessToken);

    private sealed record FilaDto(Guid OrganizacaoId, string Nome, int Pendentes, int Falhas, DateTimeOffset? MaisAntigaEm);

    private sealed record RotinaDto(string Chave, string Situacao, string Detalhe);

    private sealed record ViolacaoDto(Guid OrganizacaoId);

    private sealed record AuditoriaDto(string Situacao, List<ViolacaoDto> Violacoes);

    private sealed record ChaveDto(bool Desligada, string? Motivo);

    private sealed record PainelDto(int Pendentes, int Falhas, string SituacaoDaFila, List<FilaDto> Filas, List<RotinaDto> Rotinas, AuditoriaDto Auditoria, ChaveDto Impersonacao);

    private sealed record EmergenciaDto(int Organizacoes, int Sessoes, int Falhas, List<string>? Roteiro);

    private sealed record DiaDto(DateOnly Dia, int Comandas);

    private sealed record AtencaoDto(Guid OrganizacaoId, string Nivel, string Motivo);

    private sealed record UsoDto(Guid OrganizacaoId, string Nome, string Situacao, int Unidades, int Usuarios, int ComandasHoje, int ComandasNoPeriodo);

    private sealed record VisaoDto(int Ativas, int? EmTeste, int ComandasHoje, List<DiaDto> Serie, List<AtencaoDto> Atencao, List<UsoDto> Uso, int Total);

    [GeneratedRegex(@"^credencial-temporaria: (\S+)$", RegexOptions.Multiline)]
    private static partial Regex CredencialRegex();

    private static string NovoEmail(string prefixo) => $"{prefixo}-{Guid.NewGuid():N}@flow4.test";

    private static HttpRequestMessage Pedido(HttpMethod metodo, string caminho, string? token, object? corpo = null)
    {
        var request = new HttpRequestMessage(metodo, new Uri(caminho, UriKind.Relative));
        if (corpo is not null)
        {
            request.Content = JsonContent.Create(corpo);
        }

        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        request.Headers.Add("X-F4T-Csrf", "1");
        request.Headers.Add(IpDoTeste.Header, IpPermitido);
        return request;
    }

    private async Task<HttpResponseMessage> EnviarAsync(HttpMethod metodo, string caminho, string? token, object? corpo = null)
    {
        using var client = db.Api.CreateClient();
        using var request = Pedido(metodo, caminho, token, corpo);
        return await client.SendAsync(request);
    }

    private static async Task<T> LerAsync<T>(HttpResponseMessage resposta) => (await resposta.Content.ReadFromJsonAsync<T>(Web))!;

    private async Task<(string Email, string Token)> SuperAsync()
    {
        await Trava.WaitAsync();
        try
        {
            if (_super is { } pronto)
            {
                return pronto;
            }

            var email = NovoEmail("super");
            using var output = new StringWriter();
            Assert.Equal(0, await ConsoleDeOperacao.RunAsync(db.Console.Services, ["criar-super-admin", "--operador", Operador, "--nome", "Super Admin", "--email", email], output, true, CancellationToken.None));
            var credencial = CredencialRegex().Match(output.ToString()).Groups[1].Value;
            using var client = db.Api.CreateClient();
            using var login = Pedido(HttpMethod.Post, "/control/login", null, new { email, senha = credencial });
            using var temporaria = await client.SendAsync(login);
            var sessao = await LerAsync<SessaoDto>(temporaria);
            using var troca = Pedido(HttpMethod.Post, "/control/trocar-senha", sessao.Token, new { senhaAtual = credencial, novaSenha = NovaSenha });
            using var nova = await client.SendAsync(troca);
            Assert.Equal(HttpStatusCode.OK, nova.StatusCode);
            _super = (email, (await LerAsync<SessaoDto>(nova)).Token);
            return _super.Value;
        }
        finally
        {
            Trava.Release();
        }
    }

    private async Task<(Guid Id, string Token)> AdministradorAsync(string perfil, IReadOnlyCollection<Guid>? escopo = null)
    {
        await SuperAsync();
        var id = Guid.NewGuid();
        var email = NovoEmail(perfil);
        var senha = "senha-do-" + perfil + "-2026";
        var hash = await db.Api.Services.GetRequiredService<IPasswordHasher>().HashAsync(senha);
        await ExecutarAsync(
            "INSERT INTO plataforma_administradores (id, nome, email, perfil, super_admin, ativo, senha_hash, deve_trocar_senha, versao_credencial, criado_em, escopo_restrito) VALUES (@id, 'Pessoa', @e, @p, false, true, @h, false, 1, now(), @r)",
            ("id", id), ("e", email), ("p", perfil), ("h", hash), ("r", escopo is not null));
        foreach (var org in escopo ?? [])
        {
            await ExecutarAsync("INSERT INTO plataforma_escopo_organizacoes (administrador_id, organizacao_id, atribuida_em) VALUES (@a, @o, now())", ("a", id), ("o", org));
        }

        using var client = db.Api.CreateClient();
        using var login = Pedido(HttpMethod.Post, "/control/login", null, new { email, senha });
        using var resposta = await client.SendAsync(login);
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        return (id, (await LerAsync<SessaoDto>(resposta)).Token);
    }

    private async Task<(CriadaDto Criada, string Dono, string Nome)> OrganizacaoAsync(string superToken)
    {
        var email = NovoEmail("dono");
        var nome = "Bar " + Guid.NewGuid().ToString("N")[..8];
        using var r = await EnviarAsync(HttpMethod.Post, "/control/api/organizacoes", superToken, new { chave = "chave-" + Guid.NewGuid().ToString("N")[..14], nome, primeiraUnidade = "Centro", donoEmail = email, donoNome = "Dona" });
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        var criada = await LerAsync<CriadaDto>(r);
        return (criada, await TokenDoDonoAsync(email, criada.CredencialTemporaria!), nome);
    }

    private async Task<string> TokenDoDonoAsync(string email, string credencial)
    {
        using var client = db.Api.CreateClient();
        using var login = new HttpRequestMessage(HttpMethod.Post, new Uri("/login", UriKind.Relative)) { Content = JsonContent.Create(new { email, senha = credencial }) };
        login.Headers.Add("X-F4T-Csrf", "1");
        using var temporaria = await client.SendAsync(login);
        Assert.Equal(HttpStatusCode.OK, temporaria.StatusCode);
        var token = (await LerAsync<AppSessaoDto>(temporaria)).AccessToken;
        using var troca = new HttpRequestMessage(HttpMethod.Post, new Uri("/sessao/trocar-senha", UriKind.Relative)) { Content = JsonContent.Create(new { senhaAtual = credencial, novaSenha = "senha-longa-do-dono-2026" }) };
        troca.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        troca.Headers.Add("X-F4T-Csrf", "1");
        using var normal = await client.SendAsync(troca);
        Assert.Equal(HttpStatusCode.OK, normal.StatusCode);
        return (await LerAsync<AppSessaoDto>(normal)).AccessToken;
    }

    private async Task<HttpStatusCode> AppAsync(string token)
    {
        using var client = db.Api.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("/unidades", UriKind.Relative));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var resposta = await client.SendAsync(request);
        return resposta.StatusCode;
    }

    private async Task<HttpStatusCode> ControlAsync(string token)
    {
        using var resposta = await EnviarAsync(HttpMethod.Get, "/control/eu", token);
        return resposta.StatusCode;
    }

    private async Task ExecutarAsync(string sql, params (string Nome, object Valor)[] args)
    {
        await using var source = NpgsqlDataSource.Create(db.OwnerConnection);
        await using var command = source.CreateCommand(sql);
        foreach (var (nome, valor) in args)
        {
            command.Parameters.AddWithValue(nome, valor);
        }

        await command.ExecuteNonQueryAsync();
    }

    private async Task<List<string>> ConsultarAsync(string sql, params (string Nome, object Valor)[] args)
    {
        await using var source = NpgsqlDataSource.Create(db.OwnerConnection);
        await using var command = source.CreateCommand(sql);
        foreach (var (nome, valor) in args)
        {
            command.Parameters.AddWithValue(nome, valor);
        }

        var linhas = new List<string>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            linhas.Add(Convert.ToString(reader.GetValue(0), System.Globalization.CultureInfo.InvariantCulture)!);
        }

        return linhas;
    }

    /// <summary>Runs SQL as the owner inside the organization's own context (the outbox trigger demands it).</summary>
    private async Task NaOrganizacaoAsync(Guid org, string sql, params (string Nome, object Valor)[] args)
    {
        await using var source = NpgsqlDataSource.Create(db.OwnerConnection);
        await using var connection = await source.OpenConnectionAsync();
        await using var tx = await connection.BeginTransactionAsync();
        await using (var contexto = new NpgsqlCommand("SELECT set_config('app.organizacao_id', @o, true)", connection, tx))
        {
            contexto.Parameters.AddWithValue("o", org.ToString());
            await contexto.ExecuteNonQueryAsync();
        }

        await using var command = new NpgsqlCommand(sql, connection, tx);
        foreach (var (nome, valor) in args)
        {
            command.Parameters.AddWithValue(nome, valor);
        }

        await command.ExecuteNonQueryAsync();
        await tx.CommitAsync();
    }

    private Task SemearComandasAsync(Guid org, string intervaloAtras, int quantas, int inicio) =>
        NaOrganizacaoAsync(
            org,
            $"""
            INSERT INTO comandas (id, organizacao_id, unidade_id, dia_operacional, numero, identificacao, garcom_id, aberta_em, taxa_servico_percentual)
            SELECT gen_random_uuid(), @o, (SELECT id FROM unidades WHERE organizacao_id = @o LIMIT 1), current_date - interval '{intervaloAtras}', @i + g, 'C' || g,
                   (SELECT id FROM contas WHERE organizacao_id = @o AND dono LIMIT 1), now() - interval '{intervaloAtras}', 10
              FROM generate_series(1, @q) g
            """,
            ("o", org), ("q", quantas), ("i", inicio));

    private static object Corpo(string? motivo = "Suspeita de vazamento", string? confirmacao = "CONFIRMAR") => new { motivo, confirmacao };

    private static string Rota(string fim) => "/control/api/operacao/emergencia/" + fim;

    // ---- panel ----

    [Fact]
    public async Task The_panel_shows_the_pending_and_the_failed_event_the_test_made_and_names_the_situation_in_words()
    {
        var (_, token) = await SuperAsync();
        var (org, _, nome) = await OrganizacaoAsync(token);
        await NaOrganizacaoAsync(
            org.OrganizacaoId,
            "INSERT INTO outbox_eventos (id, organizacao_id, tipo, payload, ocorrido_em) VALUES (gen_random_uuid(), @o, 'teste.pendente', '{}', now() - interval '10 minutes')",
            ("o", org.OrganizacaoId));
        await NaOrganizacaoAsync(
            org.OrganizacaoId,
            "INSERT INTO outbox_eventos (id, organizacao_id, tipo, payload, ocorrido_em, falhou_em, tentativas, ultimo_erro) VALUES (gen_random_uuid(), @o, 'teste.falha', '{}', now() - interval '1 hour', now(), 5, 'erro com dado do cliente')",
            ("o", org.OrganizacaoId));

        using var resposta = await EnviarAsync(HttpMethod.Get, "/control/api/operacao/painel", token);

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        var corpo = await resposta.Content.ReadAsStringAsync();
        Assert.DoesNotContain("erro com dado do cliente", corpo, StringComparison.Ordinal);
        var painel = JsonSerializer.Deserialize<PainelDto>(corpo, Web)!;
        var fila = Assert.Single(painel.Filas, f => f.OrganizacaoId == org.OrganizacaoId);
        Assert.Equal(nome, fila.Nome);
        // The creation of the organization already queued events of its own: the panel must agree with the table, and count the one this test added.
        Assert.Equal(int.Parse((await ConsultarAsync("SELECT count(*) FROM outbox_eventos WHERE organizacao_id = @o AND processado_em IS NULL AND falhou_em IS NULL", ("o", org.OrganizacaoId))).Single(), System.Globalization.CultureInfo.InvariantCulture), fila.Pendentes);
        Assert.True(fila.Pendentes >= 1);
        Assert.Equal(1, fila.Falhas);
        Assert.Equal("com-falhas", painel.SituacaoDaFila);
        Assert.Contains(painel.Rotinas, r => r.Chave == "entrega-de-eventos" && r.Situacao == "com-falhas");
        Assert.Contains(painel.Rotinas, r => r.Chave == "verificacao-da-auditoria");
    }

    [Fact]
    public async Task R9_Emergencia_The_panel_needs_the_queue_permission_and_the_emergency_zone_is_only_the_super_admin()
    {
        var (_, superToken) = await SuperAsync();
        var (_, operacoes) = await AdministradorAsync("operacoes");
        var (_, leitura) = await AdministradorAsync("leitura");
        var (org, _, _) = await OrganizacaoAsync(superToken);

        using var painelDoOperacoes = await EnviarAsync(HttpMethod.Get, "/control/api/operacao/painel", operacoes);
        using var painelDaLeitura = await EnviarAsync(HttpMethod.Get, "/control/api/operacao/painel", leitura);
        using var semSessao = await EnviarAsync(HttpMethod.Get, "/control/api/operacao/painel", null);
        using var emergenciaDoOperacoes = await EnviarAsync(HttpMethod.Post, Rota($"organizacoes/{org.OrganizacaoId}/suspender"), operacoes, new { motivo = "Suspeita de fraude", confirmacao = "CONFIRMAR" });

        Assert.Equal(HttpStatusCode.OK, painelDoOperacoes.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, painelDaLeitura.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, semSessao.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, emergenciaDoOperacoes.StatusCode);
        Assert.Empty(await ConsultarAsync("SELECT 1 FROM organizacoes WHERE id = @o AND suspensa_em IS NOT NULL", ("o", org.OrganizacaoId)));
        foreach (var fim in new[] { "revogar-todas", "revogar-administradores", "rotacionar-segredos" })
        {
            using var r = await EnviarAsync(HttpMethod.Post, Rota(fim), operacoes, Corpo());
            Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        }

        using var chave = await EnviarAsync(HttpMethod.Put, Rota("impersonacao"), operacoes, new { desligada = true, motivo = "Suspeita de fraude", confirmacao = "CONFIRMAR" });
        Assert.Equal(HttpStatusCode.Forbidden, chave.StatusCode);
    }

    // ---- emergency buttons ----

    [Fact]
    public async Task R9_Emergencia_Without_CONFIRMAR_or_without_a_reason_every_button_refuses_and_nothing_changes()
    {
        var (_, token) = await SuperAsync();
        var (org, dono, _) = await OrganizacaoAsync(token);
        var antes = await ConsultarAsync("SELECT count(*) FROM plataforma_auditoria WHERE acao LIKE 'emergencia:%' OR acao = 'organizacao:suspender'");
        var chavesAntes = await ConsultarAsync("SELECT count(*) FROM plataforma_chaves_globais");
        var conta = (await ConsultarAsync("SELECT id FROM contas WHERE organizacao_id = @o AND dono", ("o", org.OrganizacaoId))).Single();
        var alvos = new (HttpMethod Metodo, string Rota, object Corpo)[]
        {
            (HttpMethod.Post, Rota($"organizacoes/{org.OrganizacaoId}/revogar-sessoes"), new { motivo = "Suspeita de vazamento", confirmacao = "confirmar" }),
            (HttpMethod.Post, Rota($"organizacoes/{org.OrganizacaoId}/contas/{conta}/revogar-sessoes"), new { motivo = "", confirmacao = "CONFIRMAR" }),
            (HttpMethod.Post, Rota("revogar-todas"), new { motivo = "Suspeita de vazamento" }),
            (HttpMethod.Post, Rota("revogar-administradores"), new { motivo = "abc", confirmacao = "CONFIRMAR" }),
            (HttpMethod.Post, Rota($"organizacoes/{org.OrganizacaoId}/suspender"), new { motivo = "Suspeita de vazamento", confirmacao = "CONFIRMAR " }),
            (HttpMethod.Post, Rota("rotacionar-segredos"), new { motivo = "   ", confirmacao = "CONFIRMAR" }),
            (HttpMethod.Put, Rota("impersonacao"), new { desligada = true, motivo = "Suspeita de vazamento", confirmacao = "" }),
        };

        foreach (var (metodo, rota, corpo) in alvos)
        {
            using var r = await EnviarAsync(metodo, rota, token, corpo);
            Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        }

        Assert.Equal(HttpStatusCode.OK, await AppAsync(dono));
        Assert.Equal(antes, await ConsultarAsync("SELECT count(*) FROM plataforma_auditoria WHERE acao LIKE 'emergencia:%' OR acao = 'organizacao:suspender'"));
        Assert.Equal(chavesAntes, await ConsultarAsync("SELECT count(*) FROM plataforma_chaves_globais"));
    }

    [Fact]
    public async Task R9_Emergencia_Revoking_an_organization_refuses_its_session_on_the_next_call_and_leaves_attempt_then_act_in_the_trail()
    {
        var (_, token) = await SuperAsync();
        var (org, dono, _) = await OrganizacaoAsync(token);
        var (_, outroDono, _) = await OrganizacaoAsync(token);
        Assert.Equal(HttpStatusCode.OK, await AppAsync(dono));

        using var r = await EnviarAsync(HttpMethod.Post, Rota($"organizacoes/{org.OrganizacaoId}/revogar-sessoes"), token, new { motivo = "Suspeita de vazamento", confirmacao = "CONFIRMAR" });

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.True((await LerAsync<EmergenciaDto>(r)).Sessoes >= 1);
        Assert.Equal(HttpStatusCode.Unauthorized, await AppAsync(dono));
        Assert.Equal(HttpStatusCode.OK, await AppAsync(outroDono));
        var trilha = await ConsultarAsync("SELECT acao FROM plataforma_auditoria WHERE objeto_id = @o AND acao LIKE 'emergencia:%' ORDER BY sequencia", ("o", org.OrganizacaoId.ToString("D")));
        Assert.Equal(["emergencia:tentar", "emergencia:revogar-organizacao"], trilha);
    }

    [Fact]
    public async Task R9_Emergencia_Revoking_one_user_refuses_that_session_only_and_an_account_of_another_organization_is_404()
    {
        var (_, token) = await SuperAsync();
        var (org, dono, _) = await OrganizacaoAsync(token);
        var (outra, outroDono, _) = await OrganizacaoAsync(token);
        var conta = Guid.Parse((await ConsultarAsync("SELECT id FROM contas WHERE organizacao_id = @o AND dono", ("o", org.OrganizacaoId))).Single());

        using var errada = await EnviarAsync(HttpMethod.Post, Rota($"organizacoes/{outra.OrganizacaoId}/contas/{conta}/revogar-sessoes"), token, new { motivo = "Conta comprometida", confirmacao = "CONFIRMAR" });
        using var certa = await EnviarAsync(HttpMethod.Post, Rota($"organizacoes/{org.OrganizacaoId}/contas/{conta}/revogar-sessoes"), token, new { motivo = "Conta comprometida", confirmacao = "CONFIRMAR" });

        Assert.Equal(HttpStatusCode.NotFound, errada.StatusCode);
        Assert.Equal(HttpStatusCode.OK, certa.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, await AppAsync(dono));
        Assert.Equal(HttpStatusCode.OK, await AppAsync(outroDono));
    }

    [Fact]
    public async Task R9_Emergencia_Suspending_now_refuses_the_session_on_the_next_call_and_Revoking_everyone_and_rotating_secrets_refuse_every_session_but_the_one_acting()
    {
        var (_, token) = await SuperAsync();
        var (suspensa, donoSuspensa, _) = await OrganizacaoAsync(token);
        var (_, donoA, _) = await OrganizacaoAsync(token);
        var (_, donoB, _) = await OrganizacaoAsync(token);
        var (_, admin) = await AdministradorAsync("operacoes");

        using var suspender = await EnviarAsync(HttpMethod.Post, Rota($"organizacoes/{suspensa.OrganizacaoId}/suspender"), token, new { motivo = "Fraude em andamento", confirmacao = "CONFIRMAR" });
        Assert.Equal(HttpStatusCode.OK, suspender.StatusCode);
        Assert.NotEqual(HttpStatusCode.OK, await AppAsync(donoSuspensa));
        Assert.Equal(1, (await ConsultarAsync("SELECT count(*) FROM organizacoes WHERE id = @o AND suspensa_em IS NOT NULL", ("o", suspensa.OrganizacaoId))).Select(int.Parse).Single());
        Assert.Contains("emergencia:suspender-agora", await ConsultarAsync("SELECT acao FROM plataforma_auditoria WHERE objeto_id = @o", ("o", suspensa.OrganizacaoId.ToString("D"))));

        using var todas = await EnviarAsync(HttpMethod.Post, Rota("revogar-todas"), token, Corpo());
        Assert.Equal(HttpStatusCode.OK, todas.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, await AppAsync(donoA));
        Assert.Equal(HttpStatusCode.Unauthorized, await AppAsync(donoB));
        Assert.Equal(HttpStatusCode.OK, await ControlAsync(admin));

        using var rotacao = await EnviarAsync(HttpMethod.Post, Rota("rotacionar-segredos"), token, Corpo("Chave de assinatura exposta"));
        Assert.Equal(HttpStatusCode.OK, rotacao.StatusCode);
        var corpo = await LerAsync<EmergenciaDto>(rotacao);
        Assert.Equal(EmergenciaDaPlataforma.RoteiroDeRotacao, corpo.Roteiro);
        Assert.Equal(HttpStatusCode.Unauthorized, await ControlAsync(admin));
        Assert.Equal(HttpStatusCode.OK, await ControlAsync(token));
    }

    [Fact]
    public async Task R9_Emergencia_Revoking_administrators_refuses_their_sessions_on_the_next_call_and_keeps_the_session_that_pressed_the_button()
    {
        var (_, token) = await SuperAsync();
        var (_, a) = await AdministradorAsync("suporte");
        var (_, b) = await AdministradorAsync("financeiro");
        Assert.Equal(HttpStatusCode.OK, await ControlAsync(a));

        using var r = await EnviarAsync(HttpMethod.Post, Rota("revogar-administradores"), token, Corpo("Credenciais de administradores expostas"));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.True((await LerAsync<EmergenciaDto>(r)).Sessoes >= 2);
        Assert.Equal(HttpStatusCode.Unauthorized, await ControlAsync(a));
        Assert.Equal(HttpStatusCode.Unauthorized, await ControlAsync(b));
        Assert.Equal(HttpStatusCode.OK, await ControlAsync(token));
        Assert.Contains("emergencia:revogar-administradores", await ConsultarAsync("SELECT acao FROM plataforma_auditoria"));
    }

    [Fact]
    public async Task R9_Emergencia_The_impersonation_switch_is_data_the_panel_shows_and_repeating_it_writes_nothing()
    {
        var (_, token) = await SuperAsync();

        using var liga = await EnviarAsync(HttpMethod.Put, Rota("impersonacao"), token, new { desligada = true, motivo = "Incidente de suporte", confirmacao = "CONFIRMAR" });
        using var repete = await EnviarAsync(HttpMethod.Put, Rota("impersonacao"), token, new { desligada = true, motivo = "Incidente de suporte", confirmacao = "CONFIRMAR" });

        Assert.Equal(HttpStatusCode.OK, liga.StatusCode);
        Assert.True((await LerAsync<ChaveDto>(liga)).Desligada);
        Assert.Equal(HttpStatusCode.OK, repete.StatusCode);
        Assert.Equal("1", (await ConsultarAsync("SELECT count(*) FROM plataforma_chaves_globais WHERE valor")).Single());
        using var painel = await EnviarAsync(HttpMethod.Get, "/control/api/operacao/painel", token);
        Assert.True((await LerAsync<PainelDto>(painel)).Impersonacao.Desligada);

        using var desliga = await EnviarAsync(HttpMethod.Put, Rota("impersonacao"), token, new { desligada = false, motivo = "Incidente resolvido", confirmacao = "CONFIRMAR" });
        Assert.False((await LerAsync<ChaveDto>(desliga)).Desligada);
        Assert.Equal(["emergencia:impersonacao-desligar", "emergencia:impersonacao-religar"], await ConsultarAsync("SELECT acao FROM plataforma_auditoria WHERE acao LIKE 'emergencia:impersonacao-%' ORDER BY sequencia"));
    }

    [Fact]
    public async Task R9_Emergencia_A_failing_act_leaves_the_attempt_and_the_failure_record()
    {
        var (_, token) = await SuperAsync();
        var (org, _, _) = await OrganizacaoAsync(token);
        await ExecutarAsync("REVOKE EXECUTE ON FUNCTION plataforma_suspender_organizacao(uuid, timestamptz, text) FROM flow4tech_plataforma");
        try
        {
            // The test host rethrows what the server did not handle: the failure is the missing privilege.
            await Assert.ThrowsAsync<PostgresException>(async () => await EnviarAsync(HttpMethod.Post, Rota($"organizacoes/{org.OrganizacaoId}/suspender"), token, new { motivo = "Fraude em andamento", confirmacao = "CONFIRMAR" }));
        }
        finally
        {
            await ExecutarAsync("GRANT EXECUTE ON FUNCTION plataforma_suspender_organizacao(uuid, timestamptz, text) TO flow4tech_plataforma");
        }

        var trilha = await ConsultarAsync("SELECT acao FROM plataforma_auditoria WHERE objeto_id = @o ORDER BY sequencia", ("o", org.OrganizacaoId.ToString("D")));
        Assert.Contains("organizacao:tentar", trilha);
        Assert.Contains("organizacao:falhar-ato", trilha);
        Assert.DoesNotContain("emergencia:suspender-agora", trilha);
    }

    // ---- cockpit ----

    [Fact]
    public async Task The_cockpit_numbers_match_what_the_test_seeded_and_the_scope_limits_what_is_seen()
    {
        var (_, token) = await SuperAsync();
        var (a, _, nomeA) = await OrganizacaoAsync(token);
        var (b, _, nomeB) = await OrganizacaoAsync(token);
        await SemearComandasAsync(a.OrganizacaoId, "0 days", 3, 0);
        await SemearComandasAsync(a.OrganizacaoId, "2 days", 4, 100);
        await SemearComandasAsync(b.OrganizacaoId, "0 days", 2, 0);
        using var suspender = await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{b.OrganizacaoId}/suspender", token, new { motivo = "Atraso" });
        Assert.Equal(HttpStatusCode.OK, suspender.StatusCode);
        var (_, leitura) = await AdministradorAsync("leitura", [a.OrganizacaoId, b.OrganizacaoId]);

        using var r = await EnviarAsync(HttpMethod.Get, "/control/api/visao-geral", leitura);

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var v = await LerAsync<VisaoDto>(r);
        Assert.Equal(1, v.Ativas); // B is suspended
        Assert.Equal(0, v.EmTeste); // F4-0286: the subscriptions exist now, and nobody here is on a trial
        Assert.Equal(5, v.ComandasHoje);
        Assert.Equal(14, v.Serie.Count);
        Assert.Equal(5, v.Serie[^1].Comandas);
        Assert.Equal(4, v.Serie[^3].Comandas);
        Assert.Equal(9, v.Serie.Sum(d => d.Comandas));
        Assert.Equal(2, v.Total);
        var usoA = Assert.Single(v.Uso, u => u.OrganizacaoId == a.OrganizacaoId);
        Assert.Equal((nomeA, "ativa", 1, 1, 3, 7), (usoA.Nome, usoA.Situacao, usoA.Unidades, usoA.Usuarios, usoA.ComandasHoje, usoA.ComandasNoPeriodo));
        var usoB = Assert.Single(v.Uso, u => u.OrganizacaoId == b.OrganizacaoId);
        Assert.Equal((nomeB, "suspensa", 2), (usoB.Nome, usoB.Situacao, usoB.ComandasHoje));
        Assert.Contains(v.Atencao, i => i.OrganizacaoId == b.OrganizacaoId && i.Nivel == "info" && i.Motivo == "Suspensa");

        using var filtrada = await EnviarAsync(HttpMethod.Get, "/control/api/visao-geral?situacao=suspensa&pagina=1&tamanho=5", leitura);
        var f = await LerAsync<VisaoDto>(filtrada);
        Assert.Equal(1, f.Total);
        Assert.Equal(b.OrganizacaoId, Assert.Single(f.Uso).OrganizacaoId);
        using var invalida = await EnviarAsync(HttpMethod.Get, "/control/api/visao-geral?situacao=qualquer", leitura);
        Assert.Equal(HttpStatusCode.BadRequest, invalida.StatusCode);
        using var semSessao = await EnviarAsync(HttpMethod.Get, "/control/api/visao-geral", null);
        Assert.Equal(HttpStatusCode.Unauthorized, semSessao.StatusCode);
    }

    [Fact]
    public async Task The_platform_credential_reads_aggregates_through_the_functions_and_never_a_row_of_an_organization()
    {
        var (_, token) = await SuperAsync();
        var (org, _, _) = await OrganizacaoAsync(token);
        await SemearComandasAsync(org.OrganizacaoId, "0 days", 1, 0);
        await using var source = NpgsqlDataSource.Create(db.PlatformConnection);

        foreach (var tabela in new[] { "comandas", "outbox_eventos", "contas", "sessoes", "auditoria_verificacao", "organizacoes" })
        {
            await using var command = source.CreateCommand($"SELECT count(*) FROM {tabela}");
            var erro = await Assert.ThrowsAsync<PostgresException>(async () => await command.ExecuteScalarAsync());
            Assert.Equal("42501", erro.SqlState);
        }

        await using var uso = source.CreateCommand("SELECT r_comandas_hoje FROM plataforma_uso_das_organizacoes(now(), 'America/Sao_Paulo', 14) WHERE r_organizacao_id = @o");
        uso.Parameters.AddWithValue("o", org.OrganizacaoId);
        Assert.Equal(1, await uso.ExecuteScalarAsync());
        await using var contexto = source.CreateCommand("SELECT coalesce(current_setting('app.organizacao_id', true), '')");
        Assert.Equal(string.Empty, await contexto.ExecuteScalarAsync()); // the function gave the context back
    }

    [Fact]
    public void The_runbook_has_the_secret_rotation_section_the_button_points_to()
    {
        var raiz = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".."));
        var texto = File.ReadAllText(Path.Combine(raiz, "docs", "runbooks", "console-de-operacao.md"));
        Assert.Contains("## Rotação de segredos", texto, StringComparison.Ordinal);
        Assert.Contains("AppKeyPrevious", texto, StringComparison.Ordinal);
    }
}
