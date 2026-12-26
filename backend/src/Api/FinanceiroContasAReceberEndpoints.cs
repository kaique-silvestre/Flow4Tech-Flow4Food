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

/// <summary>
/// A line of the unified list. <c>Origem</c>: repasse (operator payout), avulsa (entered by hand) or fiado (credit sale). <c>Situacao</c>: prevista, atrasada, recebida or cancelada. <c>SaldoCentavos</c> is what is still to come in;
/// <c>DiasDeAtraso</c> is zero unless atrasada. <c>Id</c> is the receivable (for fiado, the sale); <c>ClienteId</c> and <c>ClienteNome</c> only on fiado.
/// </summary>
internal sealed record ItemAReceberDto(string Origem, Guid Id, string Descricao, DateOnly VenceEm, long ValorCentavos, long RecebidoCentavos, long SaldoCentavos, string Situacao, int DiasDeAtraso, Guid? ClienteId, string? ClienteNome);

/// <summary>Count and sums (value and balance) of one situation in the filtered list.</summary>
internal sealed record TotalPorSituacaoDto(string Situacao, int Quantidade, long ValorCentavos, long SaldoCentavos);

/// <summary>The receivables and their totals. The totals cover every receivable of the filter; the list stops at 500 and <c>ItensCortados</c> says so (open ones go first, then the latest settled).</summary>
internal sealed record ListaDeContasAReceberDto(List<ItemAReceberDto> Itens, List<TotalPorSituacaoDto> Totais, bool ItensCortados);

/// <summary>A hand-entered receivable: <c>ValorCentavos</c> from one cent, <c>VenceEm</c> its due date, <c>CategoriaDeReceitaId</c> a revenue category of the chart.</summary>
internal sealed record CriarContaAReceberAvulsaRequest([property: JsonRequired] long ValorCentavos, [property: JsonRequired] DateOnly VenceEm, [property: JsonRequired] string Descricao, [property: JsonRequired] Guid CategoriaDeReceitaId);

/// <summary>A (partial) receipt: from one cent up to the balance, into the account that received; <c>RecebidoEm</c> defaults to today (never the future).</summary>
internal sealed record ReceberContaAReceberAvulsaRequest([property: JsonRequired] long ValorCentavos, [property: JsonRequired] Guid ContaFinanceiraId, DateOnly? RecebidoEm = null);

internal sealed record CancelarContaAReceberAvulsaRequest([property: JsonRequired] string Motivo);

/// <summary>A hand-entered receivable after the operation. <c>Situacao</c>: aberta, baixada or cancelada; <c>SaldoCentavos</c> is what is still owed.</summary>
internal sealed record ContaAReceberAvulsaDto(Guid Id, string Descricao, Guid CategoriaDeReceitaId, DateOnly VenceEm, long ValorCentavos, long RecebidoCentavos, long SaldoCentavos, string Situacao, string? CanceladaMotivo, DateTimeOffset CriadaEm);

