using System.Net;
using System.Net.Http.Json;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Kernel;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Flow4Tech.Tests;

/// <summary>F4-0232 (stories 64 to 69): ready-made finance model, profile with holders protected, last access and device, own rights, lock against manual edits and explicit distribution of model permissions.</summary>
public sealed partial class PerfisEndpointsTests
{
    private sealed record PendenciaBody(Guid PerfilId, string Nome, string ModeloChave, List<string> Permissoes);

    private sealed record PessoaBody(Guid Id, string Nome, DateTimeOffset? UltimoAcessoEm, string? UltimoDispositivo, string? UltimoIp);

    private const string Trimmed = "comissao:ver-proprias";

    private static readonly string[] NotInModel = ["perfil:gerir"];

    private static async Task<Guid> ModelProfileAsync(HttpClient client, string dono, string chave) =>
        (await CreateModelsAsync(client, dono)).Single(m => m.Chave == chave).PerfilId!.Value;

    /// <summary>Takes <see cref="Trimmed"/> from the waiter model, as if the model gained it after the profile was created.</summary>
    private static async Task TrimWaiterAsync(HttpClient client, string dono, Guid waiter)
    {
        using var all = await SendAsync(client, HttpMethod.Get, "/perfis", dono);
        var rules = (await all.Content.ReadFromJsonAsync<List<PerfilBody>>())!.Single(p => p.Id == waiter).Regras.Where(r => r.Permissao != Trimmed);
        using var put = await SendAsync(client, HttpMethod.Put, $"/perfis/{waiter:D}/regras", dono, new { regras = rules.Select(r => Regra(r.Efeito, r.Permissao)).ToList() });
        Assert.Equal(HttpStatusCode.NoContent, put.StatusCode);
    }

    [Fact]
    public async Task A_profile_with_holders_cannot_be_deleted_or_deactivated_and_one_without_holders_can()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var dono = await TokenAsync(api, DonoA, OrgA, UnitA);
        var waiter = await ModelProfileAsync(client, dono, "garcom");
        using (var give = await SendAsync(client, HttpMethod.Put, $"/contas/{Alvo:D}/perfis/{waiter:D}", dono))
        {
            Assert.Equal(HttpStatusCode.NoContent, give.StatusCode);
        }

        using (var delete = await SendAsync(client, HttpMethod.Delete, $"/perfis/{waiter:D}", dono))
        {
            Assert.Equal(HttpStatusCode.Conflict, delete.StatusCode);
            Assert.Equal("perfil-em-uso", (await delete.Content.ReadFromJsonAsync<Erro>())!.Codigo);
        }

        using (var deactivate = await SendAsync(client, HttpMethod.Put, $"/perfis/{waiter:D}/ativo", dono, new { ativo = false }))
        {
            Assert.Equal(HttpStatusCode.Conflict, deactivate.StatusCode);
            Assert.Equal("perfil-em-uso", (await deactivate.Content.ReadFromJsonAsync<Erro>())!.Codigo);
        }

        Assert.Equal(1, Assert.Single(await CountAsync(OrgA, UnitA, $"SELECT count(*) FROM perfis WHERE id = '{waiter:D}' AND ativo")));
        Assert.Equal(0, Assert.Single(await CountAsync(OrgA, UnitA, "SELECT count(*) FROM auditoria_registros WHERE acao IN ('perfil:excluir','perfil:desativar')")));

        using (var take = await SendAsync(client, HttpMethod.Delete, $"/contas/{Alvo:D}/perfis/{waiter:D}", dono))
        {
            Assert.Equal(HttpStatusCode.NoContent, take.StatusCode);
        }

        using (var deactivate = await SendAsync(client, HttpMethod.Put, $"/perfis/{waiter:D}/ativo", dono, new { ativo = false }))
        {
            Assert.Equal(HttpStatusCode.NoContent, deactivate.StatusCode);
        }

        // A deactivated profile is not handed out.
        using (var give = await SendAsync(client, HttpMethod.Put, $"/contas/{Alvo:D}/perfis/{waiter:D}", dono))
        {
            Assert.Equal(HttpStatusCode.BadRequest, give.StatusCode);
        }

        using (var delete = await SendAsync(client, HttpMethod.Delete, $"/perfis/{waiter:D}", dono))
        {
            Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        }

