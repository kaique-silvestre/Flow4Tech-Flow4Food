using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Flow4Tech.Api;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Tests;

/// <summary>F4-0276: the audit screen of the platform through the real HTTP routes against real PostgreSQL (same fixture and helpers as the entry tests).</summary>
public sealed partial class PlataformaEntradaEndpointsTests
{
    private sealed record AuditoriaItemDto(Guid Id, long Sequencia, DateTimeOffset Em, Guid? AdministradorId, string? AdministradorNome, string? Ip, string Acao, string Tipo, string Resultado, string? ObjetoId, string? Depois, string Hash, string HashAnterior);

    private sealed record AuditoriaTipoDto(string Tipo, long Total);

    private sealed record AuditoriaPessoaDto(Guid Id, string Nome);

    private sealed record AuditoriaPaginaDto(List<AuditoriaItemDto> Itens, long Total, int Pagina, int Tamanho, List<AuditoriaTipoDto> Tipos, List<AuditoriaPessoaDto> Administradores);

    private sealed record VerificacaoDto(bool Integra, long Registros, long? PrimeiraSequenciaViolada, string? Tipo);

    private async Task<(string Token, Guid Id, string Email)> AdministradorComSessaoAsync(HttpClient client, string perfil, string nome)
    {
        var email = NovoEmail();
        var senha = "senha-da-auditoria-" + Guid.NewGuid().ToString("N");
        await InserirAdministradorAsync(email, perfil, deveTrocar: false, senha: senha);
        var id = Guid.Parse((await QueryAsync(db.OwnerConnection, "UPDATE plataforma_administradores SET nome = @n WHERE email = @e RETURNING id::text", ("n", nome), ("e", email))).Single());
        var (_, sessao, _) = await LoginAsync(client, email, senha);
        return (sessao!.Token, id, email);
    }

    private static async Task<AuditoriaPaginaDto> ListarAsync(HttpClient client, string token, string consulta = "")
    {
        using var response = await GetAsync(client, "/control/api/auditoria/registros" + consulta, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<AuditoriaPaginaDto>(Web))!;
    }

    private static async Task<VerificacaoDto> VerificarAsync(HttpClient client, string token)
    {
        using var response = await PostAsync(client, "/control/api/auditoria/verificar", token: token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<VerificacaoDto>(Web))!;
    }

