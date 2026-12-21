using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Flow4Tech.Plataforma.Application;
using Flow4Tech.Plataforma.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0279: delegated administrators and the profile matrix, through the real HTTP routes against PostgreSQL. Shares the host, the super admin and the helpers of the entry tests (same class, other file).
/// Observed from outside: status codes, bodies, rows, the audit trail and a real sign-in with the credential the screen showed.
/// </summary>
public sealed partial class PlataformaEntradaEndpointsTests
{
    private static readonly List<string> PermissoesComLimite = ["assinatura:conceder_cortesia", "assinatura:excecao_manual", "assinatura:prorrogar_teste", "cobranca:ajustar"];

    private static readonly List<string> PerfisDoPlano = ["financeiro", "super"];

    private sealed record CriadoDto(Guid Id, string CredencialTemporaria, DateTimeOffset ExpiraEm);

    private sealed record ResumoDto(Guid Id, string Nome, string Email, string Perfil, bool SuperAdmin, bool Ativo, bool Pendente, DateTimeOffset? UltimoLoginEm, string? UltimoIp);

    private sealed record FichaDto(Guid Id, string Nome, string Email, string Perfil, bool SuperAdmin, bool Ativo, bool Pendente, DateTimeOffset? UltimoLoginEm, string? UltimoIp, DateTimeOffset CriadoEm, string? CriadoPor, int SessoesAtivas, DateTimeOffset? DesativadoEm, List<string> Permissoes);

    private sealed record MatrizDto(List<string> Perfis, List<PermissaoDto> Permissoes);

    private sealed record PermissaoDto(string Nome, bool Auditada, bool ComLimite, List<string> Perfis);

    private sealed record ErroDto(string Codigo);

    private async Task<string> SuperReautenticadoAsync(HttpClient client)
    {
        var (sessao, _) = await SuperLogadoAsync(client);
        using var resposta = await PostAsync(client, "/control/api/reautenticar", new { senha = NovaSenha }, sessao.Token);
        Assert.Equal(HttpStatusCode.NoContent, resposta.StatusCode);
        return sessao.Token;
    }

    private static async Task<CriadoDto> CriarAdministradorAsync(HttpClient client, string token, string perfil, string? email = null)
    {
        using var resposta = await PostAsync(client, "/control/api/administradores", new { nome = "Pessoa Delegada", email = email ?? NovoEmail(), perfil }, token);
        Assert.Equal(HttpStatusCode.Created, resposta.StatusCode);
        Assert.Equal("no-store", resposta.Headers.CacheControl?.ToString());
        return (await resposta.Content.ReadFromJsonAsync<CriadoDto>(Web))!;
    }

    private async Task<Guid> IdPorEmailAsync(string email) =>
        Guid.Parse((await QueryAsync(db.OwnerConnection, "SELECT id::text FROM plataforma_administradores WHERE email = @e", ("e", email))).Single());

    [Fact]
    public async Task The_matrix_lists_the_five_profiles_the_35_permissions_and_marks_audited_and_limited()
    {
        using var client = db.Api.CreateClient();
        var (sessao, _) = await SuperLogadoAsync(client);

        using var resposta = await GetAsync(client, "/control/api/perfis", sessao.Token);
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        var matriz = (await resposta.Content.ReadFromJsonAsync<MatrizDto>(Web))!;
        Assert.Equal(["super", "suporte", "financeiro", "operacoes", "leitura"], matriz.Perfis);
        Assert.Equal(35, matriz.Permissoes.Count);
        Assert.Equal(PermissoesComLimite, matriz.Permissoes.Where(p => p.ComLimite).Select(p => p.Nome).Order().ToList());
        Assert.False(matriz.Permissoes.Single(p => p.Nome == "plataforma:ver").Auditada);
        Assert.True(matriz.Permissoes.Single(p => p.Nome == "organizacao:criar").Auditada);
        Assert.All(matriz.Permissoes, p => Assert.Contains("super", p.Perfis));
        Assert.Equal(PerfisDoPlano, matriz.Permissoes.Single(p => p.Nome == "plano:gerenciar").Perfis.Order().ToList());
    }

