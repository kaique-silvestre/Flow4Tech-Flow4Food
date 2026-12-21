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
/// F4-0277: organizations and units of the Control Tower against real PostgreSQL, through the real HTTP routes (allowed, denied by permission, outside the scope of the administrator, wrong realm). The
/// organization side is read with the console role under the organization's own context, the platform side with the owner credential; everything is observed from outside.
/// </summary>
public sealed partial class OrganizacoesDoControlEndpointsTests(PlataformaDatabase db) : IClassFixture<PlataformaDatabase>
{
    private const string Operador = "ana.operadora";
    private const string NovaSenha = "senha-longa-do-super-2026";
    private const string IpPermitido = "203.0.113.7";
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    private static readonly SemaphoreSlim Trava = new(1, 1);
    private static (string Email, string Token)? _super;

    private sealed record CriadaDto(Guid OrganizacaoId, Guid? UnidadeId, Guid? DonoId, string? CredencialTemporaria, bool JaExistia);

    private sealed record ResumoDto(Guid Id, string Nome, string? Documento, string? ContatoEmail, string? ContatoTelefone, string Situacao, int Unidades, int LimiteDeUnidades, int? LimiteProprio, int Usuarios);

    private sealed record PaginaDto(List<ResumoDto> Itens, int Total, int Pagina, int Tamanho, Dictionary<string, int> Contagens);

    private sealed record UnidadeDto(Guid Id, string Nome);

    private sealed record UsuarioDto(Guid Id, string Nome, string? Email, bool Dono, bool Ativo);

    private sealed record EventoDto(DateTimeOffset Em, string Por, string Acao, string? Motivo);

    private sealed record FichaDto(ResumoDto Resumo, List<UnidadeDto> Unidades, List<UsuarioDto> Usuarios, List<EventoDto> Historico);

    private sealed record RecusaDto(string Codigo, int? Usadas, int? Limite);

    private sealed record SessaoDto(string Token, DateTimeOffset ExpiraEm, bool DeveTrocarSenha);

    private sealed record AppSessaoDto(string AccessToken);

    private sealed record UnidadeCriadaDto(Guid UnidadeId, int Usadas, int Limite);

    [GeneratedRegex(@"^credencial-temporaria: (\S+)$", RegexOptions.Multiline)]
    private static partial Regex CredencialRegex();

    // ---- scaffolding ----

    private static string NovoEmail(string prefixo) => $"{prefixo}-{Guid.NewGuid():N}@flow4.test";

    private static string Chave() => "chave-" + Guid.NewGuid().ToString("N")[..14];

