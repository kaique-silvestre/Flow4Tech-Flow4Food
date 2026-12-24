using System.Text.Json.Serialization;
using Flow4Tech.Financeiro.Application;
using Flow4Tech.Financeiro.Domain;
using Flow4Tech.Identidade.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Authorization;
using Flow4Tech.Permissoes.Application;

namespace Flow4Tech.Api;

/// <summary>A financial account. <c>DaOrganizacao</c> true: it belongs to the whole organization (every unit sees it). <c>SaldoCentavos</c> is derived from the ledger, never typed.</summary>
internal sealed record ContaFinanceiraDto(Guid Id, string Nome, string Tipo, bool Ativa, bool DaOrganizacao, long SaldoInicialCentavos, DateOnly SaldoInicialEm, long SaldoCentavos);

/// <summary><c>Tipo</c>: caixa, banco or operadora. The account belongs to the active unit unless <c>DaOrganizacao</c> is true. <c>SaldoInicialEm</c> defaults to today.</summary>
internal sealed record CriarContaFinanceiraRequest(string? Nome, string? Tipo, long SaldoInicialCentavos = 0, DateOnly? SaldoInicialEm = null, bool DaOrganizacao = false);

/// <summary>Each field present is changed: rename, deactivate (<c>Ativa</c> false) or reactivate. Nothing is deleted.</summary>
internal sealed record AtualizarContaFinanceiraRequest(string? Nome = null, bool? Ativa = null);

/// <summary><c>Sentido</c>: entrada or saida; <c>ValorCentavos</c> is positive. <c>CaixaEm</c> defaults to today and is never in the future.</summary>
internal sealed record LancarNaContaRequest([property: JsonRequired] string Sentido, [property: JsonRequired] long ValorCentavos, [property: JsonRequired] Guid CategoriaId, [property: JsonRequired] string Motivo, DateOnly? CaixaEm = null);

internal sealed record LancamentoDto(Guid Id, long ValorCentavos, DateOnly Competencia, DateOnly CaixaEm, Guid? CategoriaId, string Origem, Guid? OrigemId, Guid? GrupoId, string? Motivo, string Quem, DateTimeOffset Quando);

internal sealed record LinhaDoExtratoDto(LancamentoDto Lancamento, long SaldoAposCentavos);

/// <summary>The statement of a period; <c>SaldoAnteriorCentavos</c> is the balance before <c>De</c>. The last line's balance is the account's balance when the period ends today.</summary>
internal sealed record ExtratoDaContaDto(ContaFinanceiraDto Conta, DateOnly De, DateOnly Ate, long SaldoAnteriorCentavos, List<LinhaDoExtratoDto> Linhas);

internal sealed record LancamentoFeitoDto(ContaFinanceiraDto Conta, LancamentoDto Lancamento);

internal sealed record TransferirEntreContasRequest([property: JsonRequired] Guid ContaDeOrigemId, [property: JsonRequired] Guid ContaDeDestinoId, [property: JsonRequired] long ValorCentavos, [property: JsonRequired] string Motivo, DateOnly? Data = null);

internal sealed record TransferenciaFeitaDto(Guid GrupoId, ContaFinanceiraDto Origem, ContaFinanceiraDto Destino);

/// <summary>The adapter of Financeiro's question to the one authorization engine: may the caller transfer this amount (<c>conta-financeira:transferir</c>, limited by amount and daily cap).</summary>
internal sealed class DecisaoDeTransferenciaDoOperador(IAuthorizationEngine engine, IPerfisDoUsuario perfis) : IDecisaoDeTransferencia
{
    public async Task<bool> PodeAsync(IRequestContext request, long valorCentavos, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var organization = request.Organization;
        var profiles = await perfis.ListarAsync(organization, request.UserId, cancellationToken);
        var unit = organization.UnitId == Guid.Empty ? (Guid?)null : organization.UnitId;
        var decision = await engine.DecidirAsync(new Subject(request.UserId, profiles), FinanceiroPermissions.TransferirEntreContas, new Scope(organization.OrganizationId, unit), new DecisionContext(new Money(valorCentavos, "BRL")), cancellationToken);
        return decision.IsAllowed;
    }
}

