using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0278: users and profiles of an organization through the Control Tower routes against real PostgreSQL (allowed, denied by permission, outside the scope, protected last owner, both trails, the temporary credential
/// that forces the change and expires). Reuses the scaffolding of the organizations tests (same fixture, same class).
/// </summary>
public sealed partial class OrganizacoesDoControlEndpointsTests
{
    private sealed record CredencialDto(Guid? Id, string CredencialTemporaria, DateTimeOffset ExpiraEm);

    private sealed record AppLoginDto(string AccessToken, bool DeveTrocarSenha);

    private sealed record UsuarioDaOrgDto(Guid Id, string Nome, string? Usuario, bool Dono, bool Ativo, bool DeveTrocarSenha, DateTimeOffset? CredencialExpiraEm, List<NomeDto> Perfis, List<NomeDto> Unidades);

    private sealed record NomeDto(Guid Id, string Nome);

    private sealed record UsuariosDaOrgDto(List<UsuarioDaOrgDto> Usuarios, List<NomeDto> Unidades);

    private sealed record ModeloDto(string Chave, string Nome, int Permissoes, Guid? PerfilId);

    private sealed record PerfilDaOrgDto(Guid Id, string Nome, string? ModeloChave, bool Ativo, int Titulares);

    private sealed record PerfisDaOrgDto(List<PerfilDaOrgDto> Perfis, List<ModeloDto> Modelos);

    private sealed record ModeloAplicadoDto(Guid? PerfilId);

    private static string NovoUsuario() => "u" + Guid.NewGuid().ToString("N")[..10];

    private async Task<(CredencialDto Credencial, string Usuario)> CriarUsuarioAsync(string token, Guid org, Guid unidade, string? usuario = null)
    {
        usuario ??= NovoUsuario();
        using var resposta = await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{org}/usuarios", token, new { usuario, nome = "Caixa da Noite", unidadeIds = new[] { unidade }, motivo = "Chamado 1234" });
        Assert.Equal(HttpStatusCode.Created, resposta.StatusCode);
        Assert.Equal("no-store", resposta.Headers.CacheControl?.ToString());
        return (await LerAsync<CredencialDto>(resposta), usuario);
    }

    private async Task<(HttpStatusCode Status, AppLoginDto? Sessao)> LoginDoUsuarioAsync(Guid org, string usuario, string senha)
    {
        using var client = db.Api.CreateClient();
        using var login = new HttpRequestMessage(HttpMethod.Post, new Uri("/login", UriKind.Relative)) { Content = JsonContent.Create(new { organizacaoDoLogin = org, usuario, senha }) };
        login.Headers.Add("X-F4T-Csrf", "1");
        using var resposta = await client.SendAsync(login);
        return (resposta.StatusCode, resposta.IsSuccessStatusCode ? await LerAsync<AppLoginDto>(resposta) : null);
    }

    private async Task<HttpStatusCode> SessoesDoAppAsync(string token)
    {
        using var client = db.Api.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("/sessoes", UriKind.Relative));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var resposta = await client.SendAsync(request);
        return resposta.StatusCode;
    }

    private async Task<(Guid Org, Guid Unidade, string Dono, string Token)> OrganizacaoComUnidadeAsync(string token)
    {
        var (criada, email, _) = await CriarOrganizacaoAsync(token);
        return (criada.OrganizacaoId, criada.UnidadeId!.Value, email, token);
    }

    [Fact]
    public async Task A_user_made_by_the_platform_signs_in_with_the_temporary_credential_must_change_it_and_both_trails_name_the_administrator_without_the_credential()
    {
        var (superEmail, token) = await SuperAsync();
        var (org, unidade, _, _) = await OrganizacaoComUnidadeAsync(token);

        var (credencial, usuario) = await CriarUsuarioAsync(token, org, unidade);

        var entrada = await LoginDoUsuarioAsync(org, usuario, credencial.CredencialTemporaria);
        Assert.Equal(HttpStatusCode.OK, entrada.Status);
        Assert.True(entrada.Sessao!.DeveTrocarSenha);
        Assert.True(credencial.ExpiraEm > DateTimeOffset.UtcNow);
        Assert.Equal(HttpStatusCode.Conflict, (await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{org}/usuarios", token, new { usuario, nome = "Outra", unidadeIds = new[] { unidade }, motivo = "Repetido" })).StatusCode);

        // The list shows the person with the pending change and the expiry, never a credential.
        var lista = await LerAsync<UsuariosDaOrgDto>(await EnviarAsync(HttpMethod.Get, $"/control/api/organizacoes/{org}/usuarios", token));
        var criado = lista.Usuarios.Single(u => u.Usuario == usuario);
        Assert.True(criado.DeveTrocarSenha);
        Assert.NotNull(criado.CredencialExpiraEm);
        Assert.Equal([unidade], criado.Unidades.Select(u => u.Id));

        Assert.Equal(["usuario-organizacao:criar"], await ConsultarAsync(db.OwnerConnection, "SELECT acao FROM plataforma_auditoria WHERE objeto_id = @o AND acao LIKE 'usuario-organizacao:%'", ("o", org.ToString("D"))));
        Assert.Equal([superEmail], await ConsultarAsync(db.OwnerConnection, "SELECT DISTINCT a.email FROM plataforma_auditoria t JOIN plataforma_administradores a ON a.id = t.administrador_id WHERE t.acao = 'usuario-organizacao:criar' AND t.objeto_id = @o", ("o", org.ToString("D"))));
        Assert.Equal(superEmail, (await DaOrganizacaoAsync(org, "SELECT depois->>'operador' FROM auditoria_registros WHERE acao = 'conta:criar' AND depois->>'tipo' = 'operacional'")).Single());
        Assert.Empty(await ConsultarAsync(db.OwnerConnection, "SELECT 1 FROM plataforma_auditoria WHERE coalesce(antes, '') || coalesce(depois, '') LIKE '%' || @c || '%'", ("c", credencial.CredencialTemporaria)));
        Assert.Empty(await DaOrganizacaoAsync(org, $"SELECT 1 FROM auditoria_registros WHERE coalesce(antes::text, '') || coalesce(depois::text, '') LIKE '%{credencial.CredencialTemporaria}%'"));
    }

    [Fact]
    public async Task Resetting_access_ends_the_sessions_issues_a_new_temporary_credential_and_an_account_with_email_is_refused()
    {
        var (_, token) = await SuperAsync();
        var (org, unidade, dono, _) = await OrganizacaoComUnidadeAsync(token);
        var (primeira, usuario) = await CriarUsuarioAsync(token, org, unidade);
        var temporaria = await LoginDoUsuarioAsync(org, usuario, primeira.CredencialTemporaria);
        using (var client = db.Api.CreateClient())
        using (var troca = new HttpRequestMessage(HttpMethod.Post, new Uri("/sessao/trocar-senha", UriKind.Relative)) { Content = JsonContent.Create(new { senhaAtual = primeira.CredencialTemporaria, novaSenha = "senha-longa-da-pessoa-2026" }) })
        {
            troca.Headers.Authorization = new AuthenticationHeaderValue("Bearer", temporaria.Sessao!.AccessToken);
            troca.Headers.Add("X-F4T-Csrf", "1");
            using var normal = await client.SendAsync(troca);
            Assert.Equal(HttpStatusCode.OK, normal.StatusCode);
            var viva = (await LerAsync<AppLoginDto>(normal)).AccessToken;
            Assert.Equal(HttpStatusCode.OK, await SessoesDoAppAsync(viva));

            var contaId = (await LerAsync<UsuariosDaOrgDto>(await EnviarAsync(HttpMethod.Get, $"/control/api/organizacoes/{org}/usuarios", token))).Usuarios.Single(u => u.Usuario == usuario).Id;
            using var redefinida = await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{org}/usuarios/{contaId}/redefinir-acesso", token, new { motivo = "Esqueceu a senha" });
            Assert.Equal(HttpStatusCode.OK, redefinida.StatusCode);
            Assert.Equal("no-store", redefinida.Headers.CacheControl?.ToString());
            var nova = await LerAsync<CredencialDto>(redefinida);

            Assert.Equal(HttpStatusCode.Unauthorized, await SessoesDoAppAsync(viva));
            Assert.NotEqual(HttpStatusCode.OK, (await LoginDoUsuarioAsync(org, usuario, "senha-longa-da-pessoa-2026")).Status);
            var de = await LoginDoUsuarioAsync(org, usuario, nova.CredencialTemporaria);
            Assert.Equal(HttpStatusCode.OK, de.Status);
            Assert.True(de.Sessao!.DeveTrocarSenha);
            Assert.True(nova.ExpiraEm > DateTimeOffset.UtcNow);
            Assert.Single(await ConsultarAsync(db.OwnerConnection, "SELECT acao FROM plataforma_auditoria WHERE objeto_id = @o AND acao = 'usuario-organizacao:redefinir-acesso'", ("o", org.ToString("D"))));
            Assert.Empty(await ConsultarAsync(db.OwnerConnection, "SELECT 1 FROM plataforma_auditoria WHERE coalesce(depois, '') LIKE '%' || @c || '%'", ("c", nova.CredencialTemporaria)));
        }

        // The owner has an e-mail: it recovers by e-mail, nobody generates a credential for it.
        var donoId = (await LerAsync<UsuariosDaOrgDto>(await EnviarAsync(HttpMethod.Get, $"/control/api/organizacoes/{org}/usuarios", token))).Usuarios.Single(u => u.Dono).Id;
        Assert.Equal(HttpStatusCode.Conflict, (await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{org}/usuarios/{donoId}/redefinir-acesso", token, new { motivo = "x" })).StatusCode);
        Assert.NotEmpty(dono);
    }

    [Fact]
    public async Task The_last_owner_cannot_be_demoted_or_deactivated_and_another_person_can_be_deactivated_and_renamed()
    {
        var (_, token) = await SuperAsync();
        var (org, unidade, _, _) = await OrganizacaoComUnidadeAsync(token);
        var usuarios = (await LerAsync<UsuariosDaOrgDto>(await EnviarAsync(HttpMethod.Get, $"/control/api/organizacoes/{org}/usuarios", token))).Usuarios;
        var donoId = usuarios.Single(u => u.Dono).Id;

        using var rebaixa = await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{org}/usuarios/{donoId}/dono", token, new { dono = false, motivo = "Teste" });
        Assert.Equal(HttpStatusCode.Conflict, rebaixa.StatusCode);
        Assert.Equal("ultimo-dono", (await LerAsync<RecusaDto>(rebaixa)).Codigo);
        using var desativa = await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{org}/usuarios/{donoId}/desativar", token, new { motivo = "Teste" });
        Assert.Equal(HttpStatusCode.Conflict, desativa.StatusCode);
        Assert.Equal("ultimo-dono", (await LerAsync<RecusaDto>(desativa)).Codigo);
        Assert.Equal(["true|true"], await DaOrganizacaoAsync(org, "SELECT dono::text || '|' || ativa::text FROM contas WHERE dono"));

        var (_, usuario) = await CriarUsuarioAsync(token, org, unidade);
        var pessoa = (await LerAsync<UsuariosDaOrgDto>(await EnviarAsync(HttpMethod.Get, $"/control/api/organizacoes/{org}/usuarios", token))).Usuarios.Single(u => u.Usuario == usuario);
        Assert.Equal(HttpStatusCode.NoContent, (await EnviarAsync(HttpMethod.Put, $"/control/api/organizacoes/{org}/usuarios/{pessoa.Id}", token, new { nome = "Caixa do Dia", motivo = "Mudou de turno" })).StatusCode);
        Assert.Equal(["Caixa do Dia"], await DaOrganizacaoAsync(org, $"SELECT nome FROM contas WHERE id = '{pessoa.Id}'"));
        Assert.Equal(HttpStatusCode.BadRequest, (await EnviarAsync(HttpMethod.Put, $"/control/api/organizacoes/{org}/usuarios/{pessoa.Id}", token, new { nome = "", motivo = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{org}/usuarios/{pessoa.Id}/desativar", token, new { motivo = "Saiu da casa" })).StatusCode);
        Assert.Equal(["false"], await DaOrganizacaoAsync(org, $"SELECT ativa::text FROM contas WHERE id = '{pessoa.Id}'"));
        Assert.Contains("operacao:renomear-usuario", await DaOrganizacaoAsync(org, "SELECT acao FROM auditoria_registros"));
        Assert.Contains("negado", await DaOrganizacaoAsync(org, "SELECT resultado FROM auditoria_registros WHERE acao = 'conta:desativar-por-operador'"));
    }

    [Fact]
    public async Task A_model_profile_is_created_once_handed_to_a_person_and_taken_back_and_the_list_shows_it()
    {
        var (superEmail, token) = await SuperAsync();
        var (org, unidade, _, _) = await OrganizacaoComUnidadeAsync(token);
        var (_, usuario) = await CriarUsuarioAsync(token, org, unidade);
        var pessoa = (await LerAsync<UsuariosDaOrgDto>(await EnviarAsync(HttpMethod.Get, $"/control/api/organizacoes/{org}/usuarios", token))).Usuarios.Single(u => u.Usuario == usuario).Id;

        var antes = await LerAsync<PerfisDaOrgDto>(await EnviarAsync(HttpMethod.Get, $"/control/api/organizacoes/{org}/perfis", token));
        Assert.Empty(antes.Perfis);
        Assert.Contains(antes.Modelos, m => m.Chave == "caixa" && m.PerfilId is null);

        using var aplicado = await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{org}/perfis/modelos", token, new { chave = "caixa", motivo = "Modelo da casa" });
        Assert.Equal(HttpStatusCode.Created, aplicado.StatusCode);
        var perfilId = (await LerAsync<ModeloAplicadoDto>(aplicado)).PerfilId!.Value;
        using var repetido = await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{org}/perfis/modelos", token, new { chave = "caixa", motivo = "De novo" });
        Assert.Equal(HttpStatusCode.OK, repetido.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{org}/perfis/modelos", token, new { chave = "inexistente", motivo = "x" })).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{org}/usuarios/{pessoa}/perfis/{perfilId}/atribuir", token, new { motivo = "Entrou no caixa" })).StatusCode);
        var depois = await LerAsync<PerfisDaOrgDto>(await EnviarAsync(HttpMethod.Get, $"/control/api/organizacoes/{org}/perfis", token));
        Assert.Equal(1, depois.Perfis.Single().Titulares);
        Assert.Equal(["Caixa"], (await LerAsync<UsuariosDaOrgDto>(await EnviarAsync(HttpMethod.Get, $"/control/api/organizacoes/{org}/usuarios", token))).Usuarios.Single(u => u.Id == pessoa).Perfis.Select(p => p.Nome));
        Assert.Equal(superEmail, (await DaOrganizacaoAsync(org, "SELECT depois->>'operador' FROM auditoria_registros WHERE acao = 'perfil:atribuir'")).Single());
        Assert.Equal(HttpStatusCode.NoContent, (await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{org}/usuarios/{pessoa}/perfis/{perfilId}/remover", token, new { motivo = "Saiu do caixa" })).StatusCode);
        Assert.Empty((await LerAsync<UsuariosDaOrgDto>(await EnviarAsync(HttpMethod.Get, $"/control/api/organizacoes/{org}/usuarios", token))).Usuarios.Single(u => u.Id == pessoa).Perfis);
        Assert.Equal(HttpStatusCode.NotFound, (await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{org}/usuarios/{pessoa}/perfis/{Guid.NewGuid()}/atribuir", token, new { motivo = "x" })).StatusCode);
    }

    [Fact]
    public async Task The_user_routes_ask_their_permission_and_an_administrator_with_a_scope_gets_404_outside_it()
    {
        var (_, token) = await SuperAsync();
        var minha = await OrganizacaoComUnidadeAsync(token);
        var alheia = await OrganizacaoComUnidadeAsync(token);
        var (_, leitura) = await AdministradorAsync("leitura");
        var (_, suporte) = await AdministradorAsync("suporte", [minha.Org]);

        // Somente leitura reads and changes nothing.
        Assert.Equal(HttpStatusCode.OK, (await EnviarAsync(HttpMethod.Get, $"/control/api/organizacoes/{minha.Org}/usuarios", leitura)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await EnviarAsync(HttpMethod.Get, $"/control/api/organizacoes/{minha.Org}/perfis", leitura)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{minha.Org}/usuarios", leitura, new { usuario = NovoUsuario(), nome = "X", unidadeIds = new[] { minha.Unidade }, motivo = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{minha.Org}/perfis/modelos", leitura, new { chave = "caixa", motivo = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{minha.Org}/usuarios/{Guid.NewGuid()}/desativar", leitura, new { motivo = "x" })).StatusCode);

        // Suporte (scoped) acts on its organization and gets the same 404 on another and on one that does not exist.
        await CriarUsuarioAsync(suporte, minha.Org, minha.Unidade);
        foreach (var alvo in new[] { alheia.Org, Guid.NewGuid() })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await EnviarAsync(HttpMethod.Get, $"/control/api/organizacoes/{alvo}/usuarios", suporte)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await EnviarAsync(HttpMethod.Get, $"/control/api/organizacoes/{alvo}/perfis", suporte)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{alvo}/usuarios", suporte, new { usuario = NovoUsuario(), nome = "X", unidadeIds = new[] { alheia.Unidade }, motivo = "x" })).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{alvo}/perfis/modelos", suporte, new { chave = "caixa", motivo = "x" })).StatusCode);
        }

        Assert.Empty(await ConsultarAsync(db.OwnerConnection, "SELECT 1 FROM plataforma_auditoria WHERE objeto_id = @o AND acao LIKE 'usuario-organizacao:%'", ("o", alheia.Org.ToString("D"))));
        Assert.Single(await DaOrganizacaoAsync(alheia.Org, "SELECT 1 FROM contas"));
    }

    [Fact]
    public async Task A_unit_of_another_organization_is_refused_and_an_ended_organization_takes_no_user_act()
    {
        var (_, token) = await SuperAsync();
        var a = await OrganizacaoComUnidadeAsync(token);
        var b = await OrganizacaoComUnidadeAsync(token);
        using var cruzada = await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{a.Org}/usuarios", token, new { usuario = NovoUsuario(), nome = "Caixa", unidadeIds = new[] { b.Unidade }, motivo = "x" });
        Assert.Equal(HttpStatusCode.BadRequest, cruzada.StatusCode);
        Assert.Single(await DaOrganizacaoAsync(a.Org, "SELECT 1 FROM contas"));

        var nome = (await LerAsync<FichaDto>(await EnviarAsync(HttpMethod.Get, $"/control/api/organizacoes/{a.Org}", token))).Resumo.Nome;
        Assert.Equal(HttpStatusCode.OK, (await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{a.Org}/encerrar", token, new { motivo = "Fim", confirmacao = nome })).StatusCode);
        using var encerrada = await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{a.Org}/usuarios", token, new { usuario = NovoUsuario(), nome = "Caixa", unidadeIds = new[] { a.Unidade }, motivo = "x" });
        Assert.Equal(HttpStatusCode.Conflict, encerrada.StatusCode);
        Assert.Equal("organizacao-encerrada", (await LerAsync<RecusaDto>(encerrada)).Codigo);
    }
}
