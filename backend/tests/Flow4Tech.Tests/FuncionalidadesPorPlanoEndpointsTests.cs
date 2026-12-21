using System.Net;
using System.Net.Http.Json;

namespace Flow4Tech.Tests;

/// <summary>F4-0287: the plan column of the feature matrix through the real routes. A rule for a plan reaches only the organizations on it (the app reads the plan by IPlanoDaOrganizacao on the next request), an organization's own rule still beats it, and a restricted administrator cannot set it.</summary>
public sealed partial class FuncionalidadesEComunicadosEndpointsTests
{
    private sealed record PlanoCriadoDto(Guid Id, string Nome);

    private sealed record PlanoDaMatrizDto(Guid Id, string Nome, bool Ativo);

    private sealed record RegraDoPlanoDto(string Funcionalidade, Guid? OrganizacaoId, Guid? PlanoId, string? PlanoNome, bool Ligada);

    private sealed record MatrizComPlanosDto(List<RegraDoPlanoDto> Regras, List<PlanoDaMatrizDto> Planos);

    private Task<HttpResponseMessage> DefinirNoPlanoAsync(string token, string chave, Guid plano, bool? ligada) =>
        EnviarAsync(HttpMethod.Put, "/control/api/funcionalidades", token, new { funcionalidade = chave, planoAlvo = plano, ligada, motivo = "liberado so no plano completo" });

    [Fact]
    public async Task A_rule_for_a_plan_reaches_only_its_organizations_below_their_own_rule()
    {
        var (_, super) = await SuperAsync();
        using var criado = await EnviarAsync(HttpMethod.Post, "/control/api/planos", super, new { nome = "Plano " + Guid.NewGuid().ToString("N")[..8], precoMensalEmCentavos = 9900, motivo = "Plano de venda" });
        Assert.Equal(HttpStatusCode.Created, criado.StatusCode);
        var plano = (await criado.Content.ReadFromJsonAsync<PlanoCriadoDto>(Web))!;
        var noPlano = await CasaAsync();
        var outroNoPlano = await CasaAsync();
        var fora = await CasaAsync();
        foreach (var casa in new[] { noPlano, outroNoPlano })
        {
            using var troca = await EnviarAsync(HttpMethod.Put, $"/control/api/organizacoes/{casa.Organizacao}/plano", super, new { planoId = plano.Id, motivo = "Venda do plano" });
            Assert.Equal(HttpStatusCode.OK, troca.StatusCode);
        }

        // One organization of the plan has its own rule: it keeps the area whatever the plan says.
        using (var propria = await DefinirAsync(super, "estoque", outroNoPlano.Organizacao, null, true))
        {
            Assert.Equal(HttpStatusCode.OK, propria.StatusCode);
        }

        using var previa = await EnviarAsync(HttpMethod.Post, "/control/api/funcionalidades/previa", super, new { funcionalidade = "estoque", planoAlvo = plano.Id, ligada = false });
        Assert.Equal(1, (await previa.Content.ReadFromJsonAsync<AfetadasDto>(Web))!.Afetadas);
        using var desligar = await DefinirNoPlanoAsync(super, "estoque", plano.Id, false);
        Assert.Equal(HttpStatusCode.OK, desligar.StatusCode);
        Assert.Equal(1, (await desligar.Content.ReadFromJsonAsync<AfetadasDto>(Web))!.Afetadas);

        Assert.DoesNotContain("estoque", await LigadasAsync(noPlano));
        using (var recusada = await EnviarAsync(HttpMethod.Get, "/estoque/insumos", noPlano.Dono, control: false))
        {
            Assert.Equal(HttpStatusCode.Forbidden, recusada.StatusCode);
        }

        Assert.Contains("estoque", await LigadasAsync(outroNoPlano));
        Assert.Contains("estoque", await LigadasAsync(fora));
        using (var outra = await EnviarAsync(HttpMethod.Get, "/estoque/insumos", fora.Dono, control: false))
        {
            Assert.Equal(HttpStatusCode.OK, outra.StatusCode);
        }

        // The matrix has the column of the plan and the rule names it.
        using var matriz = await EnviarAsync(HttpMethod.Get, "/control/api/funcionalidades", super);
        var m = (await matriz.Content.ReadFromJsonAsync<MatrizComPlanosDto>(Web))!;
        Assert.Contains(m.Planos, p => p.Id == plano.Id && p.Nome == plano.Nome);
        Assert.Contains(m.Regras, r => r.Funcionalidade == "estoque" && r.PlanoId == plano.Id && r.PlanoNome == plano.Nome && r.OrganizacaoId is null && !r.Ligada);

        // Input and scope: a plan and an organization at once is invalid; an unknown plan is 404; a restricted administrator cannot set a plan rule.
        using (var ambos = await EnviarAsync(HttpMethod.Put, "/control/api/funcionalidades", super, new { funcionalidade = "estoque", planoAlvo = plano.Id, organizacaoAlvo = fora.Organizacao, ligada = false, motivo = "nao combina os dois" }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, ambos.StatusCode);
        }

        using (var inexistente = await DefinirNoPlanoAsync(super, "estoque", Guid.NewGuid(), false))
        {
            Assert.Equal(HttpStatusCode.NotFound, inexistente.StatusCode);
        }

        var restrito = await AdministradorAsync("operacoes", [noPlano.Organizacao]);
        using (var semEscopo = await DefinirNoPlanoAsync(restrito, "estoque", plano.Id, true))
        {
            Assert.Equal(HttpStatusCode.Conflict, semEscopo.StatusCode);
        }

        // Back to inherit: the area returns on the next request.
        using var herdar = await DefinirNoPlanoAsync(super, "estoque", plano.Id, null);
        Assert.Equal(HttpStatusCode.OK, herdar.StatusCode);
        Assert.Contains("estoque", await LigadasAsync(noPlano));
    }
}