/// <summary>The receipt written: the receivable and the account after it.</summary>
internal sealed record RecebimentoDeAvulsaDto(ContaAReceberAvulsaDto Conta, ContaFinanceiraDto ContaFinanceira);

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

        app.MapGet($"{Base}/todas", async (string? situacao, string? origem, DateOnly? de, DateOnly? ate, RequestContextAccessor request, GestaoDeContasAReceber contas, CancellationToken cancellationToken) =>
            {
                if (situacao is not null && !RegrasDeContaAReceber.Situacoes.Contains(situacao) || origem is not (null or RegrasDeRepasse.Repasse or RegrasDeContaAReceber.Avulsa or RegrasDeContaAReceber.Fiado))
                {
                    return Results.Json(new FinanceiroErro("invalido"), statusCode: StatusCodes.Status400BadRequest);
                }

                var r = await contas.ListarTodasAsync(request, situacao, origem, de, ate, cancellationToken);
                return Results.Ok(new ListaDeContasAReceberDto(
                    [.. r.Itens.Select(i => new ItemAReceberDto(i.Origem, i.Id, i.Descricao, i.VenceEm, i.ValorCentavos, i.RecebidoCentavos, i.SaldoCentavos, i.Situacao, i.DiasDeAtraso, i.ClienteId, i.ClienteNome))],
                    [.. r.Totais.Select(t => new TotalPorSituacaoDto(t.Situacao, t.Quantidade, t.ValorCentavos, t.SaldoCentavos))],
                    r.ItensCortados));
            })
            .WithName("listTodasContasAReceber")
            .RequireSession()
            .RequirePermission(FinanceiroPermissions.VerContasAReceber)
            .Produces<ListaDeContasAReceberDto>()
            .Produces<FinanceiroErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapPost($"{Base}/avulsas", async (CriarContaAReceberAvulsaRequest body, RequestContextAccessor request, GestaoDeContasAReceber contas, CancellationToken cancellationToken) =>
            {
                var r = await contas.CriarAvulsaAsync(request, body.ValorCentavos, body.VenceEm, body.Descricao, body.CategoriaDeReceitaId, cancellationToken);
                return r.Conta is { } conta ? Results.Json(Avulsa(conta), statusCode: StatusCodes.Status201Created) : ErroDaAvulsa(r.Resultado);
            })
            .WithName("criarContaAReceberAvulsa")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(FinanceiroPermissions.CriarContaAReceber)
            .Produces<ContaAReceberAvulsaDto>(StatusCodes.Status201Created)
            .Produces<FinanceiroErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<FinanceiroErro>(StatusCodes.Status404NotFound);

        app.MapPost($"{Base}/avulsas/{{id:guid}}/recebimentos", async (Guid id, ReceberContaAReceberAvulsaRequest body, RequestContextAccessor request, GestaoDeContasAReceber contas, CancellationToken cancellationToken) =>
            {
                var r = await contas.ReceberAvulsaAsync(request, id, body.ValorCentavos, body.RecebidoEm, body.ContaFinanceiraId, cancellationToken);
                return r is { Conta: { } conta, ContaFinanceira: { } financeira }
                    ? Results.Json(new RecebimentoDeAvulsaDto(Avulsa(conta), new ContaFinanceiraDto(financeira.Id, financeira.Nome, financeira.Tipo, financeira.Ativa, financeira.UnidadeId is null, financeira.SaldoInicialCentavos, financeira.SaldoInicialEm, financeira.SaldoCentavos)), statusCode: StatusCodes.Status201Created)
                    : ErroDaAvulsa(r.Resultado);
            })
            .WithName("receberContaAReceberAvulsa")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(FinanceiroPermissions.BaixarContaAReceber)
            .Produces<RecebimentoDeAvulsaDto>(StatusCodes.Status201Created)
            .Produces<FinanceiroErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<FinanceiroErro>(StatusCodes.Status404NotFound)
            .Produces<FinanceiroErro>(StatusCodes.Status409Conflict);

        app.MapPost($"{Base}/avulsas/{{id:guid}}/cancelamento", async (Guid id, CancelarContaAReceberAvulsaRequest body, RequestContextAccessor request, GestaoDeContasAReceber contas, CancellationToken cancellationToken) =>
            {
                var r = await contas.CancelarAvulsaAsync(request, id, body.Motivo, cancellationToken);
                return r.Conta is { } conta ? Results.Ok(Avulsa(conta)) : ErroDaAvulsa(r.Resultado);
            })
            .WithName("cancelarContaAReceberAvulsa")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(FinanceiroPermissions.CriarContaAReceber)
            .Produces<ContaAReceberAvulsaDto>()
            .Produces<FinanceiroErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<FinanceiroErro>(StatusCodes.Status404NotFound)
            .Produces<FinanceiroErro>(StatusCodes.Status409Conflict);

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

    private static ContaAReceberAvulsaDto Avulsa(ContaReceber c) =>
        new(c.Id, c.Descricao ?? "", c.CategoriaId ?? Guid.Empty, c.PrevistoEm, c.BrutoCentavos, c.RecebidoCentavos, c.Situacao == RegrasDeRepasse.Aberta ? RegrasDeContaAReceber.Saldo(c.BrutoCentavos, c.RecebidoCentavos) : 0, c.Situacao, c.CanceladaMotivo, c.CriadaEm);

    private static IResult ErroDaAvulsa(ResultadoDaContaAReceber r)
    {
        var (status, codigo) = r switch
        {
            ResultadoDaContaAReceber.NaoEncontrada => (StatusCodes.Status404NotFound, "nao-encontrado"),
            ResultadoDaContaAReceber.NaoAberta => (StatusCodes.Status409Conflict, "nao-aberta"),
            ResultadoDaContaAReceber.ContaInativa => (StatusCodes.Status409Conflict, "conta-inativa"),
            ResultadoDaContaAReceber.ExcedeSaldo => (StatusCodes.Status409Conflict, "excede-saldo"),
            ResultadoDaContaAReceber.ComRecebimento => (StatusCodes.Status409Conflict, "com-recebimento"),
            _ => (StatusCodes.Status400BadRequest, "invalido"),
        };
        return Results.Json(new FinanceiroErro(codigo), statusCode: status);
    }

    private static ContaAReceberDto Conta(ContaReceber c) =>
        new(c.Id, c.Origem, c.PagamentoId, c.Operadora ?? "", c.MetodoNome, c.BrutoCentavos, c.AbatidoCentavos, c.TaxaBp, c.TaxaFixaCentavos, c.TaxaCentavos, c.LiquidoCentavos, c.PrazoDias, c.PrazoUtil, c.PrevistoEm, c.Situacao, c.CriadaEm);
}