    private static HttpRequestMessage Pedido(HttpMethod metodo, string caminho, string? token, object? corpo = null, string ip = IpPermitido)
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
        request.Headers.Add(IpDoTeste.Header, ip);
        return request;
    }

    private async Task<HttpResponseMessage> EnviarAsync(HttpMethod metodo, string caminho, string? token, object? corpo = null)
    {
        using var client = db.Api.CreateClient();
        using var request = Pedido(metodo, caminho, token, corpo);
        return await client.SendAsync(request);
    }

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
            var exit = await ConsoleDeOperacao.RunAsync(db.Console.Services, ["criar-super-admin", "--operador", Operador, "--nome", "Super Admin", "--email", email], output, true, CancellationToken.None);
            Assert.Equal(0, exit);
            var credencial = CredencialRegex().Match(output.ToString()).Groups[1].Value;
            using var client = db.Api.CreateClient();
            using var login = Pedido(HttpMethod.Post, "/control/login", null, new { email, senha = credencial });
            using var temporaria = await client.SendAsync(login);
            var sessao = (await temporaria.Content.ReadFromJsonAsync<SessaoDto>(Web))!;
            using var troca = Pedido(HttpMethod.Post, "/control/trocar-senha", sessao.Token, new { senhaAtual = credencial, novaSenha = NovaSenha });
            using var nova = await client.SendAsync(troca);
            Assert.Equal(HttpStatusCode.OK, nova.StatusCode);
            _super = (email, (await nova.Content.ReadFromJsonAsync<SessaoDto>(Web))!.Token);
            return _super.Value;
        }
        finally
        {
            Trava.Release();
        }
    }

    /// <summary>An administrator of another profile, made by the owner credential (no route creates one yet), signed in. <paramref name="escopo"/> null: all organizations; else restricted to those.</summary>
    private async Task<(Guid Id, string Token)> AdministradorAsync(string perfil, IReadOnlyCollection<Guid>? escopo = null)
    {
        await SuperAsync();
        var id = Guid.NewGuid();
        var email = NovoEmail(perfil);
        var senha = "senha-do-" + perfil + "-2026";
        var hash = await db.Api.Services.GetRequiredService<IPasswordHasher>().HashAsync(senha);
        await ExecutarAsync(
            db.OwnerConnection,
            "INSERT INTO plataforma_administradores (id, nome, email, perfil, super_admin, ativo, senha_hash, deve_trocar_senha, versao_credencial, criado_em, escopo_restrito) VALUES (@id, 'Pessoa', @e, @p, false, true, @h, false, 1, now(), @r)",
            ("id", id), ("e", email), ("p", perfil), ("h", hash), ("r", escopo is not null));
        foreach (var org in escopo ?? [])
        {
            await ExecutarAsync(db.OwnerConnection, "INSERT INTO plataforma_escopo_organizacoes (administrador_id, organizacao_id, atribuida_em) VALUES (@a, @o, now())", ("a", id), ("o", org));
        }

        using var client = db.Api.CreateClient();
        using var login = Pedido(HttpMethod.Post, "/control/login", null, new { email, senha });
        using var resposta = await client.SendAsync(login);
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        return (id, (await resposta.Content.ReadFromJsonAsync<SessaoDto>(Web))!.Token);
    }

    private async Task<(CriadaDto Criada, string Email, string Nome)> CriarOrganizacaoAsync(string token, string? chave = null, string? nome = null)
    {
        var email = NovoEmail("dono");
        nome ??= "Bar " + Guid.NewGuid().ToString("N")[..8];
        using var resposta = await EnviarAsync(HttpMethod.Post, "/control/api/organizacoes", token, new { chave = chave ?? Chave(), nome, primeiraUnidade = "Centro", donoEmail = email, donoNome = "Dona do Bar" });
        Assert.Equal(HttpStatusCode.Created, resposta.StatusCode);
        return ((await resposta.Content.ReadFromJsonAsync<CriadaDto>(Web))!, email, nome);
    }

    private async Task<string> TokenDoDonoAsync(string email, string credencial)
    {
        using var client = db.Api.CreateClient();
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

    private async Task<HttpStatusCode> AppAsync(HttpMethod metodo, string caminho, string token, object? corpo = null)
    {
        using var client = db.Api.CreateClient();
        using var request = new HttpRequestMessage(metodo, new Uri(caminho, UriKind.Relative));
        if (corpo is not null)
        {
            request.Content = JsonContent.Create(corpo);
        }

        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Add("X-F4T-Csrf", "1");
        using var resposta = await client.SendAsync(request);
        return resposta.StatusCode;
    }

    private async Task<HttpResponseMessage> AppRespostaAsync(string caminho, string token, object corpo)
    {
        using var client = db.Api.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(caminho, UriKind.Relative)) { Content = JsonContent.Create(corpo) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Add("X-F4T-Csrf", "1");
        return await client.SendAsync(request);
    }

    private static async Task ExecutarAsync(string conexao, string sql, params (string Nome, object Valor)[] args)
    {
        await using var source = NpgsqlDataSource.Create(conexao);
        await using var command = source.CreateCommand(sql);
        foreach (var (nome, valor) in args)
        {
            command.Parameters.AddWithValue(nome, valor);
        }

        await command.ExecuteNonQueryAsync();
    }

    private static async Task<List<string>> ConsultarAsync(string conexao, string sql, params (string Nome, object Valor)[] args)
    {
        await using var source = NpgsqlDataSource.Create(conexao);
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

    /// <summary>One value of an organization's own rows: the console role under THAT organization's context (RLS on).</summary>
    private async Task<List<string>> DaOrganizacaoAsync(Guid organizacao, string sql)
    {
        await using var source = NpgsqlDataSource.Create(db.OperatorConnection);
        await using var connection = await source.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var contexto = new NpgsqlCommand("SELECT set_config('app.organizacao_id', @o, true)", connection, transaction))
        {
            contexto.Parameters.AddWithValue("o", organizacao.ToString());
            await contexto.ExecuteNonQueryAsync();
        }

        await using var command = new NpgsqlCommand(sql, connection, transaction);
        var linhas = new List<string>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            linhas.Add(Convert.ToString(reader.GetValue(0), System.Globalization.CultureInfo.InvariantCulture)!);
        }

        return linhas;
    }

    private static async Task<T> LerAsync<T>(HttpResponseMessage resposta) => (await resposta.Content.ReadFromJsonAsync<T>(Web))!;

    // ---- create: idempotent, and the owner signs in ----

    [Fact]
    public async Task Creating_twice_with_the_same_key_makes_one_organization_and_the_owner_signs_in_with_the_credential()
    {
        var (_, token) = await SuperAsync();
        var chave = Chave();
        var email = NovoEmail("dono");
        var corpo = new { chave, nome = "Bar da Esquina " + chave, primeiraUnidade = "Centro", donoEmail = email, donoNome = "Dona do Bar" };

        using var primeira = await EnviarAsync(HttpMethod.Post, "/control/api/organizacoes", token, corpo);
        using var segunda = await EnviarAsync(HttpMethod.Post, "/control/api/organizacoes", token, corpo);

        Assert.Equal(HttpStatusCode.Created, primeira.StatusCode);
        Assert.Equal("no-store", primeira.Headers.CacheControl?.ToString());
        var a = await LerAsync<CriadaDto>(primeira);
        Assert.False(a.JaExistia);
        Assert.False(string.IsNullOrEmpty(a.CredencialTemporaria));
        Assert.Equal(HttpStatusCode.OK, segunda.StatusCode);
        var b = await LerAsync<CriadaDto>(segunda);
        Assert.True(b.JaExistia);
        Assert.Equal(a.OrganizacaoId, b.OrganizacaoId);
        Assert.Null(b.CredencialTemporaria); // shown once, never again
        Assert.Equal(["1"], await DaOrganizacaoAsync(a.OrganizacaoId, "SELECT count(*) FROM contas"));
        Assert.Equal(["1"], await DaOrganizacaoAsync(a.OrganizacaoId, "SELECT count(*) FROM unidades"));
        Assert.Equal(["1"], await ConsultarAsync(db.OperatorConnection, "SELECT count(*) FROM operacao_organizacoes WHERE chave = @c", ("c", chave)));

        // The owner makes the first login with the credential shown once.
        Assert.False(string.IsNullOrEmpty(await TokenDoDonoAsync(email, a.CredencialTemporaria!)));

        // Same key with other values: refused, nothing written.
        using var diferente = await EnviarAsync(HttpMethod.Post, "/control/api/organizacoes", token, new { chave, nome = "Outro nome", primeiraUnidade = "Centro", donoEmail = email, donoNome = "Dona do Bar" });
        Assert.Equal(HttpStatusCode.Conflict, diferente.StatusCode);
        Assert.Equal("chave-ja-usada", (await LerAsync<RecusaDto>(diferente)).Codigo);
    }

    [Fact]
    public async Task Every_act_leaves_a_record_in_the_platform_trail_and_in_the_organization_trail_and_never_the_credential()
    {
        var (superEmail, token) = await SuperAsync();
        var (criada, _, nome) = await CriarOrganizacaoAsync(token);
        var org = criada.OrganizacaoId;

        using var editada = await EnviarAsync(HttpMethod.Put, $"/control/api/organizacoes/{org}", token, new { nome, documento = "12.345.678/0001-90", contatoEmail = "contato@bar.test", contatoTelefone = "(11) 99999-0000", motivo = "Corrigir o cadastro" });
        Assert.Equal(HttpStatusCode.OK, editada.StatusCode);
        using var suspensa = await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{org}/suspender", token, new { motivo = "Atraso de pagamento" });
        Assert.Equal(HttpStatusCode.OK, suspensa.StatusCode);
        using var unidade = await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{org}/unidades", token, new { nome = "Praia", motivo = "Cliente pediu" });
        Assert.Equal(HttpStatusCode.Conflict, unidade.StatusCode); // the default limit is one unit

        // Platform trail: who, which act, which organization.
        var trilha = await ConsultarAsync(db.OwnerConnection, "SELECT acao FROM plataforma_auditoria WHERE objeto_tipo = 'organizacao' AND objeto_id = @o AND acao <> 'organizacao:tentar' ORDER BY sequencia", ("o", org.ToString("D")));
        Assert.Equal(["organizacao:criar", "organizacao:editar", "organizacao:suspender"], trilha);
        var autor = await ConsultarAsync(db.OwnerConnection, "SELECT DISTINCT a.email FROM plataforma_auditoria t JOIN plataforma_administradores a ON a.id = t.administrador_id WHERE t.objeto_id = @o", ("o", org.ToString("D")));
        Assert.Equal([superEmail], autor);

        // Organization trail: the same acts, naming the administrator.
        var daOrg = await DaOrganizacaoAsync(org, "SELECT acao FROM auditoria_registros ORDER BY sequencia");
        Assert.Contains("operacao:criar-organizacao", daOrg);
        Assert.Contains("operacao:editar-organizacao", daOrg);
        Assert.Contains("operacao:suspender-organizacao", daOrg);
        Assert.Equal(superEmail, (await DaOrganizacaoAsync(org, "SELECT depois->>'operador' FROM auditoria_registros WHERE acao = 'operacao:editar-organizacao'")).Single());

        // The credential shown once is in neither trail.
        var credencial = criada.CredencialTemporaria!;
        Assert.Empty(await ConsultarAsync(db.OwnerConnection, "SELECT 1 FROM plataforma_auditoria WHERE coalesce(antes, '') || coalesce(depois, '') LIKE '%' || @c || '%'", ("c", credencial)));
        Assert.Empty(await DaOrganizacaoAsync(org, $"SELECT 1 FROM auditoria_registros WHERE coalesce(antes::text, '') || coalesce(depois::text, '') LIKE '%{credencial}%'"));
    }

    // ---- suspend and reactivate ----

    [Fact]
    public async Task Suspending_from_the_screen_refuses_the_app_on_the_next_request_and_reactivating_restores_it()
    {
        var (_, token) = await SuperAsync();
        var (criada, email, _) = await CriarOrganizacaoAsync(token);
        var dono = await TokenDoDonoAsync(email, criada.CredencialTemporaria!);
        Assert.Equal(HttpStatusCode.OK, await AppAsync(HttpMethod.Get, "/unidades", dono));

        using var suspensa = await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{criada.OrganizacaoId}/suspender", token, new { motivo = "Pedido do cliente" });
        Assert.Equal(HttpStatusCode.OK, suspensa.StatusCode);
        Assert.Equal("suspensa", (await LerAsync<ResumoDto>(suspensa)).Situacao);
        Assert.NotEqual(HttpStatusCode.OK, await AppAsync(HttpMethod.Get, "/unidades", dono));

        using var repetida = await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{criada.OrganizacaoId}/suspender", token, new { motivo = "Pedido do cliente" });
        Assert.Equal(HttpStatusCode.OK, repetida.StatusCode); // harmless
        Assert.Equal(1, (await ConsultarAsync(db.OwnerConnection, "SELECT count(*) FROM plataforma_auditoria WHERE acao = 'organizacao:suspender' AND objeto_id = @o", ("o", criada.OrganizacaoId.ToString("D")))).Select(int.Parse).Single());

        using var reativada = await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{criada.OrganizacaoId}/reativar", token, new { motivo = "Pagou" });
        Assert.Equal("ativa", (await LerAsync<ResumoDto>(reativada)).Situacao);
        Assert.Equal(HttpStatusCode.OK, await AppAsync(HttpMethod.Get, "/unidades", dono));

        using var semMotivo = await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{criada.OrganizacaoId}/suspender", token, new { motivo = " " });
        Assert.Equal(HttpStatusCode.BadRequest, semMotivo.StatusCode);
    }

    // ---- units and the limit ----

    [Fact]
    public async Task A_unit_above_the_limit_is_refused_for_the_owner_and_for_the_platform_with_the_reason_and_the_limit_comes_from_the_platform()
    {
        var (_, token) = await SuperAsync();
        var (criada, email, _) = await CriarOrganizacaoAsync(token);
        var org = criada.OrganizacaoId;
        var dono = await TokenDoDonoAsync(email, criada.CredencialTemporaria!);

        // The default is one unit (the first one): the owner is refused, with the numbers the server found.
        using var donoRecusado = await AppRespostaAsync("/unidades", dono, new { nome = "Praia" });
        Assert.Equal(HttpStatusCode.Conflict, donoRecusado.StatusCode);
        var recusa = await LerAsync<RecusaDto>(donoRecusado);
        Assert.Equal(("limite-de-unidades", 1, 1), (recusa.Codigo, recusa.Usadas, recusa.Limite));
        // So is the platform.
        using var plataformaRecusada = await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{org}/unidades", token, new { nome = "Praia", motivo = "Cliente pediu" });
        Assert.Equal(HttpStatusCode.Conflict, plataformaRecusada.StatusCode);
        Assert.Equal("limite-de-unidades", (await LerAsync<RecusaDto>(plataformaRecusada)).Codigo);
        Assert.Equal(["1"], await DaOrganizacaoAsync(org, "SELECT count(*) FROM unidades"));

        // Setting the limit is an act of its own, with a reason, never below what is in use.
        using var abaixo = await EnviarAsync(HttpMethod.Put, $"/control/api/organizacoes/{org}/limite-de-unidades", token, new { limite = 0, motivo = "x" });
        Assert.Equal(HttpStatusCode.BadRequest, abaixo.StatusCode);
        using var limite = await EnviarAsync(HttpMethod.Put, $"/control/api/organizacoes/{org}/limite-de-unidades", token, new { limite = 3, motivo = "Vendeu unidade extra" });
        Assert.Equal(HttpStatusCode.OK, limite.StatusCode);
        Assert.Equal((3, 3), ((await LerAsync<ResumoDto>(limite)).LimiteDeUnidades, (await DaOrganizacaoAsync(org, "SELECT limite_unidades FROM organizacoes")).Select(int.Parse).Single()));

        using var daPlataforma = await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{org}/unidades", token, new { nome = "Praia", motivo = "Cliente pediu" });
        Assert.Equal(HttpStatusCode.Created, daPlataforma.StatusCode);
        using var doDono = await AppRespostaAsync("/unidades", dono, new { nome = "Shopping" });
        Assert.Equal(HttpStatusCode.Created, doDono.StatusCode);
        var criadaDoDono = await LerAsync<UnidadeCriadaDto>(doDono);
        Assert.Equal((3, 3), (criadaDoDono.Usadas, criadaDoDono.Limite));
        using var acima = await AppRespostaAsync("/unidades", dono, new { nome = "Quarta" });
        Assert.Equal(HttpStatusCode.Conflict, acima.StatusCode);
        Assert.Equal(["3"], await DaOrganizacaoAsync(org, "SELECT count(*) FROM unidades"));
        // The owner who made a unit has access to it; the platform's unit has no links.
        Assert.Equal(["1"], await DaOrganizacaoAsync(org, $"SELECT count(*) FROM usuario_unidades WHERE unidade_id = '{criadaDoDono.UnidadeId}'"));

        // Lowering the limit under what is in use is refused, naming nothing but the code.
        using var emUso = await EnviarAsync(HttpMethod.Put, $"/control/api/organizacoes/{org}/limite-de-unidades", token, new { limite = 2, motivo = "Reduzir" });
        Assert.Equal(HttpStatusCode.Conflict, emUso.StatusCode);
        Assert.Equal("limite-abaixo-do-uso", (await LerAsync<RecusaDto>(emUso)).Codigo);
        using var padrao = await EnviarAsync(HttpMethod.Put, $"/control/api/organizacoes/{org}/limite-de-unidades", token, new { limite = (int?)null, motivo = "Voltar ao padrao" });
        Assert.Equal(HttpStatusCode.OK, padrao.StatusCode);
        Assert.Null((await LerAsync<ResumoDto>(padrao)).LimiteProprio);

        using var nomeRepetido = await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{org}/unidades", token, new { nome = "praia", motivo = "x" });
        Assert.Equal("limite-de-unidades", (await LerAsync<RecusaDto>(nomeRepetido)).Codigo);
    }

    [Fact]
    public async Task Two_units_requested_at_once_for_the_last_place_make_exactly_one()
    {
        var (_, token) = await SuperAsync();
        var (criada, _, _) = await CriarOrganizacaoAsync(token);
        var org = criada.OrganizacaoId;
        using var limite = await EnviarAsync(HttpMethod.Put, $"/control/api/organizacoes/{org}/limite-de-unidades", token, new { limite = 2, motivo = "Uma unidade extra" });
        Assert.Equal(HttpStatusCode.OK, limite.StatusCode);

        var respostas = await Task.WhenAll(Enumerable.Range(0, 4).Select(async i =>
        {
            using var r = await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{org}/unidades", token, new { nome = "Unidade " + i, motivo = "Corrida" });
            return r.StatusCode;
        }));

        Assert.Equal(1, respostas.Count(s => s == HttpStatusCode.Created));
        Assert.Equal(3, respostas.Count(s => s == HttpStatusCode.Conflict));
        Assert.Equal(["2"], await DaOrganizacaoAsync(org, "SELECT count(*) FROM unidades"));
    }

    // ---- edit, end, the card and the list ----

    [Fact]
    public async Task Editing_needs_a_reason_changes_the_data_and_shows_in_the_card_with_units_users_and_history()
    {
        var (_, token) = await SuperAsync();
        var (criada, _, nome) = await CriarOrganizacaoAsync(token);
        var org = criada.OrganizacaoId;

        using var semMotivo = await EnviarAsync(HttpMethod.Put, $"/control/api/organizacoes/{org}", token, new { nome, documento = "1", motivo = "" });
        Assert.Equal(HttpStatusCode.BadRequest, semMotivo.StatusCode);
        using var emailRuim = await EnviarAsync(HttpMethod.Put, $"/control/api/organizacoes/{org}", token, new { nome, contatoEmail = "nao-e-email", motivo = "Corrigir" });
        Assert.Equal(HttpStatusCode.BadRequest, emailRuim.StatusCode);
        using var editada = await EnviarAsync(HttpMethod.Put, $"/control/api/organizacoes/{org}", token, new { nome = nome + " Ltda", documento = "12.345.678/0001-90", contatoEmail = "contato@bar.test", contatoTelefone = "", motivo = "Cadastro errado" });
        Assert.Equal(HttpStatusCode.OK, editada.StatusCode);
        using var igual = await EnviarAsync(HttpMethod.Put, $"/control/api/organizacoes/{org}", token, new { nome = nome + " Ltda", documento = "12.345.678/0001-90", contatoEmail = "contato@bar.test", contatoTelefone = "", motivo = "De novo" });
        Assert.Equal(HttpStatusCode.OK, igual.StatusCode);

        using var ficha = await EnviarAsync(HttpMethod.Get, $"/control/api/organizacoes/{org}", token);
        Assert.Equal(HttpStatusCode.OK, ficha.StatusCode);
        var f = await LerAsync<FichaDto>(ficha);
        Assert.Equal((nome + " Ltda", "12.345.678/0001-90", "contato@bar.test", null, "ativa"), (f.Resumo.Nome, f.Resumo.Documento, f.Resumo.ContatoEmail, f.Resumo.ContatoTelefone, f.Resumo.Situacao));
        Assert.Equal(["Centro"], f.Unidades.Select(u => u.Nome));
        var dono = Assert.Single(f.Usuarios);
        Assert.True(dono.Dono);
        Assert.True(dono.Ativo);
        Assert.Equal(["organizacao:editar", "organizacao:criar"], f.Historico.Select(e => e.Acao)); // newest first, the repeated edit left none
        Assert.Equal("Cadastro errado", f.Historico[0].Motivo);
        Assert.Equal(1, f.Resumo.Usuarios);
    }

    [Fact]
    public async Task Ending_needs_the_name_typed_suspends_the_organization_and_it_cannot_be_reactivated_from_the_screen()
    {
        var (_, token) = await SuperAsync();
        var (criada, email, nome) = await CriarOrganizacaoAsync(token);
        var org = criada.OrganizacaoId;
        var dono = await TokenDoDonoAsync(email, criada.CredencialTemporaria!);

        using var errado = await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{org}/encerrar", token, new { motivo = "Fim de contrato", confirmacao = "outro nome" });
        Assert.Equal(HttpStatusCode.Conflict, errado.StatusCode);
        Assert.Equal("confirmacao-diferente", (await LerAsync<RecusaDto>(errado)).Codigo);
        Assert.Equal(HttpStatusCode.OK, await AppAsync(HttpMethod.Get, "/unidades", dono));

        using var feito = await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{org}/encerrar", token, new { motivo = "Fim de contrato", confirmacao = nome });
        Assert.Equal(HttpStatusCode.OK, feito.StatusCode);
        Assert.Equal("encerrada", (await LerAsync<ResumoDto>(feito)).Situacao);
        Assert.NotEqual(HttpStatusCode.OK, await AppAsync(HttpMethod.Get, "/unidades", dono));
        Assert.Contains("operacao:encerrar-organizacao", await DaOrganizacaoAsync(org, "SELECT acao FROM auditoria_registros"));
        Assert.Contains("organizacao:encerrar", await ConsultarAsync(db.OwnerConnection, "SELECT acao FROM plataforma_auditoria WHERE objeto_id = @o", ("o", org.ToString("D"))));

        using var reativar = await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{org}/reativar", token, new { motivo = "Voltou" });
        Assert.Equal(HttpStatusCode.Conflict, reativar.StatusCode);
        Assert.Equal("organizacao-encerrada", (await LerAsync<RecusaDto>(reativar)).Codigo);
        using var unidade = await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{org}/unidades", token, new { nome = "Praia", motivo = "x" });
        Assert.Equal("organizacao-encerrada", (await LerAsync<RecusaDto>(unidade)).Codigo);
    }

    [Fact]
    public async Task The_list_is_paged_searchable_and_counts_each_situation()
    {
        var (_, token) = await SuperAsync();
        var marca = Guid.NewGuid().ToString("N")[..8];
        var a = await CriarOrganizacaoAsync(token, nome: $"Zeta {marca}");
        var b = await CriarOrganizacaoAsync(token, nome: $"Alfa {marca}");
        var c = await CriarOrganizacaoAsync(token, nome: $"Beta {marca}");
        using var suspensa = await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{c.Criada.OrganizacaoId}/suspender", token, new { motivo = "Teste da lista" });
        Assert.Equal(HttpStatusCode.OK, suspensa.StatusCode);

        using var busca = await EnviarAsync(HttpMethod.Get, $"/control/api/organizacoes?busca={marca}&tamanho=2", token);
        var pagina = await LerAsync<PaginaDto>(busca);
        Assert.Equal(3, pagina.Total);
        Assert.Equal([$"Alfa {marca}", $"Beta {marca}"], pagina.Itens.Select(i => i.Nome)); // by name, 2 per page
        Assert.True(pagina.Contagens["todas"] >= 3);
        Assert.True(pagina.Contagens["suspensa"] >= 1);
        using var segunda = await EnviarAsync(HttpMethod.Get, $"/control/api/organizacoes?busca={marca}&tamanho=2&pagina=2", token);
        Assert.Equal([$"Zeta {marca}"], (await LerAsync<PaginaDto>(segunda)).Itens.Select(i => i.Nome));
        using var suspensas = await EnviarAsync(HttpMethod.Get, $"/control/api/organizacoes?busca={marca}&situacao=suspensa", token);
        Assert.Equal([$"Beta {marca}"], (await LerAsync<PaginaDto>(suspensas)).Itens.Select(i => i.Nome));
        using var porDono = await EnviarAsync(HttpMethod.Get, $"/control/api/organizacoes?busca={a.Email}", token);
        Assert.Equal([$"Zeta {marca}"], (await LerAsync<PaginaDto>(porDono)).Itens.Select(i => i.Nome));
        Assert.NotEmpty(b.Email);
    }

    // ---- permission, scope, realm ----

    [Fact]
    public async Task Each_route_asks_its_own_permission_and_a_profile_without_it_gets_403_with_nothing_changed()
    {
        var (_, token) = await SuperAsync();
        var (criada, _, nome) = await CriarOrganizacaoAsync(token);
        var org = criada.OrganizacaoId;
        var (_, leitura) = await AdministradorAsync("leitura");
        var (_, suporte) = await AdministradorAsync("suporte");
        var (_, operacoes) = await AdministradorAsync("operacoes");
        var (_, financeiro) = await AdministradorAsync("financeiro");

        // Somente leitura sees, never acts.
        Assert.Equal(HttpStatusCode.OK, (await EnviarAsync(HttpMethod.Get, "/control/api/organizacoes", leitura)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await EnviarAsync(HttpMethod.Get, $"/control/api/organizacoes/{org}", leitura)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await EnviarAsync(HttpMethod.Post, "/control/api/organizacoes", leitura, new { chave = Chave(), nome = "X", primeiraUnidade = "Y", donoEmail = NovoEmail("d"), donoNome = "Z" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await EnviarAsync(HttpMethod.Put, $"/control/api/organizacoes/{org}", leitura, new { nome = "Mudou", motivo = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{org}/suspender", leitura, new { motivo = "x" })).StatusCode);
        // Suporte edits and creates units but does not suspend or end.
        Assert.Equal(HttpStatusCode.OK, (await EnviarAsync(HttpMethod.Put, $"/control/api/organizacoes/{org}", suporte, new { nome, documento = "99", motivo = "Cadastro" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{org}/suspender", suporte, new { motivo = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await EnviarAsync(HttpMethod.Put, $"/control/api/organizacoes/{org}/limite-de-unidades", suporte, new { limite = 5, motivo = "x" })).StatusCode);
        // Operacoes creates and suspends but does not end; only the super admin ends.
        Assert.Equal(HttpStatusCode.Forbidden, (await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{org}/encerrar", operacoes, new { motivo = "x", confirmacao = nome })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{org}/suspender", operacoes, new { motivo = "Teste" })).StatusCode);
        // Financeiro sets the limit, never edits the data.
        Assert.Equal(HttpStatusCode.OK, (await EnviarAsync(HttpMethod.Put, $"/control/api/organizacoes/{org}/limite-de-unidades", financeiro, new { limite = 4, motivo = "Venda" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await EnviarAsync(HttpMethod.Put, $"/control/api/organizacoes/{org}", financeiro, new { nome = "Mudou", motivo = "x" })).StatusCode);

        // A refusal changed nothing: only the allowed acts are in the trail.
        Assert.Equal(["organizacao:criar", "organizacao:editar", "organizacao:suspender", "organizacao:definir-limite-de-unidades"], await ConsultarAsync(db.OwnerConnection, "SELECT acao FROM plataforma_auditoria WHERE objeto_id = @o AND acao <> 'organizacao:tentar' ORDER BY sequencia", ("o", org.ToString("D"))));
        Assert.Equal([nome], await DaOrganizacaoAsync(org, "SELECT nome FROM organizacoes"));
    }

    [Fact]
    public async Task An_administrator_with_a_scope_sees_and_acts_only_on_the_assigned_organizations_and_gets_404_on_the_others()
    {
        var (_, token) = await SuperAsync();
        var minha = await CriarOrganizacaoAsync(token);
        var alheia = await CriarOrganizacaoAsync(token);
        var (id, operacoes) = await AdministradorAsync("operacoes", [minha.Criada.OrganizacaoId]);
        var propria = minha.Criada.OrganizacaoId;
        var outra = alheia.Criada.OrganizacaoId;

        // The list shows only the assigned one (and counts only what is visible).
        var lista = await LerAsync<PaginaDto>(await EnviarAsync(HttpMethod.Get, "/control/api/organizacoes?tamanho=100", operacoes));
        Assert.Equal([propria], lista.Itens.Select(i => i.Id));
        Assert.Equal(1, lista.Contagens["todas"]);

        // The card, every act: 404 on the other one, the same as for an organization that does not exist.
        var inexistente = Guid.NewGuid();
        foreach (var alvo in new[] { outra, inexistente })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await EnviarAsync(HttpMethod.Get, $"/control/api/organizacoes/{alvo}", operacoes)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await EnviarAsync(HttpMethod.Put, $"/control/api/organizacoes/{alvo}", operacoes, new { nome = "Mudou", motivo = "x" })).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{alvo}/suspender", operacoes, new { motivo = "x" })).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{alvo}/reativar", operacoes, new { motivo = "x" })).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{alvo}/unidades", operacoes, new { nome = "Praia", motivo = "x" })).StatusCode);
        }

        Assert.Equal([alheia.Nome], await DaOrganizacaoAsync(outra, "SELECT nome FROM organizacoes"));
        Assert.Empty(await ConsultarAsync(db.OwnerConnection, "SELECT 1 FROM plataforma_auditoria WHERE administrador_id = @a AND objeto_id = @o", ("a", id), ("o", outra.ToString("D"))));

        // On its own organization it acts normally.
        Assert.Equal(HttpStatusCode.OK, (await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{propria}/suspender", operacoes, new { motivo = "Teste" })).StatusCode);

        // What it creates stays in its scope; reusing a key that belongs to an organization outside it is told nothing.
        var (nova, _, _) = await CriarOrganizacaoAsync(operacoes);
        Assert.Equal(HttpStatusCode.OK, (await EnviarAsync(HttpMethod.Get, $"/control/api/organizacoes/{nova.OrganizacaoId}", operacoes)).StatusCode);
        var chaveAlheia = (await ConsultarAsync(db.OperatorConnection, "SELECT chave FROM operacao_organizacoes WHERE organizacao_id = @o", ("o", outra))).Single();
        using var roubada = await EnviarAsync(HttpMethod.Post, "/control/api/organizacoes", operacoes, new { chave = chaveAlheia, nome = alheia.Nome, primeiraUnidade = "Centro", donoEmail = alheia.Email, donoNome = "Dona do Bar" });
        Assert.Equal(HttpStatusCode.Conflict, roubada.StatusCode);
        var corpo = await roubada.Content.ReadAsStringAsync();
        Assert.DoesNotContain(outra.ToString("D"), corpo, StringComparison.Ordinal);
        Assert.DoesNotContain(alheia.Nome, corpo, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_realms_do_not_mix_and_the_door_still_applies_to_the_new_routes()
    {
        var (_, token) = await SuperAsync();
        var (criada, email, _) = await CriarOrganizacaoAsync(token);
        var dono = await TokenDoDonoAsync(email, criada.CredencialTemporaria!);

        // An app token never opens the Control Tower.
        Assert.Equal(HttpStatusCode.Unauthorized, (await EnviarAsync(HttpMethod.Get, "/control/api/organizacoes", dono)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{criada.OrganizacaoId}/suspender", dono, new { motivo = "x" })).StatusCode);
        // A control token never opens the app.
        Assert.Equal(HttpStatusCode.Unauthorized, await AppAsync(HttpMethod.Get, "/unidades", token));
        Assert.Equal(HttpStatusCode.Unauthorized, await AppAsync(HttpMethod.Post, "/unidades", token, new { nome = "X" }));
        // No token and an address outside the list: the same empty 401.
        Assert.Equal(HttpStatusCode.Unauthorized, (await EnviarAsync(HttpMethod.Get, "/control/api/organizacoes", null)).StatusCode);
        using var client = db.Api.CreateClient();
        using var fora = Pedido(HttpMethod.Get, "/control/api/organizacoes", token, ip: "198.51.100.9");
        using var resposta = await client.SendAsync(fora);
        Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
        Assert.Equal(string.Empty, await resposta.Content.ReadAsStringAsync());
        // The owner of an organization has no way to set a limit on the app side: the limit is the platform's.
        Assert.Empty(await ConsultarAsync(db.AppConnection, "SELECT 1 FROM information_schema.column_privileges WHERE grantee = 'flow4tech_app' AND table_name = 'organizacoes' AND column_name = 'limite_unidades' AND privilege_type = 'UPDATE'"));
    }

    [Fact]
    public async Task The_platform_credential_does_only_what_the_acts_need_and_the_application_credential_gets_nothing_new()
    {
        // The platform role: no UPDATE on the organization row, no tenant table; only the registry, the list and the five acts.
        await Assert.ThrowsAsync<PostgresException>(() => ConsultarAsync(db.PlatformConnection, "UPDATE organizacoes SET nome = nome RETURNING 1"));
        await Assert.ThrowsAsync<PostgresException>(() => ConsultarAsync(db.PlatformConnection, "SELECT count(*) FROM contas"));
        await Assert.ThrowsAsync<PostgresException>(() => ConsultarAsync(db.PlatformConnection, "SELECT count(*) FROM auditoria_registros"));
        Assert.Equal(["False"], await ConsultarAsync(db.PlatformConnection, "SELECT plataforma_reativar_organizacao(gen_random_uuid())"));
        Assert.Single(await ConsultarAsync(db.PlatformConnection, "SELECT count(*) FROM operacao_organizacoes"));
        // The application role gets none of it: no function, no registry, no column of the organization beyond its name.
        foreach (var assinatura in new[]
        {
            "plataforma_editar_organizacao(uuid,text,text,text,text)",
            "plataforma_definir_limite_de_unidades(uuid,integer)",
            "plataforma_suspender_organizacao(uuid,timestamptz,text)",
            "plataforma_reativar_organizacao(uuid)",
            "plataforma_encerrar_organizacao(uuid,timestamptz,text)",
            "plataforma_resumo_das_organizacoes(uuid)",
        })
        {
            Assert.Equal(["False"], await ConsultarAsync(db.OwnerConnection, $"SELECT has_function_privilege('flow4tech_app', '{assinatura}', 'EXECUTE')"));
            Assert.Equal(["True"], await ConsultarAsync(db.OwnerConnection, $"SELECT has_function_privilege('flow4tech_plataforma', '{assinatura}', 'EXECUTE')"));
        }

        Assert.Equal(["False"], await ConsultarAsync(db.OwnerConnection, "SELECT has_table_privilege('flow4tech_app', 'operacao_organizacoes', 'SELECT')"));
        // The console role lost the columns of 0360 (the web host does not use it any more).
        Assert.Equal(["False"], await ConsultarAsync(db.OwnerConnection, "SELECT has_column_privilege('flow4tech_operador', 'organizacoes', 'limite_unidades', 'UPDATE')"));
    }

    [Fact]
    public async Task The_attempt_is_recorded_before_the_change_and_a_failed_act_leaves_a_failure_record_and_no_change()
    {
        var (_, token) = await SuperAsync();
        var (criada, _, _) = await CriarOrganizacaoAsync(token);
        var org = criada.OrganizacaoId;
        const string funcao = "plataforma_suspender_organizacao(uuid,timestamptz,text)";

        await ConsultarAsync(db.OwnerConnection, $"REVOKE EXECUTE ON FUNCTION {funcao} FROM flow4tech_plataforma");
        try
        {
            try
            {
                // The host may answer 500 or let the exception of the test server out: either way the act did not finish.
                using var falha = await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{org}/suspender", token, new { motivo = "Falha induzida" });
                Assert.Equal(HttpStatusCode.InternalServerError, falha.StatusCode);
            }
            catch (PostgresException)
            {
                // expected when the exception reaches the caller
            }
        }
        finally
        {
            await ConsultarAsync(db.OwnerConnection, $"GRANT EXECUTE ON FUNCTION {funcao} TO flow4tech_plataforma");
        }

        // Nothing changed, and the platform trail says what was tried and that it did not finish.
        Assert.Empty(await DaOrganizacaoAsync(org, "SELECT 1 FROM organizacoes WHERE suspensa_em IS NOT NULL"));
        Assert.Equal(
            ["organizacao:criar", "organizacao:tentar", "organizacao:falhar-ato"],
            await ConsultarAsync(db.OwnerConnection, "SELECT acao FROM plataforma_auditoria WHERE objeto_tipo = 'organizacao' AND objeto_id = @o ORDER BY sequencia", ("o", org.ToString("D"))));

        // With the grant back the same act works, and its attempt comes BEFORE its record.
        using var feito = await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{org}/suspender", token, new { motivo = "Agora vai" });
        Assert.Equal(HttpStatusCode.OK, feito.StatusCode);
        var ordem = await ConsultarAsync(db.OwnerConnection, "SELECT acao FROM plataforma_auditoria WHERE objeto_tipo = 'organizacao' AND objeto_id = @o ORDER BY sequencia", ("o", org.ToString("D")));
        Assert.Equal(["organizacao:tentar", "organizacao:suspender"], ordem.TakeLast(2));
        // The history of the card hides the attempts.
        using var ficha = await EnviarAsync(HttpMethod.Get, $"/control/api/organizacoes/{org}", token);
        Assert.DoesNotContain("organizacao:tentar", (await LerAsync<FichaDto>(ficha)).Historico.Select(e => e.Acao));
    }
}
