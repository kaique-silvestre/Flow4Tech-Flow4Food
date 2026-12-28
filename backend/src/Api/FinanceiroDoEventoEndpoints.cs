using System.Text.Json.Serialization;
using Flow4Tech.Calendario.Application;
using Flow4Tech.Calendario.Domain;

namespace Flow4Tech.Api;

/// <summary>A cost of an event in cents. <c>PrevistoCentavos</c> is what was planned, <c>RealCentavos</c> what was spent (only on a plain event or on one date of a series).</summary>
/// <summary><c>ContaGerada</c>: a bill to pay of this cost and date stands, so another one is not generated. <c>Conta</c>: that bill as it is now, or the last one when it was cancelled; null when there was none
/// or when the caller may not see bills.</summary>
internal sealed record CustoDoEventoDto(Guid Id, string Descricao, long? PrevistoCentavos, long? RealCentavos, bool ContaGerada, ContaDoCustoDto? Conta);

/// <summary>The bill as Financeiro has it. <c>Situacao</c>: aberta, atrasada, paga or cancelada.</summary>
internal sealed record ContaDoCustoDto(Guid Id, string Situacao, long ValorCentavos, long PagoCentavos, DateOnly VenceEm);

/// <summary>
/// <c>Data</c>: the <c>DataOriginal</c> of the occurrence of a series; null on a plain event. <c>ValorCentavos</c>: the amount on the screen (the real one when there is one, otherwise the planned), refused with
/// 409 when the cost no longer says that.
/// </summary>
internal sealed record GerarContaDoEventoRequest(
    [property: JsonRequired] Guid CustoId,
    [property: JsonRequired] long ValorCentavos,
    [property: JsonRequired] DateOnly VenceEm,
    [property: JsonRequired] Guid CategoriaId,
    DateOnly? Data = null);

/// <summary>
/// The money side of an event, never part of the common calendar answers. <c>Data</c> null = the plain event, or the default of the series. <c>Motivo</c> (nao-e-evento, sem-unidade, outra-unidade,
/// sem-horario) says why the event cannot carry values, and none comes then. <c>Origem</c>: nenhuma, evento, serie (inherited) or data (values of this date alone). <c>Versao</c> goes back on the save of
/// this same scope; 0 = it has nothing of its own yet. <c>RealCentavos</c> is null while no cost has a real value. <c>TiposUsados</c>/<c>AtracoesUsadas</c>: what the unit wrote before.
/// </summary>
internal sealed record FinanceiroDoEventoDto(
    Guid ItemId,
    DateOnly? Data,
    bool Recorrente,
    string? Motivo,
    string Origem,
    string? Tipo,
    string? Atracao,
    List<CustoDoEventoDto> Custos,
    long? CouvertCentavos,
    Guid? ProdutoId,
    string? ProdutoNome,
    long? ConsumacaoMinimaCentavos,
    long PrevistoCentavos,
    long? RealCentavos,
    int Versao,
    List<string> TiposUsados,
    List<string> AtracoesUsadas);

/// <summary><c>CustoId</c> is the <c>Id</c> read before (a cost keeps its identity); omitted = a new cost. At least one of the two values.</summary>
internal sealed record SalvarCustoDoEventoRequest(string? Descricao, long? PrevistoCentavos = null, long? RealCentavos = null, Guid? CustoId = null);

/// <summary><c>Data</c> null = the plain event or the default of the series; otherwise the <c>DataOriginal</c> of one occurrence. The whole content is replaced. <c>ProdutoId</c>: the menu product that stands for the cover charge.</summary>
internal sealed record SalvarFinanceiroDoEventoRequest(
    DateOnly? Data = null,
    string? Tipo = null,
    string? Atracao = null,
    List<SalvarCustoDoEventoRequest>? Custos = null,
    long? CouvertCentavos = null,
    Guid? ProdutoId = null,
    long? ConsumacaoMinimaCentavos = null,
    int Versao = 0);

internal static class FinanceiroDoEventoEndpoints
{
    private const string Rota = "/calendario/itens/{id:guid}/financeiro";

    private const long Body = 16_384;