internal static class FinanceiroContasEndpoints
{
    private const long Body = 32 * 1024;

    private const string Base = "/financeiro/contas-financeiras";

    public static void MapContasFinanceiras(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet(Base, async (bool? incluirInativas, RequestContextAccessor request, GestaoDeContasFinanceiras contas, CancellationToken cancellationToken) =>
                Results.Ok((await contas.ListarAsync(request, incluirInativas ?? false, cancellationToken)).Select(Conta).ToList()))
            .WithName("listContasFinanceiras")
            .RequireSession()
            .RequirePermission(FinanceiroPermissions.VerContasFinanceiras)
            .Produces<List<ContaFinanceiraDto>>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapPost(Base, async (CriarContaFinanceiraRequest body, RequestContextAccessor request, GestaoDeContasFinanceiras contas, CancellationToken cancellationToken) =>
            {
                var r = await contas.CriarAsync(request, new NovaContaFinanceira(body.Nome, body.Tipo, body.DaOrganizacao, body.SaldoInicialCentavos, body.SaldoInicialEm), cancellationToken);
                return r.Conta is { } c ? Results.Json(Conta(c), statusCode: StatusCodes.Status201Created) : Erro(r.Resultado);
            })
            .WithName("criarContaFinanceira")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(FinanceiroPermissions.GerenciarContasFinanceiras)
            .Produces<ContaFinanceiraDto>(StatusCodes.Status201Created)
            .Produces<FinanceiroErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<FinanceiroErro>(StatusCodes.Status409Conflict);

        app.MapPatch($"{Base}/{{id:guid}}", async (Guid id, AtualizarContaFinanceiraRequest body, RequestContextAccessor request, GestaoDeContasFinanceiras contas, CancellationToken cancellationToken) =>
            {
                var r = await contas.AtualizarAsync(request, id, body.Nome, body.Ativa, cancellationToken);
                return r.Conta is { } c ? Results.Ok(Conta(c)) : Erro(r.Resultado);
            })
            .WithName("atualizarContaFinanceira")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(FinanceiroPermissions.GerenciarContasFinanceiras)
            .Produces<ContaFinanceiraDto>()
            .Produces<FinanceiroErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<FinanceiroErro>(StatusCodes.Status404NotFound)
            .Produces<FinanceiroErro>(StatusCodes.Status409Conflict);

        app.MapGet($"{Base}/{{id:guid}}/extrato", async (Guid id, DateOnly? de, DateOnly? ate, RequestContextAccessor request, GestaoDeContasFinanceiras contas, IContaStore pessoas, IUnitOfWork unitOfWork, CancellationToken cancellationToken) =>
            {
                var r = await contas.ExtratoAsync(request, id, de, ate, cancellationToken);
                if (r.Extrato is not { } e)
                {
                    return Erro(r.Resultado);
                }

                var nomes = await ComprasEndpoints.NomesAsync(request, pessoas, unitOfWork, cancellationToken);
                return Results.Ok(new ExtratoDaContaDto(Conta(e.Conta), e.De, e.Ate, e.SaldoAnteriorCentavos, [.. e.Linhas.Select(l => new LinhaDoExtratoDto(Lancamento(l.Lancamento, nomes), l.SaldoAposCentavos))]));
            })
            .WithName("getExtratoDaContaFinanceira")
            .RequireSession()
            .RequirePermission(FinanceiroPermissions.VerContasFinanceiras)
            .Produces<ExtratoDaContaDto>()
            .Produces<FinanceiroErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<FinanceiroErro>(StatusCodes.Status404NotFound);

        app.MapPost($"{Base}/{{id:guid}}/lancamentos", async (Guid id, LancarNaContaRequest body, RequestContextAccessor request, GestaoDeContasFinanceiras contas, IContaStore pessoas, IUnitOfWork unitOfWork, CancellationToken cancellationToken) =>
            {
                var r = await contas.LancarAsync(request, id, body.Sentido, body.ValorCentavos, body.CategoriaId, body.Motivo, body.CaixaEm, cancellationToken);
                if (r.Conta is not { } conta || r.Lancamento is not { } lancamento)
                {
                    return Erro(r.Resultado);
                }

                var nomes = await ComprasEndpoints.NomesAsync(request, pessoas, unitOfWork, cancellationToken);
                return Results.Json(new LancamentoFeitoDto(Conta(conta), Lancamento(lancamento, nomes)), statusCode: StatusCodes.Status201Created);
            })
            .WithName("lancarNaContaFinanceira")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(FinanceiroPermissions.LancarNaConta)
            .Produces<LancamentoFeitoDto>(StatusCodes.Status201Created)
            .Produces<FinanceiroErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<FinanceiroErro>(StatusCodes.Status404NotFound)
            .Produces<FinanceiroErro>(StatusCodes.Status409Conflict);

        // The route asks only to see the accounts: the limited permission conta-financeira:transferir is asked of the engine in the handler, with the amount of the server.
        app.MapPost("/financeiro/transferencias", async (TransferirEntreContasRequest body, RequestContextAccessor request, GestaoDeContasFinanceiras contas, CancellationToken cancellationToken) =>
            {
                var r = await contas.TransferirAsync(request, body.ContaDeOrigemId, body.ContaDeDestinoId, body.ValorCentavos, body.Motivo, body.Data, cancellationToken);
                return r is { GrupoId: { } grupo, Origem: { } origem, Destino: { } destino }
                    ? Results.Json(new TransferenciaFeitaDto(grupo, Conta(origem), Conta(destino)), statusCode: StatusCodes.Status201Created)
                    : Erro(r.Resultado);
            })
            .WithName("transferirEntreContasFinanceiras")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(FinanceiroPermissions.VerContasFinanceiras)
            .Produces<TransferenciaFeitaDto>(StatusCodes.Status201Created)
            .Produces<FinanceiroErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<FinanceiroErro>(StatusCodes.Status404NotFound)
            .Produces<FinanceiroErro>(StatusCodes.Status409Conflict);
    }

