using System.Net;
using Flow4Tech.Api;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0317: the hot retention a plan overrides and what is in force for an organization, through the real routes against real PostgreSQL: plan over global, the platform trail, the permission of the
/// platform, the scope. Reuses the scaffolding of the organizations tests (same fixture, same class).
/// </summary>
public sealed partial class OrganizacoesDoControlEndpointsTests
{
    private sealed record RetencaoDoPlanoDto(Guid PlanoId, int? QuenteMeses, int QuenteEfetivoMeses);

    private sealed record RetencaoGlobalDto(int QuenteMeses, int FinanceiroMeses, int VendasMeses, int AuditoriaMeses, int AnexosMeses, int NotificacoesDias, int LogTecnicoDias, int AvisoDias);

    private sealed record RetencaoDaOrganizacaoDto(RetencaoGlobalDto Global, Guid? PlanoId, int? QuenteDoPlanoMeses, int QuenteEfetivoMeses, bool ExclusaoDefinitivaLigada);

    private Task<HttpResponseMessage> DefinirRetencaoAsync(string token, Guid plano, int? meses, string motivo = "Plano com historico curto") =>
        EnviarAsync(HttpMethod.Put, $"/control/api/planos/{plano}/retencao", token, new { quenteMeses = meses, motivo });

    [Fact]
    public async Task The_plan_hot_period_wins_over_the_global_one_and_the_change_is_audited_with_its_reason()
    {
        var (_, token) = await SuperAsync();
        var (criada, _, _) = await CriarOrganizacaoAsync(token);
        var org = criada.OrganizacaoId;
        var plano = await CriarPlanoAsync(token, null, null);
        Assert.Equal(HttpStatusCode.OK, (await TrocarPlanoAsync(token, org, plano.Id)).StatusCode);

        // No override: the plan follows the global default (24 months, 15 days of notice, 5 years of money and sales, definitive deletion off).
        var padrao = await LerAsync<RetencaoDaOrganizacaoDto>(await EnviarAsync(HttpMethod.Get, $"/control/api/organizacoes/{org}/retencao", token));
        Assert.Equal((plano.Id, (int?)null, 24, false), (padrao.PlanoId, padrao.QuenteDoPlanoMeses, padrao.QuenteEfetivoMeses, padrao.ExclusaoDefinitivaLigada));
        Assert.Equal(new RetencaoGlobalDto(24, 60, 60, 60, 60, 90, 30, 15), padrao.Global);

        using var definida = await DefinirRetencaoAsync(token, plano.Id, 12);
        Assert.Equal(HttpStatusCode.OK, definida.StatusCode);
        Assert.Equal((12, 12), ((await LerAsync<RetencaoDoPlanoDto>(definida)) is var r ? (r.QuenteMeses, r.QuenteEfetivoMeses) : default));
        var efetiva = await LerAsync<RetencaoDaOrganizacaoDto>(await EnviarAsync(HttpMethod.Get, $"/control/api/organizacoes/{org}/retencao", token));
        Assert.Equal((12, 12), (efetiva.QuenteDoPlanoMeses, efetiva.QuenteEfetivoMeses));
        Assert.Equal(24, efetiva.Global.QuenteMeses);
        Assert.Equal(12, (await LerAsync<RetencaoDoPlanoDto>(await EnviarAsync(HttpMethod.Get, $"/control/api/planos/{plano.Id}/retencao", token))).QuenteMeses);

        // The archiving follows the same period: the plan's for this organization, the global one for the others.
        var doArquivamento = ActivatorUtilities.CreateInstance<PrazosQuentesDaPlataforma>(db.Api.Services);
        var prazos = await doArquivamento.LerAsync(CancellationToken.None);
        Assert.Equal((12, 24), (prazos.De(org), prazos.De(Guid.NewGuid())));

        // Same value again: harmless, nothing new in the trail. Back to the global one: null.
        Assert.Equal(HttpStatusCode.OK, (await DefinirRetencaoAsync(token, plano.Id, 12)).StatusCode);
        using var volta = await DefinirRetencaoAsync(token, plano.Id, null, "Voltar ao padrao da plataforma");
        var depois = await LerAsync<RetencaoDoPlanoDto>(volta);
        Assert.Equal(((int?)null, 24), (depois.QuenteMeses, depois.QuenteEfetivoMeses));
        Assert.Equal(24, (await doArquivamento.LerAsync(CancellationToken.None)).De(org));
        Assert.Equal(["Plano com historico curto", "Voltar ao padrao da plataforma"], await ConsultarAsync(db.OwnerConnection, "SELECT (depois::jsonb)->>'motivo' FROM plataforma_auditoria WHERE acao = 'plano:retencao-definir' AND objeto_id = @p ORDER BY sequencia", ("p", plano.Id.ToString("D"))));
        Assert.Equal(["12"], await ConsultarAsync(db.OwnerConnection, "SELECT (antes::jsonb)->>'quenteMeses' FROM plataforma_auditoria WHERE acao = 'plano:retencao-definir' AND objeto_id = @p AND (antes::jsonb)->>'quenteMeses' IS NOT NULL", ("p", plano.Id.ToString("D"))));
    }

