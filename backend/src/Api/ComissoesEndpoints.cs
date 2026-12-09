using System.Text.Json.Serialization;
using Flow4Tech.Equipe.Application;
using Flow4Tech.Equipe.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Authorization;
using Flow4Tech.Permissoes.Application;

namespace Flow4Tech.Api;

/// <summary>
/// One commission entry. <c>Tipo</c>: venda (one per closed comanda) or estorno (negative, carries a refund made after the sale entry was sent). <c>Situacao</c>: aberta, paga (sent to the bill
/// <c>ContaPagarId</c>), revertida or excluida. <c>ValorOriginalCentavos</c> is what the rule gave; <c>ValorCentavos</c> what is owed now. <c>Percentual</c>, <c>BaseCentavos</c> and the two options are the rule
/// that was applied, frozen on the entry.
/// </summary>
internal sealed record LancamentoDeComissaoDto(
    Guid Id,
    Guid UnidadeId,
    Guid ComandaId,
    int ComandaNumero,
    Guid GarcomId,
    string GarcomNome,
    string Tipo,
    long TotalCentavos,
    long BaseCentavos,
    decimal Percentual,
    bool IncluiTaxaDeServico,
    bool AbateDescontos,
    long ValorOriginalCentavos,
    long ValorCentavos,
    long RevertidoCentavos,
    string Situacao,
    string? Motivo,
    Guid? ContaPagarId,
    DateTimeOffset FechadaEm,
    DateTimeOffset? PagaEm,
    int Versao);

/// <summary>Per waiter over the filtered entries: sales that stand, total sold, average ticket, commission owed (<c>AbertaCentavos</c>, refunds net) and sent to the bills to pay (<c>PagaCentavos</c>).</summary>
internal sealed record ResumoDoGarcomDto(Guid GarcomId, string Nome, int Vendas, long VendidoCentavos, long TicketMedioCentavos, long AbertaCentavos, long PagaCentavos);

internal sealed record ListaDeComissoesDto(List<LancamentoDeComissaoDto> Lancamentos, List<ResumoDoGarcomDto> Resumo);

internal sealed record AjustarComissaoRequest([property: JsonRequired] long ValorCentavos, [property: JsonRequired] string Motivo, [property: JsonRequired] int Versao);

internal sealed record ExcluirComissaoRequest([property: JsonRequired] string Motivo, [property: JsonRequired] int Versao);

/// <summary>Sends the open entries of the waiter in the active unit to the bills to pay as one bill due on <c>VenceEm</c>. Without <c>LancamentoIds</c> it sends all of them.</summary>
internal sealed record PagarComissoesRequest([property: JsonRequired] Guid GarcomId, [property: JsonRequired] DateOnly VenceEm, List<Guid>? LancamentoIds = null);

internal sealed record ComissaoPagaDto(Guid ContaPagarId, long ValorCentavos, int Lancamentos);

internal sealed record ComissoesErro(string Codigo);

/// <summary>The adapter of Equipe's question to the one authorization engine: may the caller move this many cents of commission (<c>comissao:ajustar</c>, limited by amount).</summary>
internal sealed class DecisaoDeAjusteDeComissaoDoOperador(IAuthorizationEngine engine, IPerfisDoUsuario perfis) : IDecisaoDeAjusteDeComissao
{
    public async Task<bool> PodeAsync(IRequestContext request, long valorCentavos, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var organization = request.Organization;
        var profiles = await perfis.ListarAsync(organization, request.UserId, cancellationToken);
        var unit = organization.UnitId == Guid.Empty ? (Guid?)null : organization.UnitId;
        var decision = await engine.DecidirAsync(new Subject(request.UserId, profiles), EquipePermissions.AjustarComissao, new Scope(organization.OrganizationId, unit), new DecisionContext(new Money(valorCentavos, "BRL")), cancellationToken);
        return decision.IsAllowed;
    }
}

internal static class ComissoesEndpoints
{
    private const long Body = 32 * 1024;

    private const string Base = "/equipe/comissoes";

