using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Flow4Tech.Api;
using Flow4Tech.Identidade.Application;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0288 against real PostgreSQL through the real routes (HTTP): the policy of each administrator, the request on the organization's file, the one-time code exchanged by the app, the real administrator as the actor
/// of every act, read-only refused on the server, the end of the session, the exit in the organization's trail, a suspended organization, the global switch and the cross-organization case.
/// </summary>
public sealed partial class ImpersonacaoEndpointsTests(PlataformaDatabase db) : IClassFixture<PlataformaDatabase>
{
    private const string Operador = "ana.operadora";
    private const string NovaSenha = "senha-longa-do-super-2026";
    private const string IpPermitido = "203.0.113.7";
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    private static readonly SemaphoreSlim Trava = new(1, 1);
    private static (string Email, string Token, Guid Id)? _super;

    private sealed record CriadaDto(Guid OrganizacaoId, Guid? UnidadeId, Guid? DonoId, string? CredencialTemporaria);

    private sealed record SessaoDto(string Token);

    private sealed record FaixaDto(Guid Id, string AdministradorNome, string OrganizacaoNome, string UsuarioNome, string Modo, DateTimeOffset FimEm);

    private sealed record AppSessaoDto(string AccessToken, FaixaDto? Impersonacao);

    private sealed record PedidaDto(Guid ImpersonacaoId, string Codigo, DateTimeOffset ExpiraEm, string UsuarioNome, string Modo, int? Minutos, string? UrlDoApp);

    private sealed record RecusaDto(string Codigo);

    private sealed record SituacaoDto(bool Permitido, string? Razao, bool Livre, bool PermiteEscrita, int? MinutosMaximos, bool MotivoObrigatorio, bool Desligada);

    private sealed record PoliticaDto(bool Livre, bool Padrao, bool PermiteEscrita, int MinutosMaximos, bool MotivoObrigatorio);

    [GeneratedRegex(@"^credencial-temporaria: (\S+)$", RegexOptions.Multiline)]
    private static partial Regex CredencialRegex();

    private static string NovoEmail(string prefixo) => $"{prefixo}-{Guid.NewGuid():N}@flow4.test";

    private static HttpRequestMessage Pedido(HttpMethod metodo, string caminho, string? token, object? corpo = null, bool control = true)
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
        if (control)
        {
            request.Headers.Add(IpDoTeste.Header, IpPermitido);
        }