    [Fact]
    public async Task Changing_administrators_without_a_recent_password_is_refused_and_writes_nothing()
    {
        using var client = db.Api.CreateClient();
        var (sessao, _) = await SuperLogadoAsync(client);
        var email = NovoEmail();
        await QueryAsync(db.OwnerConnection, "UPDATE plataforma_sessoes SET reautenticada_em = NULL WHERE revogada_em IS NULL RETURNING 1");

        using var criar = await PostAsync(client, "/control/api/administradores", new { nome = "Sem Senha", email, perfil = "leitura" }, sessao.Token);
        Assert.Equal(HttpStatusCode.Forbidden, criar.StatusCode);
        Assert.Equal("reautenticacao-necessaria", (await criar.Content.ReadFromJsonAsync<ErroDto>(Web))!.Codigo);
        Assert.Equal("0", (await QueryAsync(db.OwnerConnection, "SELECT count(*) FROM plataforma_administradores WHERE email = @e", ("e", email))).Single());

        // A wrong password does not open the window, and does not close another person's.
        using var errada = await PostAsync(client, "/control/api/reautenticar", new { senha = "nao-e-a-senha-nao" }, sessao.Token);
        Assert.Equal(HttpStatusCode.BadRequest, errada.StatusCode);
        using var aindaSem = await PostAsync(client, "/control/api/administradores", new { nome = "Sem Senha", email, perfil = "leitura" }, sessao.Token);
        Assert.Equal(HttpStatusCode.Forbidden, aindaSem.StatusCode);
    }

    [Fact]
    public async Task The_window_of_the_recent_password_ends_and_belongs_to_one_session()
    {
        using var client = db.Api.CreateClient();
        var token = await SuperReautenticadoAsync(client);
        var (outra, _) = await SuperLogadoAsync(client); // a second session of the same person: it did not retype the password

        using var naOutra = await PostAsync(client, "/control/api/administradores", new { nome = "Outra", email = NovoEmail(), perfil = "leitura" }, outra.Token);
        Assert.Equal(HttpStatusCode.Forbidden, naOutra.StatusCode);

        await QueryAsync(db.OwnerConnection, "UPDATE plataforma_sessoes SET reautenticada_em = now() - interval '10 minutes' WHERE revogada_em IS NULL RETURNING 1");
        using var velha = await PostAsync(client, "/control/api/administradores", new { nome = "Velha", email = NovoEmail(), perfil = "leitura" }, token);
        Assert.Equal(HttpStatusCode.Forbidden, velha.StatusCode);
    }

    [Fact]
    public async Task A_created_administrator_signs_in_with_the_temporary_credential_and_sees_only_what_the_profile_allows()
    {
        using var client = db.Api.CreateClient();
        var token = await SuperReautenticadoAsync(client);
        var email = NovoEmail();
        var criado = await CriarAdministradorAsync(client, token, "financeiro", email);
        Assert.True(criado.CredencialTemporaria.Length >= SenhaDeAdministrador.Minimo);
        Assert.True(criado.ExpiraEm > DateTimeOffset.UtcNow);

        // The credential is stored only as a hash, and only the hash.
        var linha = (await QueryAsync(db.OwnerConnection, "SELECT senha_hash || '|' || deve_trocar_senha::text || '|' || perfil FROM plataforma_administradores WHERE email = @e", ("e", email))).Single();
        Assert.DoesNotContain(criado.CredencialTemporaria, linha, StringComparison.Ordinal);
        Assert.EndsWith("|true|financeiro", linha, StringComparison.Ordinal);

        var (status, temporaria, _) = await LoginAsync(client, email, criado.CredencialTemporaria);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.True(temporaria!.DeveTrocarSenha);
        using var troca = await PostAsync(client, "/control/trocar-senha", new { senhaAtual = criado.CredencialTemporaria, novaSenha = "senha-do-financeiro-nova-1" }, temporaria.Token);
        var sessao = (await troca.Content.ReadFromJsonAsync<SessaoDto>(Web))!;

        using var eu = await GetAsync(client, "/control/eu", sessao.Token);
        var corpo = (await eu.Content.ReadFromJsonAsync<EuDto>(Web))!;
        Assert.Equal(PerfisDaPlataforma.PermissoesDe("financeiro"), corpo.Permissoes);
        Assert.Equal(HttpStatusCode.Forbidden, await GetStatusAsync(client, "/control/api/administradores", sessao.Token));
        Assert.Equal(HttpStatusCode.Forbidden, await GetStatusAsync(client, "/control/api/perfis", sessao.Token));
        Assert.Equal(HttpStatusCode.Forbidden, await PostStatusAsync(client, "/control/api/reautenticar", new { senha = "senha-do-financeiro-nova-1" }, sessao.Token));
        Assert.Equal(HttpStatusCode.Forbidden, await PostStatusAsync(client, "/control/api/administradores", new { nome = "X", email = NovoEmail(), perfil = "leitura" }, sessao.Token));
    }