    [Fact]
    public async Task An_invalid_period_or_a_missing_reason_is_refused_and_an_unknown_plan_or_organization_is_not_found()
    {
        var (_, token) = await SuperAsync();
        var plano = await CriarPlanoAsync(token, null, null);

        Assert.Equal(HttpStatusCode.BadRequest, (await DefinirRetencaoAsync(token, plano.Id, 0)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await DefinirRetencaoAsync(token, plano.Id, 121)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await DefinirRetencaoAsync(token, plano.Id, 12, "")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await DefinirRetencaoAsync(token, Guid.NewGuid(), 12)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await EnviarAsync(HttpMethod.Get, $"/control/api/planos/{Guid.NewGuid()}/retencao", token)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await EnviarAsync(HttpMethod.Get, $"/control/api/organizacoes/{Guid.NewGuid()}/retencao", token)).StatusCode);
        Assert.Empty(await ConsultarAsync(db.OwnerConnection, "SELECT 1 FROM plataforma_planos_retencao WHERE plano_id = @p", ("p", plano.Id)));
    }

    [Fact]
    public async Task Only_the_platform_permissions_change_or_read_the_retention_and_the_scope_hides_other_organizations()
    {
        var (_, super) = await SuperAsync();
        var (_, leitura) = await AdministradorAsync("leitura");
        var (_, suporte) = await AdministradorAsync("suporte");
        var (criada, _, _) = await CriarOrganizacaoAsync(super);
        var plano = await CriarPlanoAsync(super, null, null);

        Assert.Equal(HttpStatusCode.Unauthorized, (await EnviarAsync(HttpMethod.Get, $"/control/api/planos/{plano.Id}/retencao", null)).StatusCode);
        foreach (var token in new[] { leitura, suporte })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await DefinirRetencaoAsync(token, plano.Id, 12)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.OK, (await EnviarAsync(HttpMethod.Get, $"/control/api/planos/{plano.Id}/retencao", leitura)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await EnviarAsync(HttpMethod.Get, $"/control/api/planos/{plano.Id}/retencao", suporte)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await EnviarAsync(HttpMethod.Get, $"/control/api/organizacoes/{criada.OrganizacaoId}/retencao", suporte)).StatusCode);
        var (_, fora) = await AdministradorAsync("leitura", escopo: []);
        Assert.Equal(HttpStatusCode.NotFound, (await EnviarAsync(HttpMethod.Get, $"/control/api/organizacoes/{criada.OrganizacaoId}/retencao", fora)).StatusCode);
        Assert.Empty(await ConsultarAsync(db.OwnerConnection, "SELECT 1 FROM plataforma_planos_retencao WHERE plano_id = @p", ("p", plano.Id)));
    }
}