        return request;
    }

    private async Task<HttpResponseMessage> ControlAsync(HttpMethod metodo, string caminho, string? token, object? corpo = null)
    {
        using var client = db.Api.CreateClient();
        using var request = Pedido(metodo, caminho, token, corpo);
        return await client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> AppAsync(HttpMethod metodo, string caminho, string? token, object? corpo = null)
    {
        using var client = db.Api.CreateClient();
        using var request = Pedido(metodo, caminho, token, corpo, control: false);
        return await client.SendAsync(request);
    }

    private static async Task<T> LerAsync<T>(HttpResponseMessage resposta) => (await resposta.Content.ReadFromJsonAsync<T>(Web))!;

    private async Task<(string Email, string Token, Guid Id)> SuperAsync()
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
            using var login = await ControlAsync(HttpMethod.Post, "/control/login", null, new { email, senha = credencial });
            var sessao = await LerAsync<SessaoDto>(login);
            using var nova = await ControlAsync(HttpMethod.Post, "/control/trocar-senha", sessao.Token, new { senhaAtual = credencial, novaSenha = NovaSenha });
            Assert.Equal(HttpStatusCode.OK, nova.StatusCode);
            var id = Guid.Parse((await ConsultarAsync("SELECT id FROM plataforma_administradores WHERE email = @e", ("e", email))).Single());
            _super = (email, (await LerAsync<SessaoDto>(nova)).Token, id);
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
            "INSERT INTO plataforma_administradores (id, nome, email, perfil, super_admin, ativo, senha_hash, deve_trocar_senha, versao_credencial, criado_em, escopo_restrito) VALUES (@id, 'Pessoa do Suporte', @e, @p, false, true, @h, false, 1, now(), @r)",
            ("id", id), ("e", email), ("p", perfil), ("h", hash), ("r", escopo is not null));
        foreach (var org in escopo ?? [])
        {
            await ExecutarAsync("INSERT INTO plataforma_escopo_organizacoes (administrador_id, organizacao_id, atribuida_em) VALUES (@a, @o, now())", ("a", id), ("o", org));
        }

        using var login = await ControlAsync(HttpMethod.Post, "/control/login", null, new { email, senha });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return (id, (await LerAsync<SessaoDto>(login)).Token);
    }

    private sealed record Casa(Guid Id, string Dono, Guid DonoId, string Nome);

    private async Task<Casa> OrganizacaoAsync(string superToken)
    {
        var email = NovoEmail("dono");
        var nome = "Bar " + Guid.NewGuid().ToString("N")[..8];
        using var r = await ControlAsync(HttpMethod.Post, "/control/api/organizacoes", superToken, new { chave = "chave-" + Guid.NewGuid().ToString("N")[..14], nome, primeiraUnidade = "Centro", donoEmail = email, donoNome = "Dona" });
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        var criada = await LerAsync<CriadaDto>(r);
        return new Casa(criada.OrganizacaoId, await TokenDoDonoAsync(email, criada.CredencialTemporaria!), criada.DonoId!.Value, nome);
    }

    private async Task<string> TokenDoDonoAsync(string email, string credencial)
    {
        using var temporaria = await AppAsync(HttpMethod.Post, "/login", null, new { email, senha = credencial });
        Assert.Equal(HttpStatusCode.OK, temporaria.StatusCode);
        var token = (await LerAsync<AppSessaoDto>(temporaria)).AccessToken;
        using var normal = await AppAsync(HttpMethod.Post, "/sessao/trocar-senha", token, new { senhaAtual = credencial, novaSenha = "senha-longa-do-dono-2026" });
        Assert.Equal(HttpStatusCode.OK, normal.StatusCode);
        return (await LerAsync<AppSessaoDto>(normal)).AccessToken;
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

    private static string Rota(Guid org) => $"/control/api/organizacoes/{org}/impersonacao";

    /// <summary>Asks and exchanges the code: the app session of the administrator inside the person.</summary>
    private async Task<(AppSessaoDto Sessao, PedidaDto Pedida)> EntrarAsync(string tokenDoAdministrador, Casa casa, string modo, int? minutos, string? motivo, Guid? conta = null)
    {
        using var pedido = await ControlAsync(HttpMethod.Post, Rota(casa.Id), tokenDoAdministrador, new { contaId = conta ?? casa.DonoId, modo, minutos, motivo });
        Assert.Equal(HttpStatusCode.Created, pedido.StatusCode);
        var pedida = await LerAsync<PedidaDto>(pedido);
        using var entrada = await AppAsync(HttpMethod.Post, "/impersonacao/entrar", null, new { codigo = pedida.Codigo });
        Assert.Equal(HttpStatusCode.OK, entrada.StatusCode);
        var sessao = await LerAsync<AppSessaoDto>(entrada);
        Assert.NotNull(sessao.Impersonacao);
        return (sessao, pedida);
    }

    private Task<List<string>> AuditoriaAsync(Guid org, string acao) =>
        ConsultarAsync("SELECT concat_ws('|', usuario_id, administrador_id, resultado) FROM auditoria_registros WHERE organizacao_id = @o AND acao = @a ORDER BY sequencia", ("o", org), ("a", acao));

    private Task<List<string>> TrilhaAsync(string acao, Guid org) =>
        ConsultarAsync("SELECT concat_ws('|', administrador_id, resultado) FROM plataforma_auditoria WHERE acao = @a AND objeto_id = @o ORDER BY sequencia", ("a", acao), ("o", org.ToString("D")));

    private async Task<HttpStatusCode> ComoOAppAsync(string token) => (await AppAsync(HttpMethod.Get, "/unidades", token)).StatusCode;

    // ---- the super admin: free, and every act is the administrator's ----

    [Fact]
    public async Task R9_Impersonacao_The_super_admin_enters_with_no_reason_and_no_time_limit_and_the_act_is_the_real_administrators_with_the_person_as_context()
    {
        var (_, superToken, superId) = await SuperAsync();
        var casa = await OrganizacaoAsync(superToken);

        var (sessao, pedida) = await EntrarAsync(superToken, casa, "escrita", null, null);

        Assert.Equal("escrita", sessao.Impersonacao!.Modo);
        Assert.Equal(casa.Nome, sessao.Impersonacao.OrganizacaoNome);
        Assert.Equal("Dona", sessao.Impersonacao.UsuarioNome);
        Assert.Equal("Super Admin", sessao.Impersonacao.AdministradorNome);
        Assert.Equal("Dona", pedida.UsuarioNome);
        using var escrita = await AppAsync(HttpMethod.Post, "/cardapio/categorias", sessao.AccessToken, new { nome = "Bebidas" });
        Assert.Equal(HttpStatusCode.Created, escrita.StatusCode);
        var categoria = await AuditoriaAsync(casa.Id, "categoria:criar");
        Assert.Equal($"{casa.DonoId}|{superId}|sucesso", Assert.Single(categoria));
        // The same fact in the organization's trail, with the administrator, and on the platform's.
        Assert.Equal($"{casa.DonoId}|{superId}|sucesso", Assert.Single(await AuditoriaAsync(casa.Id, "impersonacao:conceder")));
        Assert.Equal($"{casa.DonoId}|{superId}|sucesso", Assert.Single(await AuditoriaAsync(casa.Id, "impersonacao:entrar")));
        Assert.Equal($"{superId}|sucesso", Assert.Single(await TrilhaAsync("impersonacao:pedir", casa.Id)));
        Assert.Equal($"{superId}|sucesso", Assert.Single(await TrilhaAsync("impersonacao:entrada", casa.Id)));
        // An ordinary act of the owner carries no administrator.
        using var propria = await AppAsync(HttpMethod.Post, "/cardapio/categorias", casa.Dono, new { nome = "Pratos" });
        Assert.Equal(HttpStatusCode.Created, propria.StatusCode);
        Assert.Equal(2, (await AuditoriaAsync(casa.Id, "categoria:criar")).Count);
        Assert.Contains(await AuditoriaAsync(casa.Id, "categoria:criar"), l => l == $"{casa.DonoId}|sucesso");
    }

    [Fact]
    public async Task The_chain_of_the_organization_audit_still_verifies_with_the_administrator_in_the_records()
    {
        var (_, superToken, _) = await SuperAsync();
        var casa = await OrganizacaoAsync(superToken);
        var (sessao, _) = await EntrarAsync(superToken, casa, "escrita", 30, null);
        using var escrita = await AppAsync(HttpMethod.Post, "/cardapio/categorias", sessao.AccessToken, new { nome = "Sobremesas" });
        Assert.Equal(HttpStatusCode.Created, escrita.StatusCode);

        var verificador = db.Api.Services.GetRequiredService<Flow4Tech.Infrastructure.Audit.AuditChainVerifier>();
        var resultado = await verificador.VerifyAsync(Flow4Tech.Kernel.OrganizationContext.WithoutUnit(casa.Id));

        Assert.True(resultado.IsValid, "the chain with administrator-attributed records must verify");
        Assert.True(resultado.Records > 3);
    }

    // ---- read-only is the server's refusal ----

    [Fact]
    public async Task R9_Impersonacao_A_read_only_impersonation_reads_but_every_write_is_refused_on_the_server_and_ending_it_ends_the_session()
    {
        var (_, superToken, _) = await SuperAsync();
        var casa = await OrganizacaoAsync(superToken);
        var (suporteId, suporteToken) = await AdministradorAsync("suporte");
        await ExecutarAsync("UPDATE plataforma_administradores SET escopo_restrito = true WHERE id = @a", ("a", suporteId));
        await ExecutarAsync("INSERT INTO plataforma_escopo_organizacoes (administrador_id, organizacao_id, atribuida_em) VALUES (@a, @o, now())", ("a", suporteId), ("o", casa.Id));

        var (sessao, _) = await EntrarAsync(suporteToken, casa, "leitura", 15, "Cliente ligou com duvida no cardapio");

        Assert.Equal(HttpStatusCode.OK, await ComoOAppAsync(sessao.AccessToken));
        foreach (var (metodo, rota, corpo) in new (HttpMethod, string, object?)[]
                 {
                     (HttpMethod.Post, "/cardapio/categorias", new { nome = "Nao pode" }),
                     (HttpMethod.Put, "/cardapio/categorias/" + Guid.NewGuid(), new { nome = "x", ativa = true, versao = 1 }),
                     (HttpMethod.Post, "/financeiro/categorias", new { nome = "Nao pode" }),
                 })
        {
            using var recusada = await AppAsync(metodo, rota, sessao.AccessToken, corpo);
            Assert.Equal(HttpStatusCode.Forbidden, recusada.StatusCode);
            Assert.Equal("impersonacao-somente-leitura", (await LerAsync<RecusaDto>(recusada)).Codigo);
        }

        Assert.Empty(await ConsultarAsync("SELECT 1 FROM categorias WHERE organizacao_id = @o AND nome = 'Nao pode'", ("o", casa.Id)));
        Assert.Empty(await AuditoriaAsync(casa.Id, "categoria:criar"));
        // The session ends by the route that ends it, which is a POST but is allowed in read-only mode.
        using var encerrar = await AppAsync(HttpMethod.Post, "/impersonacao/encerrar", sessao.AccessToken);
        Assert.Equal(HttpStatusCode.NoContent, encerrar.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, await ComoOAppAsync(sessao.AccessToken));
        Assert.Equal($"{casa.DonoId}|{suporteId}|sucesso", Assert.Single(await AuditoriaAsync(casa.Id, "impersonacao:encerrar")));
        Assert.Equal($"{suporteId}|sucesso", Assert.Single(await TrilhaAsync("impersonacao:saida", casa.Id)));
        // The owner's own session is untouched by it.
        Assert.Equal(HttpStatusCode.OK, await ComoOAppAsync(casa.Dono));
        using var semImpersonar = await AppAsync(HttpMethod.Post, "/impersonacao/encerrar", casa.Dono);
        Assert.Equal(HttpStatusCode.NotFound, semImpersonar.StatusCode);
    }

    [Fact]
    public async Task No_impersonation_reaches_the_routes_that_hand_out_or_change_a_credential_even_with_write_mode()
    {
        var (_, superToken, _) = await SuperAsync();
        var casa = await OrganizacaoAsync(superToken);
        var (sessao, _) = await EntrarAsync(superToken, casa, "escrita", 30, null);

        using var trocar = await AppAsync(HttpMethod.Post, "/sessao/trocar-senha", sessao.AccessToken, new { senhaAtual = "x", novaSenha = "y" });
        using var redefinir = await AppAsync(HttpMethod.Post, $"/contas/{casa.DonoId}/redefinir-acesso", sessao.AccessToken);
        using var google = await AppAsync(HttpMethod.Post, "/conta/google/vinculo", sessao.AccessToken, new { senhaAtual = "x" });

        foreach (var r in new[] { trocar, redefinir, google })
        {
            Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
            Assert.Equal("impersonacao-sem-credenciais", (await LerAsync<RecusaDto>(r)).Codigo);
        }
    }

    [Fact]
    public async Task No_impersonation_sees_or_changes_the_assistant_configuration_even_with_write_mode()
    {
        var (_, superToken, _) = await SuperAsync();
        var casa = await OrganizacaoAsync(superToken);
        using var ligar = await ControlAsync(HttpMethod.Put, "/control/api/funcionalidades", superToken, new { funcionalidade = "assistente", organizacaoAlvo = casa.Id, ligada = true, motivo = "liberado para o teste" });
        Assert.Equal(HttpStatusCode.OK, ligar.StatusCode);
        var (sessao, _) = await EntrarAsync(superToken, casa, "escrita", 30, null);

        using var suporte = db.Api.CreateClient();
        suporte.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sessao.AccessToken);
        foreach (var r in await AssistenteEndpointsTests.TodasAsRotasAsync(suporte))
        {
            using (r)
            {
                Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
                Assert.Equal("impersonacao-sem-credenciais", (await LerAsync<RecusaDto>(r)).Codigo);
            }
        }

        // The owner, on their own session, gets in.
        using var dono = await AppAsync(HttpMethod.Get, "/assistente/configuracao", casa.Dono);
        Assert.Equal(HttpStatusCode.OK, dono.StatusCode);
    }

    // ---- the session ends on its own ----

    [Fact]
    public async Task R9_Impersonacao_The_session_ends_at_the_limit_and_the_exit_is_recorded_for_the_organization()
    {
        var (_, superToken, superId) = await SuperAsync();
        var casa = await OrganizacaoAsync(superToken);
        var (sessao, _) = await EntrarAsync(superToken, casa, "leitura", 20, null);
        var linha = (await ConsultarAsync("SELECT concat_ws('|', extract(epoch FROM expira_em - criada_em)::int, extract(epoch FROM expira_inatividade_em - criada_em)::int) FROM sessoes WHERE organizacao_id = @o AND impersonacao_id IS NOT NULL", ("o", casa.Id))).Single();
        Assert.Equal("1200|1200", linha);
        Assert.Equal(HttpStatusCode.OK, await ComoOAppAsync(sessao.AccessToken));

        await ExecutarAsync("UPDATE sessoes SET expira_em = now() - interval '1 second', expira_inatividade_em = now() - interval '1 second' WHERE organizacao_id = @o AND impersonacao_id IS NOT NULL", ("o", casa.Id));

        Assert.Equal(HttpStatusCode.Unauthorized, await ComoOAppAsync(sessao.AccessToken));
        var saida = Assert.Single(await AuditoriaAsync(casa.Id, "impersonacao:encerrar"));
        Assert.Equal($"{casa.DonoId}|{superId}|sucesso", saida);
        Assert.Equal("tempo", (await ConsultarAsync("SELECT encerrada_por FROM impersonacoes WHERE organizacao_id = @o", ("o", casa.Id))).Single());
    }

    // ---- the policy, on the server ----

    [Fact]
    public async Task R9_Impersonacao_A_request_outside_the_policy_is_refused_by_mode_time_reason_and_organization_and_the_super_admin_widens_the_policy()
    {
        var (_, superToken, superId) = await SuperAsync();
        var casa = await OrganizacaoAsync(superToken);
        var fora = await OrganizacaoAsync(superToken);
        var (suporteId, suporteToken) = await AdministradorAsync("suporte", [casa.Id]);

        // Default policy: read only, 30 minutes, reason mandatory.
        var padrao = await LerAsync<PoliticaDto>(await ControlAsync(HttpMethod.Get, $"/control/api/administradores/{suporteId}/politica-de-impersonacao", superToken));
        Assert.Equal(new PoliticaDto(false, true, false, 30, true), padrao);
        using var situacao = await ControlAsync(HttpMethod.Get, Rota(casa.Id), suporteToken);
        Assert.Equal(new SituacaoDto(true, null, false, false, 30, true, false), await LerAsync<SituacaoDto>(situacao));

        async Task<(HttpStatusCode, string?)> PedirAsync(object corpo)
        {
            using var r = await ControlAsync(HttpMethod.Post, Rota(casa.Id), suporteToken, corpo);
            return (r.StatusCode, r.StatusCode == HttpStatusCode.Created ? null : (await LerAsync<RecusaDto>(r)).Codigo);
        }

        Assert.Equal((HttpStatusCode.Forbidden, "modo-nao-permitido"), await PedirAsync(new { contaId = casa.DonoId, modo = "escrita", minutos = 10, motivo = "Ajustar o cardapio" }));
        Assert.Equal((HttpStatusCode.Forbidden, "tempo-excedido"), await PedirAsync(new { contaId = casa.DonoId, modo = "leitura", minutos = 31, motivo = "Ver o caixa" }));
        Assert.Equal((HttpStatusCode.Forbidden, "tempo-excedido"), await PedirAsync(new { contaId = casa.DonoId, modo = "leitura", motivo = "Ver o caixa" }));
        Assert.Equal((HttpStatusCode.Forbidden, "motivo-obrigatorio"), await PedirAsync(new { contaId = casa.DonoId, modo = "leitura", minutos = 10, motivo = "   " }));
        Assert.Equal((HttpStatusCode.BadRequest, "invalido"), await PedirAsync(new { contaId = casa.DonoId, modo = "root", minutos = 10, motivo = "Ver o caixa" }));
        Assert.Equal((HttpStatusCode.BadRequest, "invalido"), await PedirAsync(new { contaId = casa.DonoId, modo = "leitura", minutos = 0, motivo = "Ver o caixa" }));
        // Outside the scope: the same 404 as an organization that does not exist.
        using var foraDoEscopo = await ControlAsync(HttpMethod.Post, Rota(fora.Id), suporteToken, new { contaId = fora.DonoId, modo = "leitura", minutos = 10, motivo = "Ver o caixa" });
        using var inexistente = await ControlAsync(HttpMethod.Post, Rota(Guid.NewGuid()), suporteToken, new { contaId = fora.DonoId, modo = "leitura", minutos = 10, motivo = "Ver o caixa" });
        Assert.Equal(HttpStatusCode.NotFound, foraDoEscopo.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, inexistente.StatusCode);
        Assert.Empty(await ConsultarAsync("SELECT 1 FROM impersonacoes WHERE organizacao_id = @o", ("o", fora.Id)));
        Assert.Equal(6, (await TrilhaAsync("impersonacao:negar", casa.Id)).Count);
        Assert.All(await TrilhaAsync("impersonacao:negar", casa.Id), l => Assert.Equal($"{suporteId}|negado", l));
        Assert.Equal((HttpStatusCode.Created, null), await PedirAsync(new { contaId = casa.DonoId, modo = "leitura", minutos = 30, motivo = "Ver o caixa" }));

        // Only the super admin sets it, and the super admin has none.
        using var poSuporte = await ControlAsync(HttpMethod.Put, $"/control/api/administradores/{suporteId}/politica-de-impersonacao", suporteToken, new { permiteEscrita = true, minutosMaximos = 90, motivoObrigatorio = false });
        Assert.Equal(HttpStatusCode.Forbidden, poSuporte.StatusCode);
        using var doSuper = await ControlAsync(HttpMethod.Put, $"/control/api/administradores/{superId}/politica-de-impersonacao", superToken, new { permiteEscrita = true, minutosMaximos = 90, motivoObrigatorio = false });
        Assert.Equal(HttpStatusCode.Conflict, doSuper.StatusCode);
        using var invalida = await ControlAsync(HttpMethod.Put, $"/control/api/administradores/{suporteId}/politica-de-impersonacao", superToken, new { permiteEscrita = true, minutosMaximos = 5000, motivoObrigatorio = false });
        Assert.Equal(HttpStatusCode.BadRequest, invalida.StatusCode);
        using var nova = await ControlAsync(HttpMethod.Put, $"/control/api/administradores/{suporteId}/politica-de-impersonacao", superToken, new { permiteEscrita = true, minutosMaximos = 90, motivoObrigatorio = false });
        Assert.Equal(new PoliticaDto(false, false, true, 90, false), await LerAsync<PoliticaDto>(nova));
        Assert.Equal((HttpStatusCode.Created, null), await PedirAsync(new { contaId = casa.DonoId, modo = "escrita", minutos = 90 }));
        Assert.Equal((HttpStatusCode.Forbidden, "tempo-excedido"), await PedirAsync(new { contaId = casa.DonoId, modo = "escrita", minutos = 91 }));
        var politica = Assert.Single(await ConsultarAsync("SELECT concat_ws('|', antes, depois) FROM plataforma_auditoria WHERE acao = 'administrador:politica-impersonacao' AND objeto_id = @a", ("a", suporteId.ToString("D"))));
        Assert.Contains("\"minutosMaximos\":30", politica, StringComparison.Ordinal);
        Assert.Contains("\"minutosMaximos\":90", politica, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Only_a_profile_with_the_impersonation_permission_asks_and_a_session_of_the_wrong_realm_is_refused()
    {
        var (_, superToken, _) = await SuperAsync();
        var casa = await OrganizacaoAsync(superToken);
        var (_, financeiro) = await AdministradorAsync("financeiro");

        using var semPermissao = await ControlAsync(HttpMethod.Post, Rota(casa.Id), financeiro, new { contaId = casa.DonoId, modo = "leitura", minutos = 5, motivo = "Ver o caixa" });
        using var semSessao = await ControlAsync(HttpMethod.Post, Rota(casa.Id), null, new { contaId = casa.DonoId, modo = "leitura", minutos = 5, motivo = "Ver o caixa" });
        using var tokenDoApp = await ControlAsync(HttpMethod.Post, Rota(casa.Id), casa.Dono, new { contaId = casa.DonoId, modo = "leitura", minutos = 5, motivo = "Ver o caixa" });

        Assert.Equal(HttpStatusCode.Forbidden, semPermissao.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, semSessao.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, tokenDoApp.StatusCode);
        Assert.Empty(await ConsultarAsync("SELECT 1 FROM impersonacoes WHERE organizacao_id = @o", ("o", casa.Id)));
    }

    // ---- any state of the organization ----

    [Fact]
    public async Task An_impersonation_works_with_the_organization_suspended_while_the_owners_own_session_is_refused()
    {
        var (_, superToken, _) = await SuperAsync();
        var casa = await OrganizacaoAsync(superToken);
        using var suspender = await ControlAsync(HttpMethod.Post, $"/control/api/organizacoes/{casa.Id}/suspender", superToken, new { motivo = "Pagamento atrasado" });
        Assert.Equal(HttpStatusCode.OK, suspender.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, await ComoOAppAsync(casa.Dono));

        var (sessao, _) = await EntrarAsync(superToken, casa, "leitura", 10, null);

        Assert.Equal(HttpStatusCode.OK, await ComoOAppAsync(sessao.AccessToken));
        Assert.Single(await AuditoriaAsync(casa.Id, "impersonacao:entrar"));
        Assert.Equal(HttpStatusCode.Unauthorized, await ComoOAppAsync(casa.Dono));
    }

    [Theory]
    [InlineData("/suspender", "leitura", "suspensa")]
    [InlineData("/suspender", "nenhum", "suspensa")]
    [InlineData("/bloquear", null, "bloqueada")]
    public async Task R9_Impersonacao_An_impersonation_works_in_a_suspended_or_blocked_subscription_reading_only_and_still_without_exports(string ato, string? modo, string estado)
    {
        var (_, superToken, _) = await SuperAsync();
        var casa = await OrganizacaoAsync(superToken);
        using var mudar = await ControlAsync(HttpMethod.Post, $"/control/api/organizacoes/{casa.Id}/assinatura{ato}", superToken, new { modo, motivo = "Cobranca em aberto" });
        Assert.Equal(HttpStatusCode.OK, mudar.StatusCode);
        if (modo != "leitura")
        {
            Assert.Equal(HttpStatusCode.Forbidden, await ComoOAppAsync(casa.Dono));
        }

        // Write mode: the subscription, not the impersonation, still refuses the writes; reading passes even where the owner reaches nothing.
        var (sessao, _) = await EntrarAsync(superToken, casa, "escrita", 30, null);

        Assert.Equal(HttpStatusCode.OK, await ComoOAppAsync(sessao.AccessToken));
        using var escrita = await AppAsync(HttpMethod.Post, "/cardapio/categorias", sessao.AccessToken, new { nome = "Nao pode" });
        Assert.Equal(HttpStatusCode.Forbidden, escrita.StatusCode);
        Assert.Equal("assinatura-somente-leitura", (await LerAsync<RecusaDto>(escrita)).Codigo);
        Assert.Empty(await ConsultarAsync("SELECT 1 FROM categorias WHERE organizacao_id = @o AND nome = 'Nao pode'", ("o", casa.Id)));

        // The exports stay closed to an impersonation in every state, by the impersonation's own code.
        using var exportar = await AppAsync(HttpMethod.Get, "/relatorios/exportar?relatorio=vendas-por-produto", sessao.AccessToken);
        Assert.Equal(HttpStatusCode.Forbidden, exportar.StatusCode);
        Assert.Equal("impersonacao-sem-credenciais", (await LerAsync<RecusaDto>(exportar)).Codigo);

        // Ending it is a write the subscription lets through.
        using var encerrar = await AppAsync(HttpMethod.Post, "/impersonacao/encerrar", sessao.AccessToken);
        Assert.Equal(HttpStatusCode.NoContent, encerrar.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, await ComoOAppAsync(sessao.AccessToken));
        Assert.Equal(estado, Assert.Single(await ConsultarAsync("SELECT assinatura_estado FROM organizacoes WHERE id = @o", ("o", casa.Id))));
    }

    // ---- the one-time code ----

    [Fact]
    public async Task The_code_works_once_stays_inside_its_organization_and_never_reaches_a_trail()
    {
        var (_, superToken, _) = await SuperAsync();
        var a = await OrganizacaoAsync(superToken);
        var b = await OrganizacaoAsync(superToken);
        using var pedido = await ControlAsync(HttpMethod.Post, Rota(a.Id), superToken, new { contaId = a.DonoId, modo = "leitura", minutos = 10 });
        var pedida = await LerAsync<PedidaDto>(pedido);
        Assert.StartsWith("i1." + a.Id.ToString("N"), pedida.Codigo, StringComparison.Ordinal);

        // The code of A carrying the locator of B finds nothing.
        var emOutraOrg = "i1." + b.Id.ToString("N") + "." + pedida.Codigo[^43..];
        using var cruzado = await AppAsync(HttpMethod.Post, "/impersonacao/entrar", null, new { codigo = emOutraOrg });
        using var lixo = await AppAsync(HttpMethod.Post, "/impersonacao/entrar", null, new { codigo = "i1.xyz" });
        using var semCsrf = new HttpRequestMessage(HttpMethod.Post, new Uri("/impersonacao/entrar", UriKind.Relative)) { Content = JsonContent.Create(new { codigo = pedida.Codigo }) };
        using var clienteSemCsrf = db.Api.CreateClient();
        using var recusadaPorCsrf = await clienteSemCsrf.SendAsync(semCsrf);
        Assert.Equal(HttpStatusCode.Unauthorized, cruzado.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, lixo.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, recusadaPorCsrf.StatusCode);

        using var primeira = await AppAsync(HttpMethod.Post, "/impersonacao/entrar", null, new { codigo = pedida.Codigo });
        using var segunda = await AppAsync(HttpMethod.Post, "/impersonacao/entrar", null, new { codigo = pedida.Codigo });
        Assert.Equal(HttpStatusCode.OK, primeira.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, segunda.StatusCode);
        var sessao = await LerAsync<AppSessaoDto>(primeira);
        Assert.Equal(a.Nome, sessao.Impersonacao!.OrganizacaoNome);
        // The session reads only organization A: the same call answers A's data.
        using var unidades = await AppAsync(HttpMethod.Get, "/unidades", sessao.AccessToken);
        Assert.Contains("Centro", await unidades.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        // B has no trace of A's impersonation.
        Assert.Empty(await AuditoriaAsync(b.Id, "impersonacao:entrar"));
        Assert.Empty(await ConsultarAsync("SELECT 1 FROM sessoes WHERE organizacao_id = @o AND impersonacao_id IS NOT NULL", ("o", b.Id)));
        // The code (and its hash) is in no trail: only the id of the impersonation is.
        var segredo = pedida.Codigo[^43..];
        Assert.Empty(await ConsultarAsync("SELECT 1 FROM plataforma_auditoria WHERE depois::text LIKE '%' || @s || '%' OR antes::text LIKE '%' || @s || '%'", ("s", segredo)));
        Assert.Empty(await ConsultarAsync("SELECT 1 FROM auditoria_registros WHERE organizacao_id = @o AND (depois::text LIKE '%' || @s || '%' OR antes::text LIKE '%' || @s || '%')", ("o", a.Id), ("s", segredo)));
    }

    [Fact]
    public async Task R9_Impersonacao_A_person_of_another_organization_or_an_inactive_one_cannot_be_impersonated()
    {
        var (_, superToken, _) = await SuperAsync();
        var a = await OrganizacaoAsync(superToken);
        var b = await OrganizacaoAsync(superToken);

        using var cruzada = await ControlAsync(HttpMethod.Post, Rota(a.Id), superToken, new { contaId = b.DonoId, modo = "leitura", minutos = 10 });
        using var inexistente = await ControlAsync(HttpMethod.Post, Rota(a.Id), superToken, new { contaId = Guid.NewGuid(), modo = "leitura", minutos = 10 });
        using var semConta = await ControlAsync(HttpMethod.Post, Rota(a.Id), superToken, new { modo = "leitura", minutos = 10 });
        Assert.Equal(HttpStatusCode.NotFound, cruzada.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, inexistente.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, semConta.StatusCode);
        Assert.Empty(await ConsultarAsync("SELECT 1 FROM impersonacoes WHERE organizacao_id = @o", ("o", a.Id)));

        await ExecutarAsync("UPDATE contas SET ativa = false, desativada_em = now() WHERE organizacao_id = @o AND id = @c", ("o", a.Id), ("c", a.DonoId));
        using var inativa = await ControlAsync(HttpMethod.Post, Rota(a.Id), superToken, new { contaId = a.DonoId, modo = "leitura", minutos = 10 });
        Assert.Equal(HttpStatusCode.Conflict, inativa.StatusCode);
        Assert.Equal("conta-inativa", (await LerAsync<RecusaDto>(inativa)).Codigo);
    }

    // ---- the platform trail comes first ----

    [Fact]
    public async Task A_failure_after_the_attempt_leaves_tentar_and_falhar_ato_on_the_platform_trail_and_no_session()
    {
        var (_, superToken, _) = await SuperAsync();
        var casa = await OrganizacaoAsync(superToken);
        using var pedido = await ControlAsync(HttpMethod.Post, Rota(casa.Id), superToken, new { contaId = casa.DonoId, modo = "leitura", minutos = 10 });
        var pedida = await LerAsync<PedidaDto>(pedido);

        // The failure is induced INSIDE the organization's unit of work, after the attempt was committed on the platform trail.
        await ExecutarAsync("CREATE OR REPLACE FUNCTION falha_impersonada() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN IF NEW.impersonacao_id IS NOT NULL THEN RAISE EXCEPTION 'falha induzida'; END IF; RETURN NEW; END $$");
        await ExecutarAsync("CREATE TRIGGER falha_impersonada BEFORE INSERT ON sessoes FOR EACH ROW EXECUTE FUNCTION falha_impersonada()");
        try
        {
            try
            {
                using var entrada = await AppAsync(HttpMethod.Post, "/impersonacao/entrar", null, new { codigo = pedida.Codigo });
                Assert.Equal(HttpStatusCode.InternalServerError, entrada.StatusCode);
            }
            catch (Exception ex) when (ex is System.Data.Common.DbException or InvalidOperationException)
            {
                Assert.Contains("falha induzida", ex.ToString(), StringComparison.Ordinal);
            }
        }
        finally
        {
            await ExecutarAsync("DROP TRIGGER falha_impersonada ON sessoes");
        }

        var rastro = await ConsultarAsync(
            "SELECT acao FROM plataforma_auditoria WHERE objeto_id = @o AND acao IN ('organizacao:tentar', 'organizacao:falhar-ato') AND depois LIKE '%impersonacao:entrada%' ORDER BY sequencia",
            ("o", casa.Id.ToString("D")));
        Assert.Equal(["organizacao:tentar", "organizacao:falhar-ato"], rastro);
        Assert.Empty(await TrilhaAsync("impersonacao:entrada", casa.Id));
        Assert.Equal("0", (await ConsultarAsync("SELECT count(*) FROM sessoes WHERE impersonacao_id IS NOT NULL AND organizacao_id = @o", ("o", casa.Id))).Single());
        Assert.Equal("0", (await ConsultarAsync("SELECT count(*) FROM impersonacoes WHERE organizacao_id = @o AND entrada_em IS NOT NULL", ("o", casa.Id))).Single());
    }

    [Fact]
    public async Task The_exit_is_attempted_before_it_is_done_and_both_are_on_the_platform_trail()
    {
        var (_, superToken, _) = await SuperAsync();
        var casa = await OrganizacaoAsync(superToken);
        var (sessao, _) = await EntrarAsync(superToken, casa, "leitura", 10, null);
        Assert.Equal(["organizacao:tentar"], await ConsultarAsync("SELECT acao FROM plataforma_auditoria WHERE objeto_id = @o AND acao = 'organizacao:tentar' AND depois LIKE '%impersonacao:entrada%'", ("o", casa.Id.ToString("D"))));

        using var encerrar = await AppAsync(HttpMethod.Post, "/impersonacao/encerrar", sessao.AccessToken);
        Assert.Equal(HttpStatusCode.NoContent, encerrar.StatusCode);

        var saida = await ConsultarAsync("SELECT acao FROM plataforma_auditoria WHERE objeto_id = @o AND (acao = 'impersonacao:saida' OR (acao = 'organizacao:tentar' AND depois LIKE '%impersonacao:saida%')) ORDER BY sequencia", ("o", casa.Id.ToString("D")));
        Assert.Equal(["organizacao:tentar", "impersonacao:saida"], saida);
    }

    // ---- review findings: every way out closes the impersonation, exports stay with the customer, the refusal is recorded ----

    [Fact]
    public async Task Logout_by_the_refresh_cookie_closes_the_impersonation_and_records_the_exit_with_the_administrator()
    {
        var (_, superToken, superId) = await SuperAsync();
        var casa = await OrganizacaoAsync(superToken);
        using var pedido = await ControlAsync(HttpMethod.Post, Rota(casa.Id), superToken, new { contaId = casa.DonoId, modo = "leitura", minutos = 10 });
        var pedida = await LerAsync<PedidaDto>(pedido);
        using var entrada = await AppAsync(HttpMethod.Post, "/impersonacao/entrar", null, new { codigo = pedida.Codigo });
        var cookie = entrada.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("__Host-f4t_refresh=", StringComparison.Ordinal)).Split(';')[0];

        using var client = db.Api.CreateClient();
        using var saida = new HttpRequestMessage(HttpMethod.Post, "/logout");
        saida.Headers.Add("Cookie", cookie);
        saida.Headers.Add("X-F4T-Csrf", "1");
        using var resposta = await client.SendAsync(saida);
        Assert.True(resposta.IsSuccessStatusCode, resposta.StatusCode.ToString());

        Assert.Equal("administrador", Assert.Single(await ConsultarAsync("SELECT encerrada_por FROM impersonacoes WHERE organizacao_id = @o", ("o", casa.Id))));
        Assert.Equal($"{casa.DonoId}|{superId}|sucesso", Assert.Single(await AuditoriaAsync(casa.Id, "impersonacao:encerrar")));
        Assert.Equal($"{casa.DonoId}|{superId}|sucesso", Assert.Single(await AuditoriaAsync(casa.Id, "sessao:encerrar")));
        Assert.Equal($"{superId}|sucesso", Assert.Single(await TrilhaAsync("impersonacao:saida", casa.Id)));
    }

    [Fact]
    public async Task The_owner_revoking_the_impersonated_session_ends_the_impersonation_on_both_trails()
    {
        var (_, superToken, superId) = await SuperAsync();
        var casa = await OrganizacaoAsync(superToken);
        await EntrarAsync(superToken, casa, "leitura", 10, null);
        var sessaoId = Guid.Parse(Assert.Single(await ConsultarAsync("SELECT id FROM sessoes WHERE organizacao_id = @o AND impersonacao_id IS NOT NULL", ("o", casa.Id))));

        using var revogar = await AppAsync(HttpMethod.Post, $"/sessoes/{sessaoId}/revogar", casa.Dono);
        Assert.Equal(HttpStatusCode.NoContent, revogar.StatusCode);

        Assert.Equal("revogada", Assert.Single(await ConsultarAsync("SELECT encerrada_por FROM impersonacoes WHERE organizacao_id = @o", ("o", casa.Id))));
        Assert.Equal($"{casa.DonoId}|{superId}|sucesso", Assert.Single(await AuditoriaAsync(casa.Id, "impersonacao:encerrar")));
        Assert.Equal($"{superId}|sucesso", Assert.Single(await TrilhaAsync("impersonacao:saida", casa.Id)));
    }

    [Fact]
    public async Task The_operator_revoking_every_session_of_the_account_ends_the_impersonation()
    {
        var (_, superToken, superId) = await SuperAsync();
        var casa = await OrganizacaoAsync(superToken);
        await EntrarAsync(superToken, casa, "leitura", 10, null);

        await using var scope = db.Api.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<Flow4Tech.Identidade.Application.OperacaoDeSessoes>().RevogarDaContaAsync(casa.Id, casa.DonoId, "operador-teste");

        Assert.Equal("revogada", Assert.Single(await ConsultarAsync("SELECT encerrada_por FROM impersonacoes WHERE organizacao_id = @o", ("o", casa.Id))));
        Assert.Equal($"{superId}|sucesso", Assert.Single(await TrilhaAsync("impersonacao:saida", casa.Id)));
    }

    [Fact]
    public async Task The_csv_exports_and_the_attachment_download_are_refused_in_every_mode_and_the_refusal_is_recorded()
    {
        var (_, superToken, superId) = await SuperAsync();
        var casa = await OrganizacaoAsync(superToken);
        var (sessao, _) = await EntrarAsync(superToken, casa, "escrita", 10, null);

        foreach (var rota in new[] { "/relatorios/exportar?relatorio=vendas", "/relatorios/exportar-vendas", $"/financeiro/contas-a-pagar/{Guid.NewGuid()}/anexos/{Guid.NewGuid()}" })
        {
            using var recusada = await AppAsync(HttpMethod.Get, rota, sessao.AccessToken);
            Assert.Equal(HttpStatusCode.Forbidden, recusada.StatusCode);
            Assert.Equal("impersonacao-sem-credenciais", (await LerAsync<RecusaDto>(recusada)).Codigo);
        }

        Assert.Equal(3, (await AuditoriaAsync(casa.Id, "acesso:negar")).Count);
        Assert.All(await AuditoriaAsync(casa.Id, "acesso:negar"), l => Assert.Equal($"{casa.DonoId}|{superId}|negado", l));
    }

    [Fact]
    public async Task A_read_only_refusal_is_recorded_as_denied_with_the_administrator_and_the_unit_switch_still_works()
    {
        var (_, superToken, superId) = await SuperAsync();
        var casa = await OrganizacaoAsync(superToken);
        var segunda = Guid.NewGuid();
        await ExecutarAsync("INSERT INTO unidades (id, organizacao_id, nome) VALUES (@u, @o, 'Segunda')", ("u", segunda), ("o", casa.Id));
        await ExecutarAsync("INSERT INTO usuario_unidades (organizacao_id, usuario_id, unidade_id) VALUES (@o, @c, @u)", ("o", casa.Id), ("c", casa.DonoId), ("u", segunda));
        var (sessao, _) = await EntrarAsync(superToken, casa, "leitura", 10, null);

        using var escrita = await AppAsync(HttpMethod.Post, "/cardapio/categorias", sessao.AccessToken, new { nome = "Nao pode" });
        Assert.Equal(HttpStatusCode.Forbidden, escrita.StatusCode);
        Assert.Equal($"{casa.DonoId}|{superId}|negado", Assert.Single(await AuditoriaAsync(casa.Id, "acesso:negar")));

        using var troca = await AppAsync(HttpMethod.Post, "/sessao/unidade-ativa", sessao.AccessToken, new { unidadeDestinoId = segunda });
        Assert.Equal(HttpStatusCode.OK, troca.StatusCode);
    }

    // ---- the global switch ----

    [Fact]
    public async Task R9_Emergencia_The_global_switch_refuses_new_requests_and_codes_and_ends_the_open_sessions_in_every_organization()
    {
        var (_, superToken, superId) = await SuperAsync();
        var a = await OrganizacaoAsync(superToken);
        var b = await OrganizacaoAsync(superToken);
        var (sessaoA, _) = await EntrarAsync(superToken, a, "leitura", 10, null);
        var (sessaoB, _) = await EntrarAsync(superToken, b, "escrita", 10, null);
        using var guardado = await ControlAsync(HttpMethod.Post, Rota(a.Id), superToken, new { contaId = a.DonoId, modo = "leitura", minutos = 10 });
        var codigoNaoUsado = (await LerAsync<PedidaDto>(guardado)).Codigo;
        Assert.Equal(HttpStatusCode.OK, await ComoOAppAsync(sessaoA.AccessToken));
        Assert.Equal(HttpStatusCode.OK, await ComoOAppAsync(sessaoB.AccessToken));

        using var desligar = await ControlAsync(HttpMethod.Put, "/control/api/operacao/emergencia/impersonacao", superToken, new { desligada = true, motivo = "Suspeita de abuso de acesso", confirmacao = "CONFIRMAR" });
        Assert.Equal(HttpStatusCode.OK, desligar.StatusCode);
        try
        {
            Assert.Equal(HttpStatusCode.Unauthorized, await ComoOAppAsync(sessaoA.AccessToken));
            Assert.Equal(HttpStatusCode.Unauthorized, await ComoOAppAsync(sessaoB.AccessToken));
            Assert.Equal(0, int.Parse((await ConsultarAsync("SELECT count(*) FROM sessoes WHERE impersonacao_id IS NOT NULL AND revogada_em IS NULL AND organizacao_id IN (@a, @b)", ("a", a.Id), ("b", b.Id))).Single(), System.Globalization.CultureInfo.InvariantCulture));
            Assert.All(await AuditoriaAsync(a.Id, "impersonacao:encerrar"), l => Assert.Equal($"{a.DonoId}|{superId}|sucesso", l));
            Assert.Equal("chave-global", (await ConsultarAsync("SELECT string_agg(DISTINCT encerrada_por, ',') FROM impersonacoes WHERE organizacao_id IN (@a, @b)", ("a", a.Id), ("b", b.Id))).Single());
            // New requests are refused for everyone, the super admin included, and so is the code already handed over.
            using var pedido = await ControlAsync(HttpMethod.Post, Rota(a.Id), superToken, new { contaId = a.DonoId, modo = "leitura", minutos = 10 });
            Assert.Equal(HttpStatusCode.Conflict, pedido.StatusCode);
            Assert.Equal("impersonacao-desligada", (await LerAsync<RecusaDto>(pedido)).Codigo);
            using var situacao = await ControlAsync(HttpMethod.Get, Rota(a.Id), superToken);
            Assert.False((await LerAsync<SituacaoDto>(situacao)).Permitido);
            using var entrar = await AppAsync(HttpMethod.Post, "/impersonacao/entrar", null, new { codigo = codigoNaoUsado });
            Assert.Equal(HttpStatusCode.Conflict, entrar.StatusCode);
            // The people of the organization are not touched.
            Assert.Equal(HttpStatusCode.OK, await ComoOAppAsync(a.Dono));
        }
        finally
        {
            using var religar = await ControlAsync(HttpMethod.Put, "/control/api/operacao/emergencia/impersonacao", superToken, new { desligada = false, motivo = "Fim do incidente de acesso", confirmacao = "CONFIRMAR" });
            Assert.Equal(HttpStatusCode.OK, religar.StatusCode);
        }

        using var depois = await ControlAsync(HttpMethod.Post, Rota(a.Id), superToken, new { contaId = a.DonoId, modo = "leitura", minutos = 10 });
        Assert.Equal(HttpStatusCode.Created, depois.StatusCode);
    }
}