    [Fact]
    public async Task The_audit_list_filters_by_person_type_period_and_text_and_pages_newest_first()
    {
        using var client = db.Api.CreateClient();
        var marca = Guid.NewGuid().ToString("N")[..8];
        var (tokenA, idA, emailA) = await AdministradorComSessaoAsync(client, "financeiro", "Ana " + marca);
        var (_, idB, _) = await AdministradorComSessaoAsync(client, "leitura", "Beto " + marca);
        // Beto signs in again so he has two records; Ana has one.
        var (_, outraSessao, _) = await LoginAsync(client, (await QueryAsync(db.OwnerConnection, "SELECT email FROM plataforma_administradores WHERE id = @i", ("i", idB))).Single(), "senha-errada-qualquer-1");
        Assert.Null(outraSessao);

        var daAna = await ListarAsync(client, tokenA, $"?administrador={idA}");
        Assert.Equal(1, daAna.Total);
        Assert.Equal("administrador:entrar", daAna.Itens.Single().Acao);
        Assert.Equal("Ana " + marca, daAna.Itens.Single().AdministradorNome);
        Assert.Equal("administrador", daAna.Itens.Single().Tipo);
        Assert.Equal("sucesso", daAna.Itens.Single().Resultado);
        Assert.Equal(64, daAna.Itens.Single().Hash.Length);

        var doBeto = await ListarAsync(client, tokenA, $"?administrador={idB}");
        Assert.Equal(2, doBeto.Total); // the sign-in and the refused attempt (a known administrator)
        Assert.Equal(["negado", "sucesso"], doBeto.Itens.Select(i => i.Resultado).ToArray()); // newest first
        Assert.True(doBeto.Itens[0].Sequencia > doBeto.Itens[1].Sequencia);
        Assert.Equal(doBeto.Itens[1].Hash, doBeto.Itens[0].HashAnterior); // the two are neighbours in the chain: the link is the hash of the older one

        // text: the e-mail of the person, an action, and a fragment with a LIKE wildcard that must search itself
        Assert.Equal(1, (await ListarAsync(client, tokenA, $"?q={Uri.EscapeDataString(emailA)}")).Total);
        Assert.Equal(1, (await ListarAsync(client, tokenA, $"?q={Uri.EscapeDataString("Ana " + marca)}")).Total);
        Assert.Equal(0, (await ListarAsync(client, tokenA, "?q=%25")).Total);
        Assert.True((await ListarAsync(client, tokenA, "?q=login-falhar")).Total >= 1);

        // type: the chips count under every filter but the type itself
        var pagina = await ListarAsync(client, tokenA, $"?administrador={idB}");
        Assert.Equal([new AuditoriaTipoDto("administrador", 2)], pagina.Tipos);
        Assert.Equal(0, (await ListarAsync(client, tokenA, $"?administrador={idB}&tipo=seguranca")).Total);
        Assert.Equal(2, (await ListarAsync(client, tokenA, $"?administrador={idB}&tipo=administrador")).Total);
        Assert.Contains(pagina.Administradores, p => p.Id == idA && p.Nome == "Ana " + marca);

        // period: [de, ate)
        var agora = DateTimeOffset.UtcNow;
        string Iso(DateTimeOffset d) => Uri.EscapeDataString(d.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(2, (await ListarAsync(client, tokenA, $"?administrador={idB}&de={Iso(agora.AddHours(-1))}&ate={Iso(agora.AddHours(1))}")).Total);
        Assert.Equal(0, (await ListarAsync(client, tokenA, $"?administrador={idB}&de={Iso(agora.AddHours(1))}")).Total);
        Assert.Equal(0, (await ListarAsync(client, tokenA, $"?administrador={idB}&ate={Iso(agora.AddHours(-1))}")).Total);

        // paging: 25 by default, size and page honoured, a page past the end is empty with the total kept
        var todas = await ListarAsync(client, tokenA);
        Assert.Equal(25, todas.Tamanho);
        Assert.True(todas.Total >= 3);
        var primeira = await ListarAsync(client, tokenA, "?tamanho=2&pagina=1");
        var segunda = await ListarAsync(client, tokenA, "?tamanho=2&pagina=2");
        Assert.Equal(2, primeira.Itens.Count);
        Assert.Empty(primeira.Itens.Select(i => i.Id).Intersect(segunda.Itens.Select(i => i.Id)));
        Assert.True(primeira.Itens[^1].Sequencia > segunda.Itens[0].Sequencia);
        var alem = await ListarAsync(client, tokenA, "?tamanho=2&pagina=100000");
        Assert.Empty(alem.Itens);
        Assert.Equal(todas.Total, alem.Total);

        // invalid input is a 400, never a 500
        foreach (var ruim in new[] { "?pagina=0", "?tamanho=0", "?tamanho=101", "?tipo=Tipo%20Ruim", "?administrador=nao-e-guid", $"?de={Iso(agora)}&ate={Iso(agora.AddHours(-1))}" })
        {
            Assert.Equal(HttpStatusCode.BadRequest, await GetStatusAsync(client, "/control/api/auditoria/registros" + ruim, tokenA));
        }
    }

    [Fact]
    public async Task The_verification_passes_on_a_whole_chain_and_points_at_the_first_tampered_record()
    {
        using var client = db.Api.CreateClient();
        var (token, id, _) = await AdministradorComSessaoAsync(client, "operacoes", "Vera " + Guid.NewGuid().ToString("N")[..6]);
        var inicial = await VerificarAsync(client, token);
        Assert.True(inicial.Integra);
        Assert.Null(inicial.PrimeiraSequenciaViolada);
        Assert.Null(inicial.Tipo);
        Assert.True(inicial.Registros >= 1);

        var sequencia = long.Parse((await QueryAsync(db.OwnerConnection, "SELECT sequencia::text FROM plataforma_auditoria WHERE administrador_id = @i AND acao = 'administrador:entrar'", ("i", id))).Single(), System.Globalization.CultureInfo.InvariantCulture);
        // Only the owner credential could tamper (the platform role has no UPDATE): exactly what the verification exists for.
        await QueryAsync(db.OwnerConnection, "UPDATE plataforma_auditoria SET depois = '{\"perfil\":\"super\"}' WHERE sequencia = @s RETURNING 1", ("s", sequencia));
        var adulterada = await VerificarAsync(client, token);
        Assert.False(adulterada.Integra);
        Assert.Equal(sequencia, adulterada.PrimeiraSequenciaViolada);
        Assert.Equal("alterado", adulterada.Tipo);

        await QueryAsync(db.OwnerConnection, "UPDATE plataforma_auditoria SET depois = '{\"perfil\":\"operacoes\",\"trocaObrigatoria\":false}' WHERE sequencia = @s RETURNING 1", ("s", sequencia));
        Assert.True((await VerificarAsync(client, token)).Integra);
    }

    [Fact]
    public async Task The_audit_routes_need_the_permission_and_the_control_session()
    {
        using var client = db.Api.CreateClient();
        var (leitor, _, _) = await AdministradorComSessaoAsync(client, "leitura", "Leitor da auditoria");
        Assert.Equal(HttpStatusCode.OK, await GetStatusAsync(client, "/control/api/auditoria/registros", leitor));
        Assert.Equal(HttpStatusCode.OK, await PostStatusAsync(client, "/control/api/auditoria/verificar", token: leitor));
        Assert.Equal(HttpStatusCode.Unauthorized, await GetStatusAsync(client, "/control/api/auditoria/registros", null));
        Assert.Equal(HttpStatusCode.Unauthorized, await PostStatusAsync(client, "/control/api/auditoria/verificar"));
        Assert.Equal(HttpStatusCode.Unauthorized, await GetStatusAsync(client, "/control/api/auditoria/registros", leitor, ip: "198.51.100.7"));

        // Every factory profile holds `auditoria_plataforma:ver`, so the denial is made by an administrator whose stored profile no rule names (deny by default).
        // The profile column is CHECKed to the five keys: lift it for the length of this test only, as the owner (a future profile editor will make this case real).
        const string Constraint = "plataforma_administradores_perfil_check";
        await QueryAsync(db.OwnerConnection, $"ALTER TABLE plataforma_administradores DROP CONSTRAINT {Constraint}");
        try
        {
            var (semAcesso, idSem, _) = await AdministradorComSessaoAsync(client, "sem-regra", "Sem regra");
            Assert.Equal(HttpStatusCode.Forbidden, await GetStatusAsync(client, "/control/api/auditoria/registros", semAcesso));
            Assert.Equal(HttpStatusCode.Forbidden, await PostStatusAsync(client, "/control/api/auditoria/verificar", token: semAcesso));
            await QueryAsync(db.OwnerConnection, "UPDATE plataforma_administradores SET perfil = 'leitura' WHERE id = @i RETURNING 1", ("i", idSem));
        }
        finally
        {
            await QueryAsync(db.OwnerConnection, $"ALTER TABLE plataforma_administradores ADD CONSTRAINT {Constraint} CHECK (perfil IN ('super', 'suporte', 'financeiro', 'operacoes', 'leitura'))");
        }

        // The app realm cannot reach it either.
        var appToken = await DonoDeUmaOrganizacaoAsync(client);
        Assert.Equal(HttpStatusCode.Unauthorized, await GetStatusAsync(client, "/control/api/auditoria/registros", appToken));
        Assert.Equal(HttpStatusCode.Unauthorized, await PostStatusAsync(client, "/control/api/auditoria/verificar", token: appToken));
    }

    [Fact]
    public Task The_contract_names_the_audit_routes()
    {
        var rotas = db.Api.Services.GetRequiredService<Microsoft.AspNetCore.Routing.EndpointDataSource>().Endpoints
            .OfType<Microsoft.AspNetCore.Routing.RouteEndpoint>()
            .ToDictionary(e => RoutePermissions.KeyOf(e), e => e.Metadata.GetMetadata<Microsoft.AspNetCore.Routing.IEndpointNameMetadata>()?.EndpointName);
        Assert.Equal("controlAuditoriaListar", rotas["GET /control/api/auditoria/registros"]);
        Assert.Equal("controlAuditoriaVerificar", rotas["POST /control/api/auditoria/verificar"]);
        return Task.CompletedTask;
    }
}
