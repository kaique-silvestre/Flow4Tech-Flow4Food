using System.Text.Json.Serialization;
using Flow4Tech.Financeiro.Application;
using Flow4Tech.Financeiro.Domain;
using Flow4Tech.Identidade.Application;

namespace Flow4Tech.Api;

/// <summary>
/// A receivable. For a <c>repasse</c> the gross, fee and net are frozen from the payment of the method; <c>BrutoCentavos</c> is what is still charged (a refund lowers it, <c>AbatidoCentavos</c> is what was taken off).
/// <c>Situacao</c>: aberta, baixada or cancelada. <c>Operadora</c> is empty when the method had none.
/// </summary>
internal sealed record ContaAReceberDto(Guid Id, string Origem, Guid? PagamentoId, string Operadora, string? Metodo, long BrutoCentavos, long AbatidoCentavos, int TaxaBp, long TaxaFixaCentavos, long TaxaCentavos, long LiquidoCentavos, int PrazoDias, bool PrazoUtil, DateOnly PrevistoEm, string Situacao, DateTimeOffset CriadaEm);

/// <summary>The open receivables of one operator due the same day: what the machine statement shows as one deposit.</summary>
internal sealed record RepasseAgrupadoDto(string Operadora, DateOnly PrevistoEm, int Quantidade, long BrutoCentavos, long TaxaCentavos, long LiquidoCentavos);

/// <summary>
/// Settles open receivables with what the operator paid: <c>ValorRecebidoCentavos</c> is ONE total for the whole list, <c>RecebidoEm</c> defaults to today (never the future) and the account is the one that received.
/// <c>CategoriaDoAjusteId</c> (a category of the chart) is required only when the total differs from the expected net.
/// </summary>
internal sealed record BaixarContasAReceberRequest([property: JsonRequired] List<Guid> ContasAReceberIds, [property: JsonRequired] long ValorRecebidoCentavos, [property: JsonRequired] Guid ContaFinanceiraId, DateOnly? RecebidoEm = null, Guid? CategoriaDoAjusteId = null);

internal sealed record BaixaFeitaDto(Guid LoteId, long PrevistoCentavos, long RecebidoCentavos, long DiferencaCentavos, ContaFinanceiraDto Conta);

internal static class FinanceiroContasAReceberEndpoints
{
    private const long Body = 32 * 1024;

    private const string Base = "/financeiro/contas-a-receber";

    public static void MapContasAReceber(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet(Base, async (string? situacao, string? operadora, DateOnly? de, DateOnly? ate, RequestContextAccessor request, GestaoDeContasAReceber contas, CancellationToken cancellationToken) =>
                Results.Ok((await contas.ListarAsync(request, situacao, operadora, de, ate, cancellationToken)).Select(Conta).ToList()))
            .WithName("listContasAReceber")
            .RequireSession()
            .RequirePermission(FinanceiroPermissions.VerContasAReceber)
            .Produces<List<ContaAReceberDto>>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapGet($"{Base}/repasses", async (DateOnly? de, DateOnly? ate, RequestContextAccessor request, GestaoDeContasAReceber contas, CancellationToken cancellationToken) =>
                Results.Ok((await contas.AgruparAsync(request, de, ate, cancellationToken)).Select(g => new RepasseAgrupadoDto(g.Operadora, g.PrevistoEm, g.Quantidade, g.BrutoCentavos, g.TaxaCentavos, g.LiquidoCentavos)).ToList()))
            .WithName("listRepassesAReceber")
            .RequireSession()
            .RequirePermission(FinanceiroPermissions.VerContasAReceber)
            .Produces<List<RepasseAgrupadoDto>>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapPost($"{Base}/baixas", async (BaixarContasAReceberRequest body, RequestContextAccessor request, GestaoDeContasAReceber contas, CancellationToken cancellationToken) =>
            {
                var r = await contas.BaixarAsync(request, body.ContasAReceberIds, body.ValorRecebidoCentavos, body.RecebidoEm, body.ContaFinanceiraId, body.CategoriaDoAjusteId, cancellationToken);
                if (r is not { Resultado: ResultadoDaContaAReceber.Ok, LoteId: { } lote, Conta: { } conta })
                {
                    var (status, codigo) = r.Resultado switch
                    {
                        ResultadoDaContaAReceber.NaoEncontrada => (StatusCodes.Status404NotFound, "nao-encontrado"),
                        ResultadoDaContaAReceber.NaoAberta => (StatusCodes.Status409Conflict, "nao-aberta"),
                        ResultadoDaContaAReceber.ContaInativa => (StatusCodes.Status409Conflict, "conta-inativa"),
                        _ => (StatusCodes.Status400BadRequest, "invalido"),
                    };
                    return Results.Json(new FinanceiroErro(codigo), statusCode: status);
                }

                return Results.Json(new BaixaFeitaDto(lote, r.PrevistoCentavos, r.RecebidoCentavos, r.DiferencaCentavos, new ContaFinanceiraDto(conta.Id, conta.Nome, conta.Tipo, conta.Ativa, conta.UnidadeId is null, conta.SaldoInicialCentavos, conta.SaldoInicialEm, conta.SaldoCentavos)), statusCode: StatusCodes.Status201Created);
            })
            .WithName("baixarContasAReceber")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(FinanceiroPermissions.BaixarContaAReceber)
            .Produces<BaixaFeitaDto>(StatusCodes.Status201Created)
            .Produces<FinanceiroErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<FinanceiroErro>(StatusCodes.Status404NotFound)
            .Produces<FinanceiroErro>(StatusCodes.Status409Conflict);
    }

    private static ContaAReceberDto Conta(ContaReceber c) =>
        new(c.Id, c.Origem, c.PagamentoId, c.Operadora ?? "", c.MetodoNome, c.BrutoCentavos, c.AbatidoCentavos, c.TaxaBp, c.TaxaFixaCentavos, c.TaxaCentavos, c.LiquidoCentavos, c.PrazoDias, c.PrazoUtil, c.PrevistoEm, c.Situacao, c.CriadaEm);
}
