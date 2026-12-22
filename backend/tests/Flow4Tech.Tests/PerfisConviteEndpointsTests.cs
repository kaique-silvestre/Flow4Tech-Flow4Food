using System.Net;
using System.Net.Http.Json;
using Flow4Tech.Identidade.Infrastructure;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Kernel;
using Flow4Tech.Permissoes.Application;
using Flow4Tech.Permissoes.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Tests;

/// <summary>F4-0292: accepting an invitation gives the person the profile and the initial unit the inviter chose, with the inviter's rights, audited, never an error when they are gone.</summary>
public sealed partial class PerfisEndpointsTests
{
    private const string SenhaDoConvidado = "senha-da-pessoa-convidada-2026";

    /// <summary>The owner invites <paramref name="email"/> with the given profile and unit, then the person accepts through the public route; returns the new account id.</summary>
    private async Task<Guid> ConvidarEAceitarAsync(Api api, HttpClient client, string dono, string email, Guid? perfil, Guid? unidade)
    {
        using (var convite = await SendAsync(client, HttpMethod.Post, "/convites", dono, new { email, nome = "Convidada", perfilId = perfil, unidadeInicialId = unidade }))
        {
            Assert.Equal(HttpStatusCode.Created, convite.StatusCode);
        }

        var token = api.Services.GetRequiredService<EnviadorDeEmailDeDesenvolvimento>().Enviadas.Last(m => m.Para == email).Texto.Split("#token=")[1].Split(['\n', ' '])[0];
        using var aceitar = new HttpRequestMessage(HttpMethod.Post, new Uri("/convites/aceitar", UriKind.Relative)) { Content = JsonContent.Create(new { token, senha = SenhaDoConvidado }) };
        aceitar.Headers.Add("X-F4T-Csrf", "1");
        using var aceito = await client.SendAsync(aceitar);
        Assert.Equal(HttpStatusCode.NoContent, aceito.StatusCode);
        return (await QueryAsync(OrgA, UnitA, $"SELECT id FROM contas WHERE email = '{email}'", r => r.GetGuid(0))).Single();
    }

    /// <summary>The owner seeded here has no password row; the invitation route only accepts an actor with a settled credential.</summary>
    private async Task GiveOwnerACredentialAsync()
    {
        await using var source = Npgsql.NpgsqlDataSource.Create(_appConnection);
        await using var tx = await new TenantDatabase(source).BeginAsync(new OrganizationContext(OrgA, UnitA));
        await Exec(tx, "INSERT INTO credenciais (organizacao_id, conta_id, senha_hash, deve_trocar_senha, atualizada_em) VALUES (@o, @c, 'x', false, now())", ("o", OrgA), ("c", DonoA));
        await tx.CommitAsync();
    }

    private Task<List<long>> CountOfAsync(string tabela, Guid conta) => CountAsync(OrgA, UnitA, $"SELECT count(*) FROM {tabela} WHERE usuario_id = '{conta:D}'");

    [Fact]
    public async Task Accepting_an_invitation_gives_the_chosen_profile_and_unit_and_audits_both()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        await GiveOwnerACredentialAsync();
        var dono = await TokenAsync(api, DonoA, OrgA, UnitA);
        var waiter = await ModelProfileAsync(client, dono, "garcom");

        var conta = await ConvidarEAceitarAsync(api, client, dono, "nova@a.test", waiter, UnitA2);

        Assert.Equal([waiter], await QueryAsync(OrgA, UnitA, $"SELECT perfil_id FROM usuario_perfis WHERE usuario_id = '{conta:D}'", r => r.GetGuid(0)));
        Assert.Equal([UnitA2], await QueryAsync(OrgA, UnitA, $"SELECT unidade_id FROM usuario_unidades WHERE usuario_id = '{conta:D}'", r => r.GetGuid(0)));
        Assert.Equal([(DonoA, "sucesso")], await QueryAsync(OrgA, UnitA, $"SELECT usuario_id, resultado FROM auditoria_registros WHERE acao = 'perfil:atribuir' AND objeto_id = '{conta:D}'", r => (r.GetGuid(0), r.GetString(1))));
        Assert.Equal([(DonoA, "sucesso")], await QueryAsync(OrgA, UnitA, $"SELECT usuario_id, resultado FROM auditoria_registros WHERE acao = 'usuario:vincular-unidade' AND objeto_id = '{conta:D}'", r => (r.GetGuid(0), r.GetString(1))));