    [Fact]
    public async Task Creating_is_audited_in_the_chained_trail_without_the_credential_and_the_trail_verifies()
    {
        using var client = db.Api.CreateClient();
        var token = await SuperReautenticadoAsync(client);
        var email = NovoEmail();
        var criado = await CriarAdministradorAsync(client, token, "operacoes", email);
        var id = await IdPorEmailAsync(email);

        var trilha = await QueryAsync(db.OwnerConnection, "SELECT acao || '|' || coalesce(depois, '') FROM plataforma_auditoria WHERE objeto_id = @i AND acao = 'administrador:criar'", ("i", id.ToString("D")));
        var registro = Assert.Single(trilha);
        Assert.Contains("operacoes", registro, StringComparison.Ordinal);
        Assert.DoesNotContain(criado.CredencialTemporaria, registro, StringComparison.Ordinal);
        Assert.NotEmpty(await QueryAsync(db.OwnerConnection, "SELECT 1 FROM plataforma_auditoria WHERE acao = 'administrador:reautenticar' LIMIT 1"));
        Assert.True((await db.Api.Services.GetRequiredService<IAuditoriaDaPlataforma>().VerificarAsync(CancellationToken.None)).Integra);
    }

    [Fact]
    public async Task The_super_admin_profile_is_not_offered_and_bad_data_and_a_taken_email_are_refused()
    {
        using var client = db.Api.CreateClient();
        var token = await SuperReautenticadoAsync(client);
        var email = NovoEmail();

        using var super = await PostAsync(client, "/control/api/administradores", new { nome = "Outro Super", email, perfil = "super" }, token);
        Assert.Equal(HttpStatusCode.BadRequest, super.StatusCode);
        Assert.Equal("perfil-nao-oferecido", (await super.Content.ReadFromJsonAsync<ErroDto>(Web))!.Codigo);
        Assert.Equal(HttpStatusCode.BadRequest, await PostStatusAsync(client, "/control/api/administradores", new { nome = "X", email, perfil = "inventado" }, token));
        Assert.Equal(HttpStatusCode.BadRequest, await PostStatusAsync(client, "/control/api/administradores", new { nome = "", email, perfil = "leitura" }, token));
        Assert.Equal(HttpStatusCode.BadRequest, await PostStatusAsync(client, "/control/api/administradores", new { nome = "X", email = "sem-arroba", perfil = "leitura" }, token));
        Assert.Equal("0", (await QueryAsync(db.OwnerConnection, "SELECT count(*) FROM plataforma_administradores WHERE email = @e", ("e", email))).Single());

        await CriarAdministradorAsync(client, token, "leitura", email);
        using var repetido = await PostAsync(client, "/control/api/administradores", new { nome = "Repetido", email = email.ToUpperInvariant(), perfil = "leitura" }, token);
        Assert.Equal(HttpStatusCode.Conflict, repetido.StatusCode);
        Assert.Equal("email-em-uso", (await repetido.Content.ReadFromJsonAsync<ErroDto>(Web))!.Codigo);
    }

