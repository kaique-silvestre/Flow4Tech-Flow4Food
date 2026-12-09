using System.Net;
using System.Net.Http.Json;
using Flow4Tech.Permissoes.Application;
using Flow4Tech.Permissoes.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0225: collaborators (with or without an account, linked to units, deactivated without losing history) and the layered commission rule with the waiter exception, through the real
/// authenticated routes against PostgreSQL. Same fixture as the comandas: the waiter accounts are real accounts a collaborator can be linked to.
/// </summary>
public sealed partial class ComandasEndpointsTests
{
    private const string Colaboradores = "/equipe/colaboradores";
    private const string Comissao = "/equipe/comissao";

    private sealed record ColaboradorBody(Guid Id, string Nome, string Funcao, string? Telefone, Guid? UsuarioId, decimal? ComissaoExcecaoPercentual, bool Ativo, int Versao, List<Guid> UnidadeIds);

    private sealed record RegraBody(decimal Percentual, bool IncluirTaxaDeServico, bool AbaterDescontos, bool TravadaPelaOrganizacao);

    private sealed record ExcecaoBody2(Guid ColaboradorId, string Nome, decimal Percentual, bool Ativo);

    private sealed record ComissaoBody(RegraBody Vigente, RegraBody DaOrganizacao, List<ExcecaoBody2> Excecoes);