        // Other organization untouched: only its seeded links and no profile held by anyone.
        Assert.Equal(2, Assert.Single(await CountAsync(OrgB, UnitB, "SELECT count(*) FROM usuario_unidades")));
        Assert.Equal(0, Assert.Single(await CountAsync(OrgB, UnitB, "SELECT count(*) FROM usuario_perfis")));
    }

    [Fact]
    public async Task Accepting_without_profile_or_unit_gives_neither()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        await GiveOwnerACredentialAsync();
        var dono = await TokenAsync(api, DonoA, OrgA, UnitA);

        var conta = await ConvidarEAceitarAsync(api, client, dono, "sem@a.test", null, null);

        Assert.Equal(0, Assert.Single(await CountOfAsync("usuario_perfis", conta)));
        Assert.Equal(0, Assert.Single(await CountOfAsync("usuario_unidades", conta)));
    }

    [Fact]
    public async Task A_profile_deactivated_after_the_invitation_is_skipped_without_error_and_the_unit_still_applies()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        await GiveOwnerACredentialAsync();
        var dono = await TokenAsync(api, DonoA, OrgA, UnitA);
        var waiter = await ModelProfileAsync(client, dono, "garcom");
        using (var convite = await SendAsync(client, HttpMethod.Post, "/convites", dono, new { email = "tarde@a.test", nome = "Tarde", perfilId = waiter, unidadeInicialId = UnitA2 }))
        {
            Assert.Equal(HttpStatusCode.Created, convite.StatusCode);
        }

        await using (var source = Npgsql.NpgsqlDataSource.Create(_appConnection))
        await using (var tx = await new TenantDatabase(source).BeginAsync(new OrganizationContext(OrgA, UnitA)))
        {
            await Exec(tx, "UPDATE perfis SET ativo = false WHERE id = @p", ("p", waiter));
            await tx.CommitAsync();
        }

        var token = api.Services.GetRequiredService<EnviadorDeEmailDeDesenvolvimento>().Enviadas.Last(m => m.Para == "tarde@a.test").Texto.Split("#token=")[1].Split(['\n', ' '])[0];
        using var aceitar = new HttpRequestMessage(HttpMethod.Post, new Uri("/convites/aceitar", UriKind.Relative)) { Content = JsonContent.Create(new { token, senha = SenhaDoConvidado }) };
        aceitar.Headers.Add("X-F4T-Csrf", "1");
        using var aceito = await client.SendAsync(aceitar);

        Assert.Equal(HttpStatusCode.NoContent, aceito.StatusCode);
        var conta = (await QueryAsync(OrgA, UnitA, "SELECT id FROM contas WHERE email = 'tarde@a.test'", r => r.GetGuid(0))).Single();
        Assert.Equal(0, Assert.Single(await CountOfAsync("usuario_perfis", conta)));
        Assert.Equal(1, Assert.Single(await CountOfAsync("usuario_unidades", conta)));
    }

    [Fact]
    public async Task An_inviter_who_may_not_hand_out_profiles_gets_nothing_assigned_and_the_refusal_is_audited_and_a_second_delivery_adds_nothing()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        await GiveOwnerACredentialAsync();
        var dono = await TokenAsync(api, DonoA, OrgA, UnitA);
        var waiter = await ModelProfileAsync(client, dono, "garcom");
        await GiveAsync(api, Alvo, "so-convida", "usuario:convidar");
        var perfis = api.Services.GetRequiredService<GestaoDePerfis>();
        var uow = api.Services.GetRequiredService<IUnitOfWork>();
        var organization = OrganizationContext.WithoutUnit(OrgA);

        var refused = await uow.ExecuteAsync(organization, ct => perfis.AtribuirDoConviteAsync(organization, Alvo, Garcom, waiter, ct));

        Assert.Equal(ResultadoGestao.EscalacaoNegada, refused);
        Assert.Equal(0, Assert.Single(await CountOfAsync("usuario_perfis", Garcom)));
        Assert.Equal(1, Assert.Single(await CountAsync(OrgA, UnitA, $"SELECT count(*) FROM auditoria_registros WHERE acao = 'permissao:negar-escalada' AND resultado = 'negado' AND usuario_id = '{Alvo:D}'")));

        // The owner delivers the same grant twice (a redelivery): one assignment, one audit record.
        for (var i = 0; i < 2; i++)
        {
            Assert.Equal(ResultadoGestao.Ok, await uow.ExecuteAsync(organization, ct => perfis.AtribuirDoConviteAsync(organization, DonoA, Garcom, waiter, ct)));
        }

        Assert.Equal(1, Assert.Single(await CountOfAsync("usuario_perfis", Garcom)));
        Assert.Equal(1, Assert.Single(await CountAsync(OrgA, UnitA, $"SELECT count(*) FROM auditoria_registros WHERE acao = 'perfil:atribuir' AND objeto_id = '{Garcom:D}'")));
    }

    private async Task<(long Unidades, long Perfis, long Auditoria)> ContagensDeBAsync() =>
        (Assert.Single(await CountAsync(OrgB, UnitB, "SELECT count(*) FROM usuario_unidades")), Assert.Single(await CountAsync(OrgB, UnitB, "SELECT count(*) FROM usuario_perfis")), Assert.Single(await CountAsync(OrgB, UnitB, "SELECT count(*) FROM auditoria_registros")));

    private async Task<Guid> AceitarAsync(Api api, HttpClient client, string email)
    {
        var token = api.Services.GetRequiredService<EnviadorDeEmailDeDesenvolvimento>().Enviadas.Last(m => m.Para == email).Texto.Split("#token=")[1].Split(['\n', ' '])[0];
        using var aceitar = new HttpRequestMessage(HttpMethod.Post, new Uri("/convites/aceitar", UriKind.Relative)) { Content = JsonContent.Create(new { token, senha = SenhaDoConvidado }) };
        aceitar.Headers.Add("X-F4T-Csrf", "1");
        using var aceito = await client.SendAsync(aceitar);
        Assert.Equal(HttpStatusCode.NoContent, aceito.StatusCode);
        return (await QueryAsync(OrgA, UnitA, $"SELECT id FROM contas WHERE email = '{email}'", r => r.GetGuid(0))).Single();
    }

    [Fact]
    public async Task An_inviter_deactivated_before_the_accept_leaves_the_person_without_profile_and_unit_and_both_refusals_are_audited()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        await GiveOwnerACredentialAsync();
        var dono = await TokenAsync(api, DonoA, OrgA, UnitA);
        var waiter = await ModelProfileAsync(client, dono, "garcom");
        using (var convite = await SendAsync(client, HttpMethod.Post, "/convites", dono, new { email = "perdeu@a.test", nome = "Perdeu", perfilId = waiter, unidadeInicialId = UnitA2 }))
        {
            Assert.Equal(HttpStatusCode.Created, convite.StatusCode);
        }

        await using (var source = Npgsql.NpgsqlDataSource.Create(_appConnection))
        await using (var tx = await new TenantDatabase(source).BeginAsync(new OrganizationContext(OrgA, UnitA)))
        {
            await Exec(tx, "UPDATE contas SET ativa = false, desativada_em = now() WHERE id = @c", ("c", DonoA));
            await tx.CommitAsync();
        }

        var conta = await AceitarAsync(api, client, "perdeu@a.test");

        Assert.Equal(0, Assert.Single(await CountOfAsync("usuario_perfis", conta)));
        Assert.Equal(0, Assert.Single(await CountOfAsync("usuario_unidades", conta)));
        Assert.Equal(1, Assert.Single(await CountAsync(OrgA, UnitA, $"SELECT count(*) FROM auditoria_registros WHERE acao = 'permissao:negar-escalada' AND resultado = 'negado' AND objeto_id = '{conta:D}'")));
        Assert.Equal(1, Assert.Single(await CountAsync(OrgA, UnitA, $"SELECT count(*) FROM auditoria_registros WHERE acao = 'usuario:vincular-unidade' AND resultado = 'negado' AND objeto_id = '{conta:D}'")));
    }

    [Fact]
    public async Task An_inviter_restricted_to_one_unit_cannot_bind_the_person_to_another_unit_but_the_accept_still_works()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        await GiveOwnerACredentialAsync();
        await using (var source = Npgsql.NpgsqlDataSource.Create(_appConnection))
        await using (var tx = await new TenantDatabase(source).BeginAsync(new OrganizationContext(OrgA, UnitA)))
        {
            await Exec(tx, "INSERT INTO credenciais (organizacao_id, conta_id, senha_hash, deve_trocar_senha, atualizada_em) VALUES (@o, @c, 'x', false, now())", ("o", OrgA), ("c", Alvo));
            await tx.CommitAsync();
        }

        var perfis = api.Services.GetRequiredService<GestaoDePerfis>();
        var owner = new FakeRequest(DonoA, new OrganizationContext(OrgA, UnitA));
        var criado = await perfis.CriarAsync(owner, "convida-so-no-centro", [new RegraDeAcesso(RuleEffect.Allow, "usuario:convidar", UnitA)]);
        Assert.Equal(ResultadoGestao.Ok, criado.Resultado);
        Assert.Equal(ResultadoGestao.Ok, await perfis.AtribuirAsync(owner, Alvo, criado.Id!.Value));
        var restrito = await TokenAsync(api, Alvo, OrgA, UnitA);

        using (var convite = await SendAsync(client, HttpMethod.Post, "/convites", restrito, new { email = "fora@a.test", nome = "Fora", unidadeInicialId = UnitA2 }))
        {
            Assert.Equal(HttpStatusCode.Created, convite.StatusCode);
        }

        var conta = await AceitarAsync(api, client, "fora@a.test");
        Assert.Equal(0, Assert.Single(await CountOfAsync("usuario_unidades", conta)));
        Assert.Equal(1, Assert.Single(await CountAsync(OrgA, UnitA, $"SELECT count(*) FROM auditoria_registros WHERE acao = 'usuario:vincular-unidade' AND resultado = 'negado' AND usuario_id = '{Alvo:D}' AND objeto_id = '{conta:D}'")));

        using (var dentro = await SendAsync(client, HttpMethod.Post, "/convites", restrito, new { email = "dentro@a.test", nome = "Dentro", unidadeInicialId = UnitA }))
        {
            Assert.Equal(HttpStatusCode.Created, dentro.StatusCode);
        }

        var contaDentro = await AceitarAsync(api, client, "dentro@a.test");
        Assert.Equal([UnitA], await QueryAsync(OrgA, UnitA, $"SELECT unidade_id FROM usuario_unidades WHERE usuario_id = '{contaDentro:D}'", r => r.GetGuid(0)));
    }

    [Fact]
    public async Task An_invitation_cannot_name_a_profile_or_unit_of_another_organization_and_that_organization_gains_nothing()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        await GiveOwnerACredentialAsync();
        var donoA = await TokenAsync(api, DonoA, OrgA, UnitA);
        var donoB = await TokenAsync(api, DonoB, OrgB, UnitB);
        var perfilB = await ModelProfileAsync(client, donoB, "garcom");
        var antes = await ContagensDeBAsync();

        foreach (var corpo in new object[]
        {
            new { email = "x1@a.test", nome = "X", perfilId = perfilB },
            new { email = "x2@a.test", nome = "X", unidadeInicialId = UnitB },
        })
        {
            using var convite = await SendAsync(client, HttpMethod.Post, "/convites", donoA, corpo);
            Assert.Equal(HttpStatusCode.BadRequest, convite.StatusCode);
        }

        Assert.Equal(0, Assert.Single(await CountAsync(OrgA, UnitA, "SELECT count(*) FROM convites")));
        Assert.Equal(antes, await ContagensDeBAsync());
    }
}
