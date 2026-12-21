using Flow4Tech.Plataforma.Application;
using Flow4Tech.Plataforma.Domain;

namespace Flow4Tech.Api;

internal sealed record VisaoGeralDiaResponse(DateOnly Dia, int Comandas);

internal sealed record VisaoGeralAtencaoResponse(Guid OrganizacaoId, string Nome, string Nivel, string Motivo);

internal sealed record VisaoGeralUsoResponse(Guid OrganizacaoId, string Nome, string Situacao, int Unidades, int Usuarios, int ComandasHoje, int ComandasNoPeriodo, DateTimeOffset? UltimoAcesso);

internal sealed record VisaoGeralReceitaResponse(long MrrEmCentavos, long EmAtrasoEmCentavos, string Moeda);

/// <summary>The cockpit numbers. <c>EmAtraso</c> counts the active subscriptions past their due date; <c>Receita</c> (MRR and money in delay) only for an administrator with <c>cobranca:ver</c>, else null.</summary>
internal sealed record VisaoGeralResponse(
    int Ativas,
    int? EmTeste,
    int? EmTesteAcabando,
    int ComandasHoje,
    IReadOnlyList<VisaoGeralDiaResponse> Serie,
    IReadOnlyList<VisaoGeralAtencaoResponse> Atencao,
    IReadOnlyList<VisaoGeralUsoResponse> Uso,
    int Total,
    int Pagina,
    int Tamanho,
    int EmAtraso,
    VisaoGeralReceitaResponse? Receita);

/// <summary>The cockpit (F4-0282): aggregates by the platform credential's narrow functions, the scope of the administrator applied. Needs <c>plataforma:ver</c>.</summary>
internal static class ControlVisaoGeralEndpoints
{
    public static void MapControlVisaoGeral(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet("/control/api/visao-geral", async (string? busca, string? situacao, int? pagina, int? tamanho, HttpContext http, CockpitDaPlataforma cockpit, CancellationToken cancellationToken) =>
            {
                if ((busca is not null && busca.Length > 200) || (situacao is not null && situacao != "todas" && !(SituacaoDaOrganizacao.Todas.Contains(situacao) || situacao == SituacaoDaOrganizacao.EmAtraso)))
                {
                    return Results.BadRequest();
                }

                var c = await cockpit.LerAsync(http.Administrador()!.AdministradorId, busca, situacao, pagina ?? 1, tamanho ?? CockpitDaPlataforma.TamanhoPadrao, cancellationToken);
                http.Response.Headers.CacheControl = "no-store";
                return Results.Ok(new VisaoGeralResponse(
                    c.Ativas,
                    c.EmTeste,
                    c.EmTesteAcabando,
                    c.ComandasHoje,
                    [.. c.Serie.Select(d => new VisaoGeralDiaResponse(d.Dia, d.Comandas))],
                    [.. c.Atencao.Select(a => new VisaoGeralAtencaoResponse(a.OrganizacaoId, a.Nome, a.Nivel, a.Motivo))],
                    [.. c.Uso.Itens.Select(u => new VisaoGeralUsoResponse(u.OrganizacaoId, u.Nome, u.Situacao, u.Unidades, u.Usuarios, u.ComandasHoje, u.ComandasNoPeriodo, u.UltimoAcesso))],
                    c.Uso.Total,
                    c.Uso.Pagina,
                    c.Uso.Tamanho,
                    c.EmAtraso,
                    c.Receita is { } r ? new VisaoGeralReceitaResponse(r.MrrEmCentavos, r.EmAtrasoEmCentavos, r.Moeda) : null));
            })
            .WithName("controlVisaoGeral")
            .RequireControlSession(PermissoesDaPlataforma.PlataformaVer)
            .Produces<VisaoGeralResponse>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);
    }
}