    private static ContaFinanceiraDto Conta(ContaFinanceira c) => new(c.Id, c.Nome, c.Tipo, c.Ativa, c.UnidadeId is null, c.SaldoInicialCentavos, c.SaldoInicialEm, c.SaldoCentavos);

    private static LancamentoDto Lancamento(LancamentoFinanceiro l, Dictionary<Guid, string> nomes) =>
        new(l.Id, l.ValorCentavos, l.Competencia, l.CaixaEm, l.CategoriaId, l.Origem, l.OrigemId, l.GrupoId, l.Motivo, nomes.GetValueOrDefault(l.UsuarioId, "Sistema"), l.CriadoEm);

    private static IResult Erro(ResultadoDaContaFinanceira resultado)
    {
        if (resultado == ResultadoDaContaFinanceira.Negado)
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        var (status, codigo) = resultado switch
        {
            ResultadoDaContaFinanceira.NaoEncontrada => (StatusCodes.Status404NotFound, "nao-encontrado"),
            ResultadoDaContaFinanceira.NomeEmUso => (StatusCodes.Status409Conflict, "nome-em-uso"),
            ResultadoDaContaFinanceira.Inativa => (StatusCodes.Status409Conflict, "conta-inativa"),
            _ => (StatusCodes.Status400BadRequest, "invalido"),
        };
        return Results.Json(new FinanceiroErro(codigo), statusCode: status);
    }
}