    public static void MapComissoes(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet(Base, async (Guid? garcomId, string? situacao, DateOnly? de, DateOnly? ate, int? limite, RequestContextAccessor request, GestaoDeComissoes comissoes, CancellationToken cancellationToken) =>
            {
                if (!SituacaoValida(situacao))
                {
                    return Erro(ResultadoDaComissao.Invalido);
                }

                var unidade = request.Organization.UnitId == Guid.Empty ? (Guid?)null : request.Organization.UnitId;
                return Results.Ok(Dto(await comissoes.ListarAsync(request, new FiltroDeComissoes(unidade, garcomId, Situacao(situacao), de, ate, limite ?? FiltroDeComissoes.LimitePadrao), cancellationToken)));
            })
            .WithName("listComissoes")
            .RequireSession()
            .RequirePermission(EquipePermissions.VerComissoes)
            .Produces<ListaDeComissoesDto>()
            .Produces<ComissoesErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapGet($"{Base}/proprias", async (string? situacao, DateOnly? de, DateOnly? ate, int? limite, RequestContextAccessor request, GestaoDeComissoes comissoes, CancellationToken cancellationToken) =>
            {
                if (!SituacaoValida(situacao))
                {
                    return Erro(ResultadoDaComissao.Invalido);
                }

                return Results.Ok(Dto(await comissoes.ListarProprioAsync(request, new FiltroDeComissoes(Situacao: Situacao(situacao), De: de, Ate: ate, Limite: limite ?? FiltroDeComissoes.LimitePadrao), cancellationToken)));
            })
            .WithName("listComissoesProprias")
            .RequireSession()
            .RequirePermission(EquipePermissions.VerComissoesProprias)
            .Produces<ListaDeComissoesDto>()
            .Produces<ComissoesErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        // The route asks only to see the entries: the limited permission comissao:ajustar is asked of the engine in the handler, with the cents the server measured.
        app.MapPut($"{Base}/{{id:guid}}", async (Guid id, AjustarComissaoRequest body, RequestContextAccessor request, GestaoDeComissoes comissoes, CancellationToken cancellationToken) =>
                Resposta(await comissoes.AjustarAsync(request, id, body.ValorCentavos, body.Motivo, body.Versao, cancellationToken)))
            .WithName("ajustarComissao")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(EquipePermissions.VerComissoes)
            .Produces<LancamentoDeComissaoDto>()
            .Produces<ComissoesErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<ComissoesErro>(StatusCodes.Status404NotFound)
            .Produces<ComissoesErro>(StatusCodes.Status409Conflict);

        app.MapPost($"{Base}/{{id:guid}}/excluir", async (Guid id, ExcluirComissaoRequest body, RequestContextAccessor request, GestaoDeComissoes comissoes, CancellationToken cancellationToken) =>
                Resposta(await comissoes.ExcluirAsync(request, id, body.Motivo, body.Versao, cancellationToken)))
            .WithName("excluirComissao")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(EquipePermissions.VerComissoes)
            .Produces<LancamentoDeComissaoDto>()
            .Produces<ComissoesErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<ComissoesErro>(StatusCodes.Status404NotFound)
            .Produces<ComissoesErro>(StatusCodes.Status409Conflict);

        app.MapPost($"{Base}/pagar", async (PagarComissoesRequest body, RequestContextAccessor request, GestaoDeComissoes comissoes, CancellationToken cancellationToken) =>
            {
                var r = await comissoes.PagarAsync(request, body.GarcomId, body.LancamentoIds, body.VenceEm, cancellationToken);
                return r.Resultado == ResultadoDaComissao.Ok ? Results.Json(new ComissaoPagaDto(r.ContaPagarId!.Value, r.ValorCentavos, r.Lancamentos), statusCode: StatusCodes.Status201Created) : Erro(r.Resultado);
            })
            .WithName("pagarComissoes")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(EquipePermissions.PagarComissao)
            .Produces<ComissaoPagaDto>(StatusCodes.Status201Created)
            .Produces<ComissoesErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<ComissoesErro>(StatusCodes.Status404NotFound)
            .Produces<ComissoesErro>(StatusCodes.Status409Conflict);
    }

    private static bool SituacaoValida(string? situacao) => situacao is null or "todas" || FiltroDeComissoes.Situacoes.Contains(situacao, StringComparer.Ordinal);

    private static string? Situacao(string? situacao) => situacao is null or "todas" ? null : situacao;

    private static IResult Resposta(RespostaDaComissao r) => r.Resultado == ResultadoDaComissao.Ok ? Results.Ok(Dto(new LancamentoDaLista(r.Lancamento!, ""))) : Erro(r.Resultado);

    private static ListaDeComissoesDto Dto(ListaDeComissoes l) =>
        new([.. l.Lancamentos.Select(Dto)], [.. l.Resumo.Select(r => new ResumoDoGarcomDto(r.GarcomId, r.Nome, r.Vendas, r.VendidoCentavos, r.TicketMedioCentavos, r.AbertaCentavos, r.PagaCentavos))]);

    private static LancamentoDeComissaoDto Dto(LancamentoDaLista l) =>
        new(l.Lancamento.Id, l.Lancamento.UnidadeId, l.Lancamento.ComandaId, l.Lancamento.ComandaNumero, l.Lancamento.GarcomId, l.GarcomNome, l.Lancamento.Tipo, l.Lancamento.TotalCentavos, l.Lancamento.BaseCentavos, l.Lancamento.Percentual, l.Lancamento.IncluiTaxaDeServico, l.Lancamento.AbateDescontos, l.Lancamento.ValorOriginalCentavos, l.Lancamento.ValorCentavos, l.Lancamento.RevertidoCentavos, l.Lancamento.Situacao, l.Lancamento.Motivo, l.Lancamento.ContaPagarId, l.Lancamento.FechadaEm, l.Lancamento.PagaEm, l.Lancamento.Versao);

    private static IResult Erro(ResultadoDaComissao resultado)
    {
        var (status, codigo) = resultado switch
        {
            ResultadoDaComissao.NaoEncontrado => (StatusCodes.Status404NotFound, "nao-encontrado"),
            ResultadoDaComissao.VersaoDesatualizada => (StatusCodes.Status409Conflict, "versao-desatualizada"),
            ResultadoDaComissao.Encerrado => (StatusCodes.Status409Conflict, "encerrado"),
            ResultadoDaComissao.SemSaldo => (StatusCodes.Status409Conflict, "sem-saldo"),
            ResultadoDaComissao.Negado => (StatusCodes.Status403Forbidden, "negado"),
            _ => (StatusCodes.Status400BadRequest, "invalido"),
        };
        return resultado == ResultadoDaComissao.Negado ? Results.StatusCode(StatusCodes.Status403Forbidden) : Results.Json(new ComissoesErro(codigo), statusCode: status);
    }
}