    private static async Task<ColaboradorBody> ColaboradorAsync(HttpClient client, string token, object body)
    {
        using var response = await SendAsync(client, HttpMethod.Post, Colaboradores, token, body);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ColaboradorBody>())!;
    }

    private static async Task<List<ColaboradorBody>> ColaboradoresAsync(HttpClient client, string token)
    {
        using var response = await SendAsync(client, HttpMethod.Get, Colaboradores, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<List<ColaboradorBody>>())!;
    }

    private static async Task<ComissaoBody> ComissaoAsync(HttpClient client, string token)
    {
        using var response = await SendAsync(client, HttpMethod.Get, Comissao, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ComissaoBody>())!;
    }

    private static async Task ExpectAsync(HttpClient client, HttpMethod method, string path, string? token, object? body, HttpStatusCode status, string? codigo = null)
    {
        using var response = await SendAsync(client, method, path, token, body);
        Assert.Equal(status, response.StatusCode);
        if (codigo is not null)
        {
            Assert.Equal(codigo, (await response.Content.ReadFromJsonAsync<Erro>())!.Codigo);
        }
    }

    [Fact]
    public async Task A_collaborator_is_registered_with_units_and_an_account_edited_deactivated_and_audited_without_the_phone()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);

        var criado = await ColaboradorAsync(client, t.Dono, new { nome = "  Maria Souza ", funcao = "Garcom", telefone = "(11) 99999-0000", usuarioId = Garcom, unidadeIds = new[] { UnitA, UnitA2, UnitA } });
        var sem = await ColaboradorAsync(client, t.Dono, new { nome = "Joao Cozinha", funcao = "cozinha", unidadeIds = new[] { UnitA } });

        Assert.Equal(("Maria Souza", "garcom", "(11) 99999-0000", Garcom, null, true, 1), (criado.Nome, criado.Funcao, criado.Telefone, criado.UsuarioId, criado.ComissaoExcecaoPercentual, criado.Ativo, criado.Versao));
        Assert.Equal(new[] { UnitA, UnitA2 }.Order(), criado.UnidadeIds.Order());
        Assert.Null(sem.UsuarioId);

        await ExpectAsync(client, HttpMethod.Put, $"{Colaboradores}/{criado.Id}", t.Dono, new { nome = "Maria S. Souza", funcao = "garcom", usuarioId = Garcom, unidadeIds = new[] { UnitA }, ativo = true, versao = 1 }, HttpStatusCode.OK);
        await ExpectAsync(client, HttpMethod.Put, $"{Colaboradores}/{criado.Id}", t.Dono, new { nome = "Maria S. Souza", funcao = "garcom", usuarioId = Garcom, unidadeIds = new[] { UnitA }, ativo = false, versao = 2 }, HttpStatusCode.OK);
        await ExpectAsync(client, HttpMethod.Put, $"{Colaboradores}/{criado.Id}", t.Dono, new { nome = "Maria S. Souza", funcao = "garcom", usuarioId = Garcom, unidadeIds = new[] { UnitA }, ativo = true, versao = 3 }, HttpStatusCode.OK);

        var lista = await ColaboradoresAsync(client, t.Dono);
        Assert.Equal(["Joao Cozinha", "Maria S. Souza"], lista.Select(c => c.Nome));
        var maria = lista.Single(c => c.Id == criado.Id);
        Assert.Equal((true, 4), (maria.Ativo, maria.Versao));
        Assert.Equal([UnitA], maria.UnidadeIds);

        Assert.Equal(
            ["colaborador:criar", "colaborador:alterar", "colaborador:desativar", "colaborador:reativar"],
            await QueryAsync(OrgA, UnitA, $"SELECT acao FROM auditoria_registros WHERE objeto_id = '{criado.Id:D}' ORDER BY sequencia", r => r.GetString(0)));
        Assert.Empty(await QueryAsync(OrgA, UnitA, "SELECT 1 FROM auditoria_registros WHERE acao LIKE 'colaborador:%' AND (antes::text LIKE '%99999%' OR depois::text LIKE '%99999%')", r => r.GetInt32(0)));
    }

    [Fact]
    public async Task Deactivating_keeps_the_row_and_the_comandas_that_name_the_waiter()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var maria = await ColaboradorAsync(client, t.Dono, new { nome = "Maria Souza", funcao = "garcom", usuarioId = Garcom, unidadeIds = new[] { UnitA } });
        var comanda = await OpenAsync(client, t.Garcom);

        await ExpectAsync(client, HttpMethod.Put, $"{Colaboradores}/{maria.Id}", t.Dono, new { nome = "Maria Souza", funcao = "garcom", usuarioId = Garcom, unidadeIds = new[] { UnitA }, ativo = false, versao = 1 }, HttpStatusCode.OK);

        // The comanda's waiter (an account) resolves to the collaborator through the link, before and after deactivating it.
        var ligados = await QueryAsync(OrgA, UnitA, $"SELECT c.id, c.ativo FROM comandas m JOIN colaboradores c ON c.usuario_id = m.garcom_id WHERE m.id = '{comanda.Id:D}'", r => (r.GetGuid(0), r.GetBoolean(1)));
        Assert.Equal([(maria.Id, false)], ligados);
    }

    [Fact]
    public async Task Bad_input_repeated_names_accounts_and_foreign_units_or_accounts_change_nothing()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        await ColaboradorAsync(client, t.Dono, new { nome = "Ana Lima", funcao = "garcom", usuarioId = Garcom, unidadeIds = new[] { UnitA } });
        var outro = await ColaboradorAsync(client, t.Dono, new { nome = "Outro", funcao = "caixa", unidadeIds = new[] { UnitA } });

        foreach (var (corpo, status, codigo) in new (object, HttpStatusCode, string)[]
        {
            (new { nome = "A", funcao = "garcom", unidadeIds = new[] { UnitA } }, HttpStatusCode.BadRequest, "invalido"),
            (new { nome = "Bia", funcao = "chefe", unidadeIds = new[] { UnitA } }, HttpStatusCode.BadRequest, "invalido"),
            (new { nome = "Bia", funcao = "garcom" }, HttpStatusCode.BadRequest, "invalido"),
            (new { nome = "Bia", funcao = "garcom", unidadeIds = Array.Empty<Guid>() }, HttpStatusCode.BadRequest, "invalido"),
            (new { nome = "Bia", funcao = "garcom", unidadeIds = new[] { Guid.NewGuid() } }, HttpStatusCode.BadRequest, "invalido"),
            (new { nome = "Bia", funcao = "garcom", unidadeIds = new[] { UnitB } }, HttpStatusCode.BadRequest, "invalido"),
            (new { nome = "Bia", funcao = "garcom", usuarioId = DonoB, unidadeIds = new[] { UnitA } }, HttpStatusCode.BadRequest, "invalido"),
            (new { nome = "Bia", funcao = "garcom", usuarioId = Guid.NewGuid(), unidadeIds = new[] { UnitA } }, HttpStatusCode.BadRequest, "invalido"),
            (new { nome = "ANA LIMA", funcao = "garcom", unidadeIds = new[] { UnitA } }, HttpStatusCode.Conflict, "nome-em-uso"),
            (new { nome = "Bia", funcao = "garcom", usuarioId = Garcom, unidadeIds = new[] { UnitA } }, HttpStatusCode.Conflict, "usuario-em-uso"),
        })
        {
            await ExpectAsync(client, HttpMethod.Post, Colaboradores, t.Dono, corpo, status, codigo);
        }

        var url = $"{Colaboradores}/{outro.Id}";
        await ExpectAsync(client, HttpMethod.Put, url, t.Dono, new { nome = "Outro", funcao = "caixa", unidadeIds = new[] { UnitA }, versao = 9 }, HttpStatusCode.Conflict, "versao-desatualizada");
        await ExpectAsync(client, HttpMethod.Put, url, t.Dono, new { nome = "Outro", funcao = "caixa", usuarioId = Garcom, unidadeIds = new[] { UnitA }, versao = 1 }, HttpStatusCode.Conflict, "usuario-em-uso");
        await ExpectAsync(client, HttpMethod.Put, $"{Colaboradores}/{Guid.NewGuid()}", t.Dono, new { nome = "Fantasma", funcao = "caixa", unidadeIds = new[] { UnitA }, versao = 1 }, HttpStatusCode.NotFound, "nao-encontrado");
        Assert.Equal(2, (await QueryAsync(OrgA, UnitA, "SELECT 1 FROM auditoria_registros WHERE acao LIKE 'colaborador:%'", r => r.GetInt32(0))).Count);
    }

    [Fact]
    public async Task The_team_routes_are_denied_without_the_permission_and_never_cross_organizations()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var maria = await ColaboradorAsync(client, t.Dono, new { nome = "Maria", funcao = "garcom", unidadeIds = new[] { UnitA } });

        // Denied: a waiter holds no team permission; no session at all is 401.
        await ExpectAsync(client, HttpMethod.Get, Colaboradores, t.Garcom, null, HttpStatusCode.Forbidden);
        await ExpectAsync(client, HttpMethod.Post, Colaboradores, t.Garcom, new { nome = "Zé", funcao = "garcom", unidadeIds = new[] { UnitA } }, HttpStatusCode.Forbidden);
        await ExpectAsync(client, HttpMethod.Get, Comissao, t.Garcom, null, HttpStatusCode.Forbidden);
        await ExpectAsync(client, HttpMethod.Put, Comissao, t.Garcom, new { camada = "organizacao", percentual = 10 }, HttpStatusCode.Forbidden);
        await ExpectAsync(client, HttpMethod.Put, $"{Colaboradores}/{maria.Id}/comissao", t.Garcom, new { percentual = 5 }, HttpStatusCode.Forbidden);
        await ExpectAsync(client, HttpMethod.Get, Colaboradores, null, null, HttpStatusCode.Unauthorized);
        Assert.Single(await QueryAsync(OrgA, UnitA, "SELECT 1 FROM colaboradores", r => r.GetInt32(0)));

        // A manager-like profile manages the team but does not configure the commission.
        var perfis = api.Services.GetRequiredService<GestaoDePerfis>();
        var dono = new FakeRequest(DonoA, new Flow4Tech.Kernel.OrganizationContext(OrgA, UnitA));
        var perfil = await perfis.CriarAsync(dono, "Equipe", [new RegraDeAcesso(RuleEffect.Allow, "equipe:ver"), new RegraDeAcesso(RuleEffect.Allow, "equipe:gerenciar")]);
        Assert.Equal(ResultadoGestao.Ok, await perfis.AtribuirAsync(dono, Supervisor, perfil.Id!.Value));
        var gerente = await MintAsync(api, Supervisor, OrgA);
        Assert.Single(await ColaboradoresAsync(client, gerente));
        await ColaboradorAsync(client, gerente, new { nome = "Pedro", funcao = "caixa", unidadeIds = new[] { UnitA } });
        await ExpectAsync(client, HttpMethod.Get, Comissao, gerente, null, HttpStatusCode.Forbidden);
        await ExpectAsync(client, HttpMethod.Put, Comissao, gerente, new { camada = "organizacao", percentual = 10 }, HttpStatusCode.Forbidden);
        await ExpectAsync(client, HttpMethod.Put, $"{Colaboradores}/{maria.Id}/comissao", gerente, new { percentual = 5 }, HttpStatusCode.Forbidden);
        Assert.Equal(0, await CountAsync("auditoria_registros WHERE acao LIKE 'configuracao:%' OR acao = 'comissao:excecao'"));

        // Another organization sees nothing of it and cannot touch it.
        Assert.Empty(await ColaboradoresAsync(client, t.DonoB));
        await ExpectAsync(client, HttpMethod.Put, $"{Colaboradores}/{maria.Id}", t.DonoB, new { nome = "Maria", funcao = "garcom", unidadeIds = new[] { UnitB }, versao = 1 }, HttpStatusCode.NotFound);
        await ExpectAsync(client, HttpMethod.Put, $"{Colaboradores}/{maria.Id}/comissao", t.DonoB, new { percentual = 5 }, HttpStatusCode.NotFound);
        Assert.Empty((await ComissaoAsync(client, t.DonoB)).Excecoes);
        var b = await ColaboradorAsync(client, t.DonoB, new { nome = "Maria", funcao = "garcom", unidadeIds = new[] { UnitB } });
        Assert.NotEqual(maria.Id, b.Id);
    }

    [Fact]
    public async Task The_commission_rule_inherits_from_the_organization_to_the_unit_and_the_organization_may_lock_it()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);

        var padrao = await ComissaoAsync(client, t.Dono);
        Assert.Equal(new RegraBody(0m, false, true, false), padrao.Vigente);
        Assert.Equal(padrao.Vigente, padrao.DaOrganizacao);

        await ExpectAsync(client, HttpMethod.Put, Comissao, t.Dono, new { camada = "organizacao", percentual = 10, incluirTaxaDeServico = true, abaterDescontos = false }, HttpStatusCode.NoContent);
        var org = await ComissaoAsync(client, t.Dono);
        Assert.Equal(new RegraBody(10m, true, false, false), org.Vigente);

        // The unit overrides only what it sets; the rest keeps coming from the organization.
        await ExpectAsync(client, HttpMethod.Put, Comissao, t.Dono, new { camada = "unidade", percentual = 12.5 }, HttpStatusCode.NoContent);
        var unidade = await ComissaoAsync(client, t.Dono);
        Assert.Equal(new RegraBody(12.5m, true, false, false), unidade.Vigente);
        Assert.Equal(new RegraBody(10m, true, false, false), unidade.DaOrganizacao);

        // Back to inheriting.
        await ExpectAsync(client, HttpMethod.Put, Comissao, t.Dono, new { camada = "unidade" }, HttpStatusCode.NoContent);
        Assert.Equal(10m, (await ComissaoAsync(client, t.Dono)).Vigente.Percentual);

        // Locked by the organization: the unit may not change it any more.
        await ExpectAsync(client, HttpMethod.Put, Comissao, t.Dono, new { camada = "organizacao", percentual = 10, incluirTaxaDeServico = true, abaterDescontos = false, travado = true }, HttpStatusCode.NoContent);
        await ExpectAsync(client, HttpMethod.Put, Comissao, t.Dono, new { camada = "unidade", percentual = 15 }, HttpStatusCode.Conflict, "travada");
        Assert.True((await ComissaoAsync(client, t.Dono)).Vigente.TravadaPelaOrganizacao);

        // Bad values change nothing; another organization keeps the defaults.
        await ExpectAsync(client, HttpMethod.Put, Comissao, t.Dono, new { camada = "organizacao", percentual = 100.5 }, HttpStatusCode.BadRequest, "invalido");
        await ExpectAsync(client, HttpMethod.Put, Comissao, t.Dono, new { camada = "organizacao", percentual = 1.234 }, HttpStatusCode.BadRequest, "invalido");
        await ExpectAsync(client, HttpMethod.Put, Comissao, t.Dono, new { camada = "regional", percentual = 1 }, HttpStatusCode.BadRequest, "camada-invalida");
        Assert.Equal(new RegraBody(0m, false, true, false), (await ComissaoAsync(client, t.DonoB)).Vigente);
        Assert.Equal(10m, (await ComissaoAsync(client, t.Dono)).DaOrganizacao.Percentual);
        Assert.True(await CountAsync("auditoria_registros WHERE acao = 'configuracao:alterar' AND objeto_id LIKE 'comissao.%'") >= 6);
    }

    [Fact]
    public async Task A_waiter_exception_is_set_listed_kept_through_edits_removed_and_audited()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var maria = await ColaboradorAsync(client, t.Dono, new { nome = "Maria", funcao = "garcom", unidadeIds = new[] { UnitA } });
        var joao = await ColaboradorAsync(client, t.Dono, new { nome = "Joao", funcao = "cozinha", unidadeIds = new[] { UnitA } });

        using (var definida = await SendAsync(client, HttpMethod.Put, $"{Colaboradores}/{maria.Id}/comissao", t.Dono, new { percentual = 7.5 }))
        {
            Assert.Equal(HttpStatusCode.OK, definida.StatusCode);
            Assert.Equal(7.5m, (await definida.Content.ReadFromJsonAsync<ColaboradorBody>())!.ComissaoExcecaoPercentual);
        }

        Assert.Equal([new ExcecaoBody2(maria.Id, "Maria", 7.5m, true)], (await ComissaoAsync(client, t.Dono)).Excecoes);
        await ExpectAsync(client, HttpMethod.Put, $"{Colaboradores}/{maria.Id}", t.Dono, new { nome = "Maria Silva", funcao = "garcom", unidadeIds = new[] { UnitA }, versao = 1 }, HttpStatusCode.OK);
        Assert.Equal(7.5m, (await ColaboradoresAsync(client, t.Dono)).Single(c => c.Id == maria.Id).ComissaoExcecaoPercentual);

        // Only a waiter has one; the value is a valid percentage; unknown id is 404.
        await ExpectAsync(client, HttpMethod.Put, $"{Colaboradores}/{joao.Id}/comissao", t.Dono, new { percentual = 5 }, HttpStatusCode.BadRequest, "invalido");
        await ExpectAsync(client, HttpMethod.Put, $"{Colaboradores}/{maria.Id}/comissao", t.Dono, new { percentual = 101 }, HttpStatusCode.BadRequest, "invalido");
        await ExpectAsync(client, HttpMethod.Put, $"{Colaboradores}/{Guid.NewGuid()}/comissao", t.Dono, new { percentual = 5 }, HttpStatusCode.NotFound, "nao-encontrado");

        // Zero is a real exception (no commission); null removes it.
        await ExpectAsync(client, HttpMethod.Put, $"{Colaboradores}/{maria.Id}/comissao", t.Dono, new { percentual = 0 }, HttpStatusCode.OK);
        Assert.Equal(0m, Assert.Single((await ComissaoAsync(client, t.Dono)).Excecoes).Percentual);
        await ExpectAsync(client, HttpMethod.Put, $"{Colaboradores}/{maria.Id}/comissao", t.Dono, new { }, HttpStatusCode.OK);
        Assert.Empty((await ComissaoAsync(client, t.Dono)).Excecoes);
        Assert.Equal(3, await CountAsync($"auditoria_registros WHERE acao = 'comissao:excecao' AND objeto_id = '{maria.Id:D}'"));
    }
}
