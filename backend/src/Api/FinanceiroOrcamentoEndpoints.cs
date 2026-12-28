using System.Text.Json.Serialization;
using Flow4Tech.Financeiro.Application;
using Flow4Tech.Financeiro.Domain;
using Flow4Tech.Identidade.Application;

namespace Flow4Tech.Api;

/// <summary>
/// One expense category in the month. Without a budget <c>OrcadoCentavos</c>, <c>FaltaCentavos</c> and <c>Percentual</c> are null and only what was spent is said. <c>FaltaCentavos</c> is negative when the spending went over.
/// <c>Faixa</c> is the highest band reached: 0, 80 or 100.
/// </summary>
internal sealed record CategoriaDoOrcamentoDto(Guid CategoriaId, string Categoria, string Grupo, bool Ativa, long? OrcadoCentavos, long GastoCentavos, long? FaltaCentavos, int? Percentual, int Faixa);

/// <summary>
/// The budget of the active unit in the month that starts on <c>Mes</c>. <c>GastoCentavos</c> is the operating expense of the DRE by accrual in the same month; <c>GastoComOrcamentoCentavos</c> is the part of it in categories
/// that have a budget, and <c>FaltaCentavos</c> = <c>OrcadoCentavos</c> less that part. <c>CopiaveisDoMesAnterior</c>: how many categories a copy of the month before would fill.
/// </summary>
internal sealed record OrcamentoDoMesDto(DateOnly Mes, long OrcadoCentavos, long GastoCentavos, long GastoComOrcamentoCentavos, long FaltaCentavos, int CopiaveisDoMesAnterior, List<CategoriaDoOrcamentoDto> Categorias);

/// <summary><c>ValorCentavos</c> null takes the budget of the category away.</summary>
internal sealed record ItemDoOrcamentoRequest([property: JsonRequired] Guid CategoriaDeDespesaId, [property: JsonRequired] long? ValorCentavos);

/// <summary><c>Mes</c>: any day of the month. Only the categories sent change.</summary>
internal sealed record DefinirOrcamentoRequest([property: JsonRequired] DateOnly Mes, [property: JsonRequired] List<ItemDoOrcamentoRequest> Itens);

/// <summary><c>Mes</c>: any day of the month that RECEIVES the copy.</summary>
internal sealed record CopiarOrcamentoRequest([property: JsonRequired] DateOnly Mes);

internal sealed record OrcamentoCopiadoDto(int Copiadas);

/// <summary>Budget by expense category (F4-0370), under the switchable area <c>orcamento</c>, off by default.</summary>
internal static class FinanceiroOrcamentoEndpoints
{
    private const long Body = 32 * 1024;

    private const string Base = "/financeiro/orcamento";

    public static void MapOrcamento(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet(Base, async (DateOnly? mes, RequestContextAccessor request, GestaoDoOrcamento orcamento, CancellationToken cancellationToken) =>
            {
                var r = await orcamento.ConsultarAsync(request, mes, cancellationToken);
                return r.Orcamento is { } o ? Results.Ok(Dto(o)) : Erro(r.Resultado);
            })
            .WithName("getOrcamento")
            .RequireSession()
            .RequirePermission(FinanceiroPermissions.VerOrcamento)
            .Produces<OrcamentoDoMesDto>()
            .Produces<FinanceiroErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapPut(Base, async (DefinirOrcamentoRequest body, RequestContextAccessor request, GestaoDoOrcamento orcamento, CancellationToken cancellationToken) =>
            {
                var r = await orcamento.DefinirAsync(request, body.Mes, [.. body.Itens.Select(i => new MudancaDoOrcamento(i.CategoriaDeDespesaId, i.ValorCentavos))], cancellationToken);
                return r == ResultadoDoOrcamento.Ok ? Results.NoContent() : Erro(r);
            })
            .WithName("definirOrcamento")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(FinanceiroPermissions.GerenciarOrcamento)
            .Produces(StatusCodes.Status204NoContent)
            .Produces<FinanceiroErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<FinanceiroErro>(StatusCodes.Status404NotFound);

        app.MapPost(Base + "/copia", async (CopiarOrcamentoRequest body, RequestContextAccessor request, GestaoDoOrcamento orcamento, CancellationToken cancellationToken) =>
            {
                var r = await orcamento.CopiarDoMesAnteriorAsync(request, body.Mes, cancellationToken);
                return r.Resultado == ResultadoDoOrcamento.Ok ? Results.Ok(new OrcamentoCopiadoDto(r.Copiadas)) : Erro(r.Resultado);
            })
            .WithName("copiarOrcamentoDoMesAnterior")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(FinanceiroPermissions.GerenciarOrcamento)
            .Produces<OrcamentoCopiadoDto>()
            .Produces<FinanceiroErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);
    }

    private static OrcamentoDoMesDto Dto(OrcamentoDoMes o)
    {
        var comOrcamento = o.Linhas.Where(l => l.OrcadoCentavos is not null).ToList();
        var orcado = comOrcamento.Sum(l => l.OrcadoCentavos!.Value);
        var gasto = comOrcamento.Sum(l => l.GastoCentavos);
        return new OrcamentoDoMesDto(
            o.Mes,
            orcado,
            o.Linhas.Sum(l => l.GastoCentavos),
            gasto,
            orcado - gasto,
            o.CopiaveisDoMesAnterior,
            [.. o.Linhas.Select(l => new CategoriaDoOrcamentoDto(l.CategoriaId, l.Categoria, l.Grupo, l.Ativa, l.OrcadoCentavos, l.GastoCentavos, l.FaltaCentavos, l.Percentual, l.Faixa))]);
    }

    private static IResult Erro(ResultadoDoOrcamento resultado) =>
        resultado == ResultadoDoOrcamento.NaoEncontrada
            ? Results.Json(new FinanceiroErro("nao-encontrado"), statusCode: StatusCodes.Status404NotFound)
            : Results.Json(new FinanceiroErro("invalido"), statusCode: StatusCodes.Status400BadRequest);
}