    public static void MapFinanceiroDoEvento(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.MapGet(Rota, async (Guid id, DateOnly? data, RequestContextAccessor request, GestaoDoFinanceiroDoEvento financeiro, CancellationToken cancellationToken) =>
            {
                // An event that cannot carry money is an answer here (the screen explains what is missing), not an error.
                var r = await financeiro.ObterAsync(request, id, data, cancellationToken);
                return r.Visao is { } visao ? Results.Ok(Dto(visao)) : Erro(r);
            })
            .WithName("getFinanceiroDoEvento")
            .RequireSession()
            .RequirePermission(EventoPermissions.VerResultado)
            .Produces<FinanceiroDoEventoDto>()
            .Produces<CalendarioErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<CalendarioErro>(StatusCodes.Status404NotFound);

        app.MapPut(Rota, async (Guid id, SalvarFinanceiroDoEventoRequest body, RequestContextAccessor request, GestaoDoFinanceiroDoEvento financeiro, CancellationToken cancellationToken) =>
            {
                var dados = new DadosDoFinanceiro(
                    body.Tipo,
                    body.Atracao,
                    [.. (body.Custos ?? []).Select(c => new DadosDoCusto(c.CustoId, c.Descricao, c.PrevistoCentavos, c.RealCentavos))],
                    body.CouvertCentavos,
                    body.ProdutoId,
                    body.ConsumacaoMinimaCentavos,
                    body.Versao);
                return Resposta(await financeiro.SalvarAsync(request, id, body.Data, dados, cancellationToken));
            })
            .WithName("salvarFinanceiroDoEvento")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(EventoPermissions.EditarFinanceiro)
            .Produces<FinanceiroDoEventoDto>()
            .Produces<CalendarioErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<CalendarioErro>(StatusCodes.Status404NotFound)
            .Produces<CalendarioErro>(StatusCodes.Status409Conflict);

        // One date of a series goes back to the values of the series.
        app.MapDelete(Rota, async (Guid id, DateOnly data, int versao, RequestContextAccessor request, GestaoDoFinanceiroDoEvento financeiro, CancellationToken cancellationToken) =>
                Resposta(await financeiro.RemoverDaDataAsync(request, id, data, versao, cancellationToken)))
            .WithName("removerFinanceiroDaData")
            .RequireSession()
            .RequirePermission(EventoPermissions.EditarFinanceiro)
            .Produces<FinanceiroDoEventoDto>()
            .Produces<CalendarioErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<CalendarioErro>(StatusCodes.Status404NotFound)
            .Produces<CalendarioErro>(StatusCodes.Status409Conflict);

        // Repeating it answers with the bill that already exists. The handler also asks for conta-pagar:criar (a route declares one permission).
        app.MapPost(Rota + "/contas", async (Guid id, GerarContaDoEventoRequest body, RequestContextAccessor request, GestaoDoFinanceiroDoEvento financeiro, CancellationToken cancellationToken) =>
                Resposta(await financeiro.GerarContaAsync(request, id, body.Data, new DadosDaContaDoCusto(body.CustoId, body.ValorCentavos, body.VenceEm, body.CategoriaId), cancellationToken)))
            .WithName("gerarContaDoEvento")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(EventoPermissions.EditarFinanceiro)
            .Produces<FinanceiroDoEventoDto>()
            .Produces<CalendarioErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<CalendarioErro>(StatusCodes.Status404NotFound)
            .Produces<CalendarioErro>(StatusCodes.Status409Conflict);
    }

    private static IResult Resposta(RespostaDoFinanceiro r) => r.Resultado == ResultadoDoFinanceiro.Ok ? Results.Ok(Dto(r.Visao!)) : Erro(r);

    private static IResult Erro(RespostaDoFinanceiro r) => r.Resultado switch
    {
        ResultadoDoFinanceiro.NaoEncontrado => Erro("nao-encontrado", StatusCodes.Status404NotFound),
        ResultadoDoFinanceiro.VersaoDesatualizada => Erro("versao-desatualizada", StatusCodes.Status409Conflict),
        ResultadoDoFinanceiro.Negado => Results.StatusCode(StatusCodes.Status403Forbidden),
        ResultadoDoFinanceiro.CustoComConta => Erro("custo-com-conta", StatusCodes.Status409Conflict),
        ResultadoDoFinanceiro.NaoAceita => Erro(r.Visao!.Motivo!, StatusCodes.Status409Conflict),
        _ => Erro("invalido", StatusCodes.Status400BadRequest),
    };

    private static IResult Erro(string codigo, int status) => Results.Json(new CalendarioErro(codigo), statusCode: status);

    private static FinanceiroDoEventoDto Dto(VisaoDoFinanceiro v)
    {
        var f = v.Financeiro;
        var contas = v.Contas.ToDictionary(c => c.CustoId);
        return new FinanceiroDoEventoDto(
            v.ItemId,
            v.Data,
            v.Recorrente,
            v.Motivo,
            v.Origem switch
            {
                OrigemDoFinanceiro.Evento => "evento",
                OrigemDoFinanceiro.Serie => "serie",
                OrigemDoFinanceiro.Data => "data",
                _ => "nenhuma",
            },
            f?.Tipo,
            f?.Atracao,
            [.. (f?.Custos ?? []).Select(c => Custo(c, contas.GetValueOrDefault(c.Id)))],
            f?.CouvertCentavos,
            f?.CouvertProdutoId,
            v.ProdutoNome,
            f?.ConsumacaoMinimaCentavos,
            f?.PrevistoCentavos ?? 0,
            f?.RealCentavos,
            v.Versao,
            [.. v.Sugestoes.Tipos],
            [.. v.Sugestoes.Atracoes]);
    }

    private static CustoDoEventoDto Custo(CustoDoEvento c, ContaVista? vista) => new(
        c.Id,
        c.Descricao,
        c.PrevistoCentavos,
        c.RealCentavos,
        vista is { Viva: true },
        vista?.Conta is { } b ? new ContaDoCustoDto(b.Conta.Id, b.Situacao, b.Conta.ValorCentavos, b.Conta.PagoCentavos, b.Conta.VenceEm) : null);
}