    [Fact]
    public async Task The_list_and_the_file_show_profile_status_last_login_and_address()
    {
        using var client = db.Api.CreateClient();
        var token = await SuperReautenticadoAsync(client);
        var email = NovoEmail();
        var criado = await CriarAdministradorAsync(client, token, "suporte", email);

        using (var pendente = await GetAsync(client, "/control/api/administradores", token))
        {
            var lista = (await pendente.Content.ReadFromJsonAsync<List<ResumoDto>>(Web))!;
            var item = lista.Single(a => a.Id == criado.Id);
            Assert.Equal(("suporte", true, true), (item.Perfil, item.Ativo, item.Pendente));
            Assert.Null(item.UltimoLoginEm);
            Assert.Contains(lista, a => a.SuperAdmin && a.Perfil == "super");
            Assert.DoesNotContain("senha", await pendente.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
        }

        var (_, entrou, _) = await LoginAsync(client, email, criado.CredencialTemporaria, ip: "203.0.113.50");
        Assert.NotNull(entrou);

        using var ficha = await GetAsync(client, $"/control/api/administradores/{criado.Id}", token);
        var corpo = (await ficha.Content.ReadFromJsonAsync<FichaDto>(Web))!;
        Assert.Equal("203.0.113.50", corpo.UltimoIp);
        Assert.NotNull(corpo.UltimoLoginEm);
        Assert.Equal(1, corpo.SessoesAtivas);
        Assert.Equal("Super Admin", corpo.CriadoPor);
        Assert.Equal(PerfisDaPlataforma.PermissoesDe("suporte"), corpo.Permissoes);
        Assert.Equal(HttpStatusCode.NotFound, await GetStatusAsync(client, $"/control/api/administradores/{Guid.NewGuid()}", token));
    }

    [Fact]
    public async Task Deactivating_needs_the_recent_password_ends_the_sessions_on_the_next_call_and_is_audited()
    {
        using var client = db.Api.CreateClient();
        var token = await SuperReautenticadoAsync(client);
        var email = NovoEmail();
        var criado = await CriarAdministradorAsync(client, token, "leitura", email);
        var (_, sessaoDele, _) = await LoginAsync(client, email, criado.CredencialTemporaria);
        using var troca = await PostAsync(client, "/control/trocar-senha", new { senhaAtual = criado.CredencialTemporaria, novaSenha = "senha-da-leitura-nova-1" }, sessaoDele!.Token);
        var viva = (await troca.Content.ReadFromJsonAsync<SessaoDto>(Web))!;
        Assert.Equal(HttpStatusCode.OK, await GetStatusAsync(client, "/control/eu", viva.Token));

        await QueryAsync(db.OwnerConnection, "UPDATE plataforma_sessoes SET reautenticada_em = NULL WHERE administrador_id = (SELECT id FROM plataforma_administradores WHERE super_admin) RETURNING 1");
        Assert.Equal(HttpStatusCode.Forbidden, await PostStatusAsync(client, $"/control/api/administradores/{criado.Id}/desativar", null, token));
        Assert.Equal(HttpStatusCode.OK, await GetStatusAsync(client, "/control/eu", viva.Token));

        using var reauth = await PostAsync(client, "/control/api/reautenticar", new { senha = NovaSenha }, token);
        Assert.Equal(HttpStatusCode.NoContent, reauth.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, await PostStatusAsync(client, $"/control/api/administradores/{criado.Id}/desativar", null, token));

        Assert.Equal(HttpStatusCode.Unauthorized, await GetStatusAsync(client, "/control/eu", viva.Token));
        Assert.Equal("0", (await QueryAsync(db.OwnerConnection, "SELECT count(*) FROM plataforma_sessoes WHERE administrador_id = @i AND revogada_em IS NULL", ("i", criado.Id))).Single());
        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(client, email, "senha-da-leitura-nova-1")).Status);
        Assert.Single(await QueryAsync(db.OwnerConnection, "SELECT 1 FROM plataforma_auditoria WHERE acao = 'administrador:desativar' AND objeto_id = @i", ("i", criado.Id.ToString("D"))));
        using var ficha = await GetAsync(client, $"/control/api/administradores/{criado.Id}", token);
        var corpo = (await ficha.Content.ReadFromJsonAsync<FichaDto>(Web))!;
        Assert.False(corpo.Ativo);
        Assert.NotNull(corpo.DesativadoEm);
        Assert.Equal(0, corpo.SessoesAtivas);
        Assert.Equal(HttpStatusCode.Conflict, await PostStatusAsync(client, $"/control/api/administradores/{criado.Id}/desativar", null, token)); // already off
    }

    [Fact]
    public async Task Changing_the_profile_applies_on_the_next_call_and_nobody_can_demote_or_deactivate_the_super_admin()
    {
        using var client = db.Api.CreateClient();
        var token = await SuperReautenticadoAsync(client);
        var email = NovoEmail();
        var criado = await CriarAdministradorAsync(client, token, "leitura", email);
        var (_, temporaria, _) = await LoginAsync(client, email, criado.CredencialTemporaria);
        using var troca = await PostAsync(client, "/control/trocar-senha", new { senhaAtual = criado.CredencialTemporaria, novaSenha = "senha-da-troca-de-perfil-1" }, temporaria!.Token);
        var dele = (await troca.Content.ReadFromJsonAsync<SessaoDto>(Web))!;
        Assert.Equal(HttpStatusCode.Forbidden, await PostStatusAsync(client, "/control/api/administradores", new { nome = "X", email = NovoEmail(), perfil = "leitura" }, dele.Token));

        Assert.Equal(HttpStatusCode.NoContent, await PostStatusAsync(client, $"/control/api/administradores/{criado.Id}/perfil", new { perfil = "operacoes" }, token));
        using var eu = await GetAsync(client, "/control/eu", dele.Token);
        Assert.Equal("operacoes", (await eu.Content.ReadFromJsonAsync<EuDto>(Web))!.Perfil);
        Assert.Equal(HttpStatusCode.BadRequest, await PostStatusAsync(client, $"/control/api/administradores/{criado.Id}/perfil", new { perfil = "super" }, token));
        Assert.Equal(HttpStatusCode.BadRequest, await PostStatusAsync(client, $"/control/api/administradores/{criado.Id}/perfil", new { perfil = "inventado" }, token));

        var superId = Guid.Parse((await QueryAsync(db.OwnerConnection, "SELECT id::text FROM plataforma_administradores WHERE super_admin")).Single());
        using var rebaixar = await PostAsync(client, $"/control/api/administradores/{superId}/perfil", new { perfil = "leitura" }, token);
        Assert.Equal(HttpStatusCode.Conflict, rebaixar.StatusCode);
        Assert.Equal("super-protegido", (await rebaixar.Content.ReadFromJsonAsync<ErroDto>(Web))!.Codigo);
        using var desativar = await PostAsync(client, $"/control/api/administradores/{superId}/desativar", null, token);
        Assert.Equal(HttpStatusCode.Conflict, desativar.StatusCode);
        Assert.Equal("super-protegido", (await desativar.Content.ReadFromJsonAsync<ErroDto>(Web))!.Codigo);
        Assert.Equal("super|true|true", (await QueryAsync(db.OwnerConnection, "SELECT perfil || '|' || super_admin::text || '|' || ativo::text FROM plataforma_administradores WHERE super_admin")).Single());
        Assert.Equal(HttpStatusCode.OK, await GetStatusAsync(client, "/control/eu", token));
        Assert.NotEmpty(await QueryAsync(db.OwnerConnection, "SELECT 1 FROM plataforma_auditoria WHERE resultado = 'negado' AND objeto_id = @i AND acao IN ('administrador:desativar', 'administrador:mudar-perfil')", ("i", superId.ToString("D"))));
    }

    [Fact]
    public async Task The_administrator_routes_refuse_an_app_token_a_missing_session_and_an_address_outside_the_list()
    {
        using var client = db.Api.CreateClient();
        var token = await SuperReautenticadoAsync(client);
        Assert.Equal(HttpStatusCode.Unauthorized, await GetStatusAsync(client, "/control/api/administradores", null));
        Assert.Equal(HttpStatusCode.Unauthorized, await GetStatusAsync(client, "/control/api/administradores", token, ip: "198.51.100.9"));
        Assert.Equal(HttpStatusCode.Unauthorized, await PostStatusAsync(client, "/control/api/administradores", new { nome = "X", email = NovoEmail(), perfil = "leitura" }, "token-do-app"));
    }

    [Fact]
    public async Task The_contract_names_the_administrator_routes()
    {
        var nomes = ((IEndpointRouteBuilderAcessor)new EndpointsAcessor(db.Api.Services)).Rotas();
        Assert.Equal("controlReautenticar", nomes["POST /control/api/reautenticar"]);
        Assert.Equal("controlPerfis", nomes["GET /control/api/perfis"]);
        Assert.Equal("controlAdministradores", nomes["GET /control/api/administradores"]);
        Assert.Equal("controlAdministrador", nomes["GET /control/api/administradores/{id:guid}"]);
        Assert.Equal("controlCriarAdministrador", nomes["POST /control/api/administradores"]);
        Assert.Equal("controlDesativarAdministrador", nomes["POST /control/api/administradores/{id:guid}/desativar"]);
        Assert.Equal("controlMudarPerfilDoAdministrador", nomes["POST /control/api/administradores/{id:guid}/perfil"]);
        await Task.CompletedTask;
    }
}