        Assert.Equal(0, Assert.Single(await CountAsync(OrgA, UnitA, $"SELECT count(*) FROM perfis WHERE id = '{waiter:D}'")));
        Assert.Equal(1, Assert.Single(await CountAsync(OrgA, UnitA, "SELECT count(*) FROM auditoria_registros WHERE acao = 'perfil:desativar'")));
        Assert.Equal(1, Assert.Single(await CountAsync(OrgA, UnitA, "SELECT count(*) FROM auditoria_registros WHERE acao = 'perfil:excluir'")));
    }

    /// <summary>An invitation of organization A that names the profile, in the given situation, saved as the application role.</summary>
    private async Task<Guid> ConviteAsync(Guid perfil, string situacao)
    {
        var id = Guid.CreateVersion7();
        await using var source = NpgsqlDataSource.Create(_appConnection);
        await using var tx = await new TenantDatabase(source).BeginAsync(new OrganizationContext(OrgA, UnitA));
        await using var command = new NpgsqlCommand(
            """
            INSERT INTO convites (id, organizacao_id, email, nome, perfil_id, token_hash, criado_por, criado_em, expira_em, usado_em, revogado_em, conta_id)
            VALUES (@id, @org, @email, 'Convidado', @perfil, @hash, @dono, now() - interval '9 days', now() + make_interval(days => @dias),
                    CASE WHEN @situacao = 'aceito' THEN now() END, CASE WHEN @situacao = 'revogado' THEN now() END, CASE WHEN @situacao = 'aceito' THEN @alvo END)
            """,
            tx.Connection,
            tx.Transaction);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("org", OrgA);
        command.Parameters.AddWithValue("email", $"{id:N}@a.test");
        command.Parameters.AddWithValue("perfil", perfil);
        command.Parameters.AddWithValue("hash", System.Security.Cryptography.SHA256.HashData(id.ToByteArray()));
        command.Parameters.AddWithValue("dono", DonoA);
        command.Parameters.AddWithValue("dias", situacao == "vencido" ? -1 : 1);
        command.Parameters.AddWithValue("situacao", situacao);
        command.Parameters.AddWithValue("alvo", Alvo);
        await command.ExecuteNonQueryAsync();
        await tx.CommitAsync();
        return id;
    }

    [Fact]
    public async Task A_profile_named_by_a_pending_invitation_cannot_be_deleted_and_nothing_changes()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var dono = await TokenAsync(api, DonoA, OrgA, UnitA);
        var waiter = await ModelProfileAsync(client, dono, "garcom");
        await ConviteAsync(waiter, "pendente");

        using (var delete = await SendAsync(client, HttpMethod.Delete, $"/perfis/{waiter:D}", dono))
        {
            Assert.Equal(HttpStatusCode.Conflict, delete.StatusCode);
            Assert.Equal("perfil-em-uso", (await delete.Content.ReadFromJsonAsync<Erro>())!.Codigo);
        }

        Assert.Equal(1, Assert.Single(await CountAsync(OrgA, UnitA, $"SELECT count(*) FROM perfis WHERE id = '{waiter:D}'")));
        Assert.Equal(1, Assert.Single(await CountAsync(OrgA, UnitA, $"SELECT count(*) FROM convites WHERE perfil_id = '{waiter:D}'")));
        Assert.Equal(0, Assert.Single(await CountAsync(OrgA, UnitA, "SELECT count(*) FROM auditoria_registros WHERE acao = 'perfil:excluir'")));
    }

    [Theory]
    [InlineData("aceito")]
    [InlineData("revogado")]
    [InlineData("vencido")]
    public async Task A_profile_named_only_by_a_closed_invitation_can_be_deleted_and_the_invitation_stays_without_it(string situacao)
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var dono = await TokenAsync(api, DonoA, OrgA, UnitA);
        var waiter = await ModelProfileAsync(client, dono, "garcom");
        var convite = await ConviteAsync(waiter, situacao);

        using (var delete = await SendAsync(client, HttpMethod.Delete, $"/perfis/{waiter:D}", dono))
        {
            Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        }

        Assert.Equal(0, Assert.Single(await CountAsync(OrgA, UnitA, $"SELECT count(*) FROM perfis WHERE id = '{waiter:D}'")));
        Assert.Equal(1, Assert.Single(await CountAsync(OrgA, UnitA, $"SELECT count(*) FROM convites WHERE id = '{convite:D}' AND perfil_id IS NULL AND organizacao_id = '{OrgA:D}'")));
        Assert.Equal(1, Assert.Single(await CountAsync(OrgA, UnitA, "SELECT count(*) FROM auditoria_registros WHERE acao = 'perfil:excluir'")));
    }

    [Fact]
    public async Task A_profile_followed_by_another_cannot_be_deleted_and_the_state_routes_deny_unknown_foreign_and_unauthorised_callers()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var dono = await TokenAsync(api, DonoA, OrgA, UnitA);
        var donoB = await TokenAsync(api, DonoB, OrgB, UnitB);
        await GiveAsync(api, Gerente, "So ver perfis", "perfil:ver");
        var soVer = await TokenAsync(api, Gerente, OrgA, UnitA);
        var template = await CreateProfileAsync(api, "Modelo base", new Flow4Tech.Permissoes.Domain.RegraDeAcesso(Flow4Tech.Permissoes.Domain.RuleEffect.Allow, "mesa:ver"));
        await api.Services.GetRequiredService<Flow4Tech.Permissoes.Application.GestaoDePerfis>().DuplicarAsync(new FakeRequest(DonoA, new Flow4Tech.Kernel.OrganizationContext(OrgA, UnitA)), template.ToString("D"), "Seguidor", acompanhar: true);

        using (var delete = await SendAsync(client, HttpMethod.Delete, $"/perfis/{template:D}", dono))
        {
            Assert.Equal(HttpStatusCode.Conflict, delete.StatusCode);
        }

        foreach (var (method, path, body) in new (HttpMethod, string, object?)[]
        {
            (HttpMethod.Delete, $"/perfis/{template:D}", null),
            (HttpMethod.Put, $"/perfis/{template:D}/ativo", new { ativo = false }),
            (HttpMethod.Put, $"/perfis/{template:D}/bloqueio", new { bloqueado = true }),
            (HttpMethod.Post, $"/perfis/{template:D}/distribuir-permissoes", new { permissoes = new[] { "mesa:ver" } }),
        })
        {
            using var holderOfViewOnly = await SendAsync(client, method, path, soVer, body);
            await AssertForbiddenEmptyAsync(holderOfViewOnly);
            using var anonymous = await SendAsync(client, method, path, null, body);
            Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        }

        // Another organization's profile is not found, not forbidden.
        using (var foreign = await SendAsync(client, HttpMethod.Delete, $"/perfis/{template:D}", donoB))
        {
            Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        }

        using (var missing = await SendAsync(client, HttpMethod.Put, $"/perfis/{Guid.NewGuid():D}/bloqueio", dono, new { bloqueado = true }))
        {
            Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        }

        using (var invalid = await SendAsync(client, HttpMethod.Put, $"/perfis/{template:D}/ativo", dono, new { }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        }

        Assert.Equal(1, Assert.Single(await CountAsync(OrgA, UnitA, $"SELECT count(*) FROM perfis WHERE id = '{template:D}' AND ativo AND NOT bloqueado")));
    }

    [Fact]
    public async Task Nobody_changes_their_own_permissions_over_http_and_each_attempt_is_audited()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var dono = await TokenAsync(api, DonoA, OrgA, UnitA);
        var cashier = await ModelProfileAsync(client, dono, "caixa");
        await GiveAsync(api, Gerente, "Gestor de si", "perfil:ver", "perfil:gerir", "permissao:atribuir", "mesa:ver");
        var gestor = await TokenAsync(api, Gerente, OrgA, UnitA);
        var before = Assert.Single(await CountAsync(OrgA, UnitA, "SELECT count(*) FROM usuario_perfis WHERE usuario_id = '" + Gerente.ToString("D") + "'"));

        using (var own = await SendAsync(client, HttpMethod.Put, $"/contas/{Gerente:D}/perfis/{cashier:D}", gestor))
        {
            await AssertForbiddenEmptyAsync(own);
        }

        using (var overrides = await SendAsync(client, HttpMethod.Put, $"/contas/{Gerente:D}/overrides", gestor, new { regras = new[] { Regra("allow", "mesa:ver") } }))
        {
            await AssertForbiddenEmptyAsync(overrides);
        }

        using (var heldProfile = await SendAsync(client, HttpMethod.Get, $"/contas/{Gerente:D}/perfis", gestor))
        {
            var held = (await heldProfile.Content.ReadFromJsonAsync<DaContaBody>())!.Perfis.Single();
            using var edit = await SendAsync(client, HttpMethod.Put, $"/perfis/{held.Id:D}/regras", gestor, new { regras = new[] { Regra("allow", "mesa:ver"), Regra("allow", "perfil:gerir") } });
            await AssertForbiddenEmptyAsync(edit);
        }

        Assert.Equal(before, Assert.Single(await CountAsync(OrgA, UnitA, "SELECT count(*) FROM usuario_perfis WHERE usuario_id = '" + Gerente.ToString("D") + "'")));
        Assert.Equal(3, Assert.Single(await CountAsync(OrgA, UnitA, $"SELECT count(*) FROM auditoria_registros WHERE acao = 'permissao:negar-escalada' AND usuario_id = '{Gerente:D}' AND resultado = 'negado'")));
    }

    [Fact]
    public async Task A_locked_profile_refuses_rule_edits_until_unlocked_and_both_changes_are_audited()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var dono = await TokenAsync(api, DonoA, OrgA, UnitA);
        var cashier = await ModelProfileAsync(client, dono, "caixa");
        var body = new { regras = new[] { Regra("allow", "mesa:ver") } };

        using (var lockIt = await SendAsync(client, HttpMethod.Put, $"/perfis/{cashier:D}/bloqueio", dono, new { bloqueado = true }))
        {
            Assert.Equal(HttpStatusCode.NoContent, lockIt.StatusCode);
        }

        using (var edit = await SendAsync(client, HttpMethod.Put, $"/perfis/{cashier:D}/regras", dono, body))
        {
            Assert.Equal(HttpStatusCode.Conflict, edit.StatusCode);
            Assert.Equal("perfil-bloqueado", (await edit.Content.ReadFromJsonAsync<Erro>())!.Codigo);
        }

        var matrix = await MatrizAsync(client, dono);
        Assert.False(matrix.Perfis.Single(c => c.Id == cashier).Editavel);
        Assert.True(Assert.Single(await CountAsync(OrgA, UnitA, $"SELECT count(*) FROM perfil_regras WHERE perfil_id = '{cashier:D}'")) > 1);

        using (var unlock = await SendAsync(client, HttpMethod.Put, $"/perfis/{cashier:D}/bloqueio", dono, new { bloqueado = false }))
        {
            Assert.Equal(HttpStatusCode.NoContent, unlock.StatusCode);
        }

        using (var edit = await SendAsync(client, HttpMethod.Put, $"/perfis/{cashier:D}/regras", dono, body))
        {
            Assert.Equal(HttpStatusCode.NoContent, edit.StatusCode);
        }

        Assert.Equal(1, Assert.Single(await CountAsync(OrgA, UnitA, "SELECT count(*) FROM auditoria_registros WHERE acao = 'perfil:bloquear'")));
        Assert.Equal(1, Assert.Single(await CountAsync(OrgA, UnitA, "SELECT count(*) FROM auditoria_registros WHERE acao = 'perfil:desbloquear'")));
    }

    [Fact]
    public async Task Permissions_the_model_gained_reach_a_profile_only_by_the_owners_explicit_choice_and_audited()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var dono = await TokenAsync(api, DonoA, OrgA, UnitA);
        var waiter = await ModelProfileAsync(client, dono, "garcom");
        await TrimWaiterAsync(client, dono, waiter);
        var rulesBefore = Assert.Single(await CountAsync(OrgA, UnitA, $"SELECT count(*) FROM perfil_regras WHERE perfil_id = '{waiter:D}'"));

        using var pending = await SendAsync(client, HttpMethod.Get, "/perfis/permissoes-pendentes", dono);
        var item = Assert.Single((await pending.Content.ReadFromJsonAsync<List<PendenciaBody>>())!, p => p.PerfilId == waiter);
        Assert.Equal("garcom", item.ModeloChave);
        Assert.Contains(Trimmed, item.Permissoes);

        // Reading changed nothing and nothing was handed over by itself.
        Assert.Equal(rulesBefore, Assert.Single(await CountAsync(OrgA, UnitA, $"SELECT count(*) FROM perfil_regras WHERE perfil_id = '{waiter:D}'")));
        Assert.Equal(0, Assert.Single(await CountAsync(OrgA, UnitA, "SELECT count(*) FROM auditoria_registros WHERE acao = 'perfil:distribuir-permissoes'")));

        using (var unknown = await SendAsync(client, HttpMethod.Post, $"/perfis/{waiter:D}/distribuir-permissoes", dono, new { permissoes = NotInModel }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        }

        using (var empty = await SendAsync(client, HttpMethod.Post, $"/perfis/{waiter:D}/distribuir-permissoes", dono, new { permissoes = Array.Empty<string>() }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
        }

        using (var grant = await SendAsync(client, HttpMethod.Post, $"/perfis/{waiter:D}/distribuir-permissoes", dono, new { permissoes = new[] { Trimmed } }))
        {
            Assert.Equal(HttpStatusCode.NoContent, grant.StatusCode);
        }

        Assert.Equal(rulesBefore + 1, Assert.Single(await CountAsync(OrgA, UnitA, $"SELECT count(*) FROM perfil_regras WHERE perfil_id = '{waiter:D}'")));
        Assert.Equal(1, Assert.Single(await CountAsync(OrgA, UnitA, "SELECT count(*) FROM auditoria_registros WHERE acao = 'perfil:distribuir-permissoes'")));
        using (var again = await SendAsync(client, HttpMethod.Post, $"/perfis/{waiter:D}/distribuir-permissoes", dono, new { permissoes = new[] { Trimmed } }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);
        }

        using var after = await SendAsync(client, HttpMethod.Get, "/perfis/permissoes-pendentes", dono);
        Assert.DoesNotContain((await after.Content.ReadFromJsonAsync<List<PendenciaBody>>())!, p => p.PerfilId == waiter);
    }

    [Fact]
    public async Task Distribution_never_hands_on_what_the_caller_does_not_hold_nor_into_a_locked_profile_and_other_organizations_see_nothing()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var dono = await TokenAsync(api, DonoA, OrgA, UnitA);
        var donoB = await TokenAsync(api, DonoB, OrgB, UnitB);
        var waiter = await ModelProfileAsync(client, dono, "garcom");
        await TrimWaiterAsync(client, dono, waiter);
        await GiveAsync(api, Gerente, "Gestor sem a permissao", "perfil:ver", "perfil:gerir");
        var gestor = await TokenAsync(api, Gerente, OrgA, UnitA);

        using (var escalation = await SendAsync(client, HttpMethod.Post, $"/perfis/{waiter:D}/distribuir-permissoes", gestor, new { permissoes = new[] { Trimmed } }))
        {
            await AssertForbiddenEmptyAsync(escalation);
        }

        using (var lockIt = await SendAsync(client, HttpMethod.Put, $"/perfis/{waiter:D}/bloqueio", dono, new { bloqueado = true }))
        {
            Assert.Equal(HttpStatusCode.NoContent, lockIt.StatusCode);
        }

        using (var locked = await SendAsync(client, HttpMethod.Post, $"/perfis/{waiter:D}/distribuir-permissoes", dono, new { permissoes = new[] { Trimmed } }))
        {
            Assert.Equal(HttpStatusCode.Conflict, locked.StatusCode);
        }

        using (var foreign = await SendAsync(client, HttpMethod.Post, $"/perfis/{waiter:D}/distribuir-permissoes", donoB, new { permissoes = new[] { Trimmed } }))
        {
            Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        }

        using var listB = await SendAsync(client, HttpMethod.Get, "/perfis/permissoes-pendentes", donoB);
        Assert.Empty((await listB.Content.ReadFromJsonAsync<List<PendenciaBody>>())!);
        Assert.Equal(0, Assert.Single(await CountAsync(OrgA, UnitA, "SELECT count(*) FROM auditoria_registros WHERE acao = 'perfil:distribuir-permissoes'")));
    }

    [Fact]
    public async Task The_people_list_shows_the_last_access_and_device_of_each_person_and_nothing_of_other_organizations()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var dono = await TokenAsync(api, DonoA, OrgA, UnitA);
        _ = await TokenAsync(api, Gerente, OrgA, UnitA);

        using var response = await SendAsync(client, HttpMethod.Get, "/contas", dono);

        var people = (await response.Content.ReadFromJsonAsync<List<PessoaBody>>())!;
        var owner = people.Single(p => p.Id == DonoA);
        Assert.NotNull(owner.UltimoAcessoEm);
        Assert.Equal("testes", owner.UltimoDispositivo);
        Assert.Equal("127.0.0.1", owner.UltimoIp);
        Assert.NotNull(people.Single(p => p.Id == Gerente).UltimoAcessoEm);
        Assert.Null(people.Single(p => p.Id == Alvo).UltimoAcessoEm);
        Assert.DoesNotContain(people, p => p.Id == DonoB || p.Id == ContaB);
    }
}
