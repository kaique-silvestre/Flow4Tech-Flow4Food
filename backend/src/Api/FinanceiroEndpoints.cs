using System.Text.Json.Serialization;
using Flow4Tech.Financeiro.Application;
using Flow4Tech.Financeiro.Domain;
using Flow4Tech.Identidade.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Authorization;
using Flow4Tech.Permissoes.Application;

namespace Flow4Tech.Api;

/// <summary>A category of the chart of accounts. <c>Tipo</c>: receita or despesa; <c>Grupo</c>: the code of the fixed DRE group it sits under.</summary>
internal sealed record CategoriaDeDespesaDto(Guid Id, string Nome, bool Ativo, string Tipo, string Grupo);

/// <summary><c>Tipo</c> defaults to despesa and <c>Grupo</c> to the type's catch-all group (outras, receitas).</summary>
internal sealed record CriarCategoriaDeDespesaRequest(string? Nome, string? Tipo = null, string? Grupo = null);

/// <summary>Each field present is changed: rename, move to another group of the same type, deactivate or reactivate.</summary>
internal sealed record AtualizarCategoriaDeDespesaRequest(string? Nome = null, string? Grupo = null, bool? Ativo = null);

internal sealed record PartilhaDoRateioRequest([property: JsonRequired] Guid UnidadeDoRateioId, [property: JsonRequired] int PercentualBp);

/// <summary>The shares, in order, each in basis points (10000 = 100%); they add up to exactly 10000.</summary>
internal sealed record RatearContaRequest([property: JsonRequired] List<PartilhaDoRateioRequest> Partilhas);

internal sealed record ValorDoRateioDto(Guid UnidadeDoRateioId, int PercentualBp, long ValorCentavos);

/// <summary>The split of the bill; empty when it is not split. The amounts add up to the bill, the remainder in cents going to the first shares.</summary>
internal sealed record RateioDaContaDto(List<ValorDoRateioDto> Partilhas);

/// <summary><c>Situacao</c>: aberta, atrasada (open and past due), paga or cancelada. <c>PagoCentavos</c> is what was paid and not reversed. <c>CompraId</c> is the purchase that generated it; <c>Pendencia</c> says the purchase was reversed after a payment and a person must settle the bill.</summary>
internal sealed record ContaAPagarDto(
    Guid Id,
    Guid GrupoId,
    int Parcela,
    int Parcelas,
    string Tipo,
    string Descricao,
    Guid CategoriaId,
    string Categoria,
    long ValorCentavos,
    long PagoCentavos,
    long SaldoCentavos,
    DateOnly VenceEm,
    string Situacao,
    int Versao,
    string? MotivoDoCancelamento,
    Guid? CompraId = null,
    string? Pendencia = null);

/// <summary>Over every bill the filter matches, not only the page. Cancelled bills count only in <c>Quantidade</c>.</summary>
internal sealed record TotaisDeContasDto(int Quantidade, long ValorCentavos, long PagoCentavos, long SaldoCentavos, long AtrasadoCentavos);

internal sealed record ListaDeContasAPagarDto(List<ContaAPagarDto> Contas, TotaisDeContasDto Totais);

internal sealed record CriadasContasAPagarDto(List<ContaAPagarDto> Contas);

internal sealed record EstornoDoPagamentoDto(string Quem, DateTimeOffset Quando, string Motivo);

internal sealed record PagamentoDaContaDto(Guid Id, long ValorCentavos, string Metodo, DateOnly PagoEm, string Quem, DateTimeOffset Quando, EstornoDoPagamentoDto? Estorno);

internal sealed record AnexoDaContaDto(Guid Id, string Nome, string Tipo, int Tamanho, DateTimeOffset Quando);

internal sealed record DetalheDaContaAPagarDto(ContaAPagarDto Conta, List<PagamentoDaContaDto> Pagamentos, List<AnexoDaContaDto> Anexos);

/// <summary>
/// <c>Parcelas</c> (2 to 60) splits <c>ValorCentavos</c>, the total, over monthly due dates from <c>VenceEm</c>; <c>RepetirMensalmente</c> (2 to 24) repeats the same amount monthly; at most one of them.
/// </summary>
internal sealed record CriarContaAPagarRequest([property: JsonRequired] Guid CategoriaId, [property: JsonRequired] long ValorCentavos, [property: JsonRequired] DateOnly VenceEm, string? Descricao = null, int? Parcelas = null, int? RepetirMensalmente = null);

internal sealed record AlterarContaAPagarRequest([property: JsonRequired] Guid CategoriaId, [property: JsonRequired] long ValorCentavos, [property: JsonRequired] DateOnly VenceEm, [property: JsonRequired] int Versao, string? Descricao = null);

/// <summary><c>Metodo</c>: dinheiro, pix, transferencia, cartao, boleto, debito-automatico or outro. <c>PagoEm</c> defaults to today and is never in the future. <c>ContaFinanceiraId</c> is the financial account the money leaves (F4-0299).</summary>
internal sealed record PagarContaRequest([property: JsonRequired] long ValorCentavos, [property: JsonRequired] Guid ContaFinanceiraId, string? Metodo = null, DateOnly? PagoEm = null);

internal sealed record MotivoDaContaRequest([property: JsonRequired] string Motivo);

/// <summary><c>ConteudoBase64</c>: a PDF, PNG or JPEG of up to 512 KiB, known by its content.</summary>
internal sealed record AnexarArquivoRequest(string? Nome, string? ConteudoBase64);

internal sealed record FinanceiroErro(string Codigo);

/// <summary>
/// The adapter of Financeiro's question to the one authorization engine: may the caller pay this amount (<c>conta-pagar:pagar</c>, limited by amount and daily cap). The module measures the amount from the stored
/// balance; this only carries it to the engine inside the unit of work in progress, where a daily cap is reserved.
/// </summary>
internal sealed class DecisaoDePagamentoDoOperador(IAuthorizationEngine engine, IPerfisDoUsuario perfis) : IDecisaoDePagamento
{
    public async Task<bool> PodeAsync(IRequestContext request, long valorCentavos, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var organization = request.Organization;
        var profiles = await perfis.ListarAsync(organization, request.UserId, cancellationToken);
        var unit = organization.UnitId == Guid.Empty ? (Guid?)null : organization.UnitId;
        var decision = await engine.DecidirAsync(new Subject(request.UserId, profiles), FinanceiroPermissions.PagarConta, new Scope(organization.OrganizationId, unit), new DecisionContext(new Money(valorCentavos, "BRL")), cancellationToken);
        return decision.IsAllowed;
    }
}

internal static class FinanceiroEndpoints
{
    private const long Body = 32 * 1024;

    // The file in base64 plus the small fields.
    private const long BodyDoAnexo = (RegrasDeContaAPagar.MaximoDoAnexo * 4 / 3) + (32 * 1024);

    private const string Base = "/financeiro/contas-a-pagar";

    public static void MapFinanceiro(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet("/financeiro/categorias", async (string? tipo, RequestContextAccessor request, GestaoDeCategoriasDeDespesa categorias, CancellationToken cancellationToken) =>
            {
                // Without a type, what a bill can use (the expense categories); "todas" is the whole chart.
                if (tipo is not (null or "todas") && !PlanoDeContas.TipoValido(tipo))
                {
                    return Results.Json(new FinanceiroErro("invalido"), statusCode: StatusCodes.Status400BadRequest);
                }

                var lista = await categorias.ListarPlanoAsync(request, tipo switch { null => PlanoDeContas.Despesa, "todas" => null, _ => tipo }, cancellationToken);
                return Results.Ok(lista.Select(Categoria).ToList());
            })
            .WithName("listCategoriasDeDespesa")
            .RequireSession()
            .RequirePermission(FinanceiroPermissions.VerContas)
            .Produces<List<CategoriaDeDespesaDto>>()
            .Produces<FinanceiroErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapPost("/financeiro/categorias", async (CriarCategoriaDeDespesaRequest body, RequestContextAccessor request, GestaoDeCategoriasDeDespesa categorias, CancellationToken cancellationToken) =>
                ResultadoDaCategoriaEm(await categorias.CriarAsync(request, body.Nome, body.Tipo, body.Grupo, cancellationToken), StatusCodes.Status201Created))
            .WithName("criarCategoriaDeDespesa")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(FinanceiroPermissions.GerenciarCategorias)
            .Produces<CategoriaDeDespesaDto>(StatusCodes.Status201Created)
            .Produces<FinanceiroErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<FinanceiroErro>(StatusCodes.Status409Conflict);

        app.MapPatch("/financeiro/categorias/{id:guid}", async (Guid id, AtualizarCategoriaDeDespesaRequest body, RequestContextAccessor request, GestaoDeCategoriasDeDespesa categorias, CancellationToken cancellationToken) =>
                ResultadoDaCategoriaEm(await categorias.AtualizarAsync(request, id, new MudancaDeCategoria(body.Nome, body.Grupo, body.Ativo), cancellationToken), StatusCodes.Status200OK))
            .WithName("atualizarCategoriaDeDespesa")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(FinanceiroPermissions.GerenciarCategorias)
            .Produces<CategoriaDeDespesaDto>()
            .Produces<FinanceiroErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<FinanceiroErro>(StatusCodes.Status404NotFound)
            .Produces<FinanceiroErro>(StatusCodes.Status409Conflict);

        app.MapDelete("/financeiro/categorias/{id:guid}", async (Guid id, RequestContextAccessor request, GestaoDeCategoriasDeDespesa categorias, CancellationToken cancellationToken) =>
            {
                var r = await categorias.ApagarAsync(request, id, cancellationToken);
                return r.Resultado == ResultadoDaCategoria.Ok ? Results.NoContent() : ResultadoDaCategoriaEm(r, StatusCodes.Status200OK);
            })
            .WithName("apagarCategoriaDeDespesa")
            .RequireSession()
            .RequirePermission(FinanceiroPermissions.GerenciarCategorias)
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<FinanceiroErro>(StatusCodes.Status404NotFound)
            .Produces<FinanceiroErro>(StatusCodes.Status409Conflict);

        app.MapGet(Base + "/{id:guid}/rateio", async (Guid id, RequestContextAccessor request, RateioDeContasAPagar rateio, CancellationToken cancellationToken) =>
                RateioEm(await rateio.ListarAsync(request, id, cancellationToken)))
            .WithName("verRateioDaConta")
            .RequireSession()
            .RequirePermission(FinanceiroPermissions.VerContas)
            .Produces<RateioDaContaDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<FinanceiroErro>(StatusCodes.Status404NotFound);

        app.MapPut(Base + "/{id:guid}/rateio", async (Guid id, RatearContaRequest body, RequestContextAccessor request, RateioDeContasAPagar rateio, CancellationToken cancellationToken) =>
                RateioEm(await rateio.DefinirAsync(request, id, [.. body.Partilhas.Select(p => new PartilhaDoRateio(p.UnidadeDoRateioId, p.PercentualBp))], cancellationToken)))
            .WithName("ratearContaAPagar")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(FinanceiroPermissions.EditarConta)
            .Produces<RateioDaContaDto>()
            .Produces<FinanceiroErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<FinanceiroErro>(StatusCodes.Status404NotFound)
            .Produces<FinanceiroErro>(StatusCodes.Status409Conflict);

        app.MapGet(Base, async (string? situacao, DateOnly? de, DateOnly? ate, Guid? categoriaId, int? limite, RequestContextAccessor request, GestaoDeContasAPagar contas, GestaoDeCategoriasDeDespesa categorias, CancellationToken cancellationToken) =>
            {
                if (situacao is not null && !FiltroDeContas.Situacoes.Contains(situacao, StringComparer.Ordinal) && situacao != "todas")
                {
                    return Erro(ResultadoDaConta.Invalido);
                }

                var lista = await contas.ListarAsync(request, new FiltroDeContas(situacao is null or "todas" ? null : situacao, de, ate, categoriaId, limite ?? FiltroDeContas.LimitePadrao), cancellationToken);
                var nomes = await CategoriasAsync(request, categorias, cancellationToken);
                var t = lista.Totais;
                return Results.Ok(new ListaDeContasAPagarDto([.. lista.Contas.Select(c => Dto(c, nomes))], new TotaisDeContasDto(t.Quantidade, t.ValorCentavos, t.PagoCentavos, t.SaldoCentavos, t.AtrasadoCentavos)));
            })
            .WithName("listContasAPagar")
            .RequireSession()
            .RequirePermission(FinanceiroPermissions.VerContas)
            .Produces<ListaDeContasAPagarDto>()
            .Produces<FinanceiroErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapPost(Base, async (CriarContaAPagarRequest body, RequestContextAccessor request, GestaoDeContasAPagar contas, GestaoDeCategoriasDeDespesa categorias, CancellationToken cancellationToken) =>
            {
                var r = await contas.CriarAsync(request, new NovaContaAPagar(body.Descricao, body.CategoriaId, body.ValorCentavos, body.VenceEm, body.Parcelas, body.RepetirMensalmente), cancellationToken);
                if (r.Resultado != ResultadoDaConta.Ok)
                {
                    return Erro(r.Resultado);
                }

                var nomes = await CategoriasAsync(request, categorias, cancellationToken);
                return Results.Json(new CriadasContasAPagarDto([.. r.Contas!.Select(c => Dto(c, nomes))]), statusCode: StatusCodes.Status201Created);
            })
            .WithName("criarContaAPagar")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(FinanceiroPermissions.CriarConta)
            .Produces<CriadasContasAPagarDto>(StatusCodes.Status201Created)
            .Produces<FinanceiroErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapGet($"{Base}/{{id:guid}}", async (Guid id, RequestContextAccessor request, GestaoDeContasAPagar contas, GestaoDeCategoriasDeDespesa categorias, IContaStore pessoas, IUnitOfWork unitOfWork, CancellationToken cancellationToken) =>
                await Detalhe(await contas.AcharAsync(request, id, cancellationToken), request, categorias, pessoas, unitOfWork, cancellationToken))
            .WithName("getContaAPagar")
            .RequireSession()
            .RequirePermission(FinanceiroPermissions.VerContas)
            .Produces<DetalheDaContaAPagarDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<FinanceiroErro>(StatusCodes.Status404NotFound);

        app.MapPut($"{Base}/{{id:guid}}", async (Guid id, AlterarContaAPagarRequest body, RequestContextAccessor request, GestaoDeContasAPagar contas, GestaoDeCategoriasDeDespesa categorias, IContaStore pessoas, IUnitOfWork unitOfWork, CancellationToken cancellationToken) =>
                await Detalhe(await contas.AlterarAsync(request, id, new DadosDaConta(body.Descricao, body.CategoriaId, body.ValorCentavos, body.VenceEm), body.Versao, cancellationToken), request, categorias, pessoas, unitOfWork, cancellationToken))
            .WithName("alterarContaAPagar")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(FinanceiroPermissions.EditarConta)
            .Produces<DetalheDaContaAPagarDto>()
            .Produces<FinanceiroErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<FinanceiroErro>(StatusCodes.Status404NotFound)
            .Produces<FinanceiroErro>(StatusCodes.Status409Conflict);

        // The route asks only to see the bills: the limited permission conta-pagar:pagar is asked of the engine in the handler, with the balance of the server.
        app.MapPost($"{Base}/{{id:guid}}/pagamentos", async (Guid id, PagarContaRequest body, RequestContextAccessor request, GestaoDeContasAPagar contas, GestaoDeCategoriasDeDespesa categorias, IContaStore pessoas, IUnitOfWork unitOfWork, CancellationToken cancellationToken) =>
                await Detalhe(await contas.PagarAsync(request, id, body.ValorCentavos, body.Metodo, body.PagoEm, body.ContaFinanceiraId, cancellationToken), request, categorias, pessoas, unitOfWork, cancellationToken))
            .WithName("pagarContaAPagar")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(FinanceiroPermissions.VerContas)
            .Produces<DetalheDaContaAPagarDto>()
            .Produces<FinanceiroErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<FinanceiroErro>(StatusCodes.Status404NotFound)
            .Produces<FinanceiroErro>(StatusCodes.Status409Conflict);

        app.MapPost($"{Base}/{{id:guid}}/pagamentos/{{pagamentoId:guid}}/estorno", async (Guid id, Guid pagamentoId, MotivoDaContaRequest body, RequestContextAccessor request, GestaoDeContasAPagar contas, GestaoDeCategoriasDeDespesa categorias, IContaStore pessoas, IUnitOfWork unitOfWork, CancellationToken cancellationToken) =>
                await Detalhe(await contas.EstornarAsync(request, id, pagamentoId, body.Motivo, cancellationToken), request, categorias, pessoas, unitOfWork, cancellationToken))
            .WithName("estornarPagamentoDeConta")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(FinanceiroPermissions.EstornarPagamento)
            .Produces<DetalheDaContaAPagarDto>()
            .Produces<FinanceiroErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<FinanceiroErro>(StatusCodes.Status404NotFound)
            .Produces<FinanceiroErro>(StatusCodes.Status409Conflict);

        app.MapPost($"{Base}/{{id:guid}}/cancelamento", async (Guid id, MotivoDaContaRequest body, RequestContextAccessor request, GestaoDeContasAPagar contas, GestaoDeCategoriasDeDespesa categorias, IContaStore pessoas, IUnitOfWork unitOfWork, CancellationToken cancellationToken) =>
                await Detalhe(await contas.CancelarAsync(request, id, body.Motivo, cancellationToken), request, categorias, pessoas, unitOfWork, cancellationToken))
            .WithName("cancelarContaAPagar")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(FinanceiroPermissions.CancelarConta)
            .Produces<DetalheDaContaAPagarDto>()
            .Produces<FinanceiroErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<FinanceiroErro>(StatusCodes.Status404NotFound)
            .Produces<FinanceiroErro>(StatusCodes.Status409Conflict);

        app.MapPost($"{Base}/{{id:guid}}/anexos", async (Guid id, AnexarArquivoRequest body, RequestContextAccessor request, GestaoDeContasAPagar contas, CancellationToken cancellationToken) =>
            {
                var r = await contas.AnexarAsync(request, id, body.Nome, Decodificar(body.ConteudoBase64), cancellationToken);
                return r.Anexo is { } a
                    ? Results.Json(new AnexoDaContaDto(a.Id, a.Nome, a.Tipo, a.Tamanho, a.CriadoEm), statusCode: StatusCodes.Status201Created)
                    : Erro(r.Resultado);
            })
            .WithName("anexarArquivoNaConta")
            .RequireSession()
            .WithBodyLimit(BodyDoAnexo)
            .RequirePermission(FinanceiroPermissions.EditarConta)
            .Produces<AnexoDaContaDto>(StatusCodes.Status201Created)
            .Produces<FinanceiroErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<FinanceiroErro>(StatusCodes.Status404NotFound)
            .Produces<FinanceiroErro>(StatusCodes.Status409Conflict);

        app.MapGet($"{Base}/{{id:guid}}/anexos/{{anexoId:guid}}", async (Guid id, Guid anexoId, RequestContextAccessor request, GestaoDeContasAPagar contas, CancellationToken cancellationToken) =>
                await contas.LerAnexoAsync(request, id, anexoId, cancellationToken) is { } arquivo
                    ? Results.File(arquivo.Conteudo, arquivo.Anexo.Tipo)
                    : Erro(ResultadoDaConta.NaoEncontrado))
            .WithName("baixarAnexoDaConta")
            .RequireSession()
            .DenyDuringImpersonation()
            .RequirePermission(FinanceiroPermissions.VerContas)
            .Produces<byte[]>(StatusCodes.Status200OK, "application/pdf", "image/png", "image/jpeg")
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<FinanceiroErro>(StatusCodes.Status404NotFound);
    }

    private static byte[]? Decodificar(string? base64)
    {
        if (string.IsNullOrEmpty(base64))
        {
            return null;
        }

        var bytes = new byte[(base64.Length / 4 * 3) + 3];
        return Convert.TryFromBase64String(base64, bytes, out var escritos) ? bytes[..escritos] : null;
    }

    private static CategoriaDeDespesaDto Categoria(CategoriaDeDespesa c) => new(c.Id, c.Nome, c.Ativo, c.Tipo, c.Grupo);

    private static IResult ResultadoDaCategoriaEm(RespostaDaCategoria r, int statusDoOk) =>
        r.Resultado switch
        {
            ResultadoDaCategoria.Ok => Results.Json(Categoria(r.Categoria!), statusCode: statusDoOk),
            ResultadoDaCategoria.NomeEmUso => Results.Json(new FinanceiroErro("nome-em-uso"), statusCode: StatusCodes.Status409Conflict),
            ResultadoDaCategoria.EmUso => Results.Json(new FinanceiroErro("categoria-em-uso"), statusCode: StatusCodes.Status409Conflict),
            ResultadoDaCategoria.NaoEncontrada => Results.Json(new FinanceiroErro("nao-encontrado"), statusCode: StatusCodes.Status404NotFound),
            _ => Results.Json(new FinanceiroErro("invalido"), statusCode: StatusCodes.Status400BadRequest),
        };

    private static IResult RateioEm(RespostaDoRateio r) =>
        r.Resultado switch
        {
            ResultadoDoRateio.Ok => Results.Ok(new RateioDaContaDto([.. r.Partilhas!.Select(p => new ValorDoRateioDto(p.UnidadeId, p.PercentualBp, p.ValorCentavos))])),
            ResultadoDoRateio.NaoEncontrado => Results.Json(new FinanceiroErro("nao-encontrado"), statusCode: StatusCodes.Status404NotFound),
            ResultadoDoRateio.Encerrada => Results.Json(new FinanceiroErro("conta-encerrada"), statusCode: StatusCodes.Status409Conflict),
            _ => Results.Json(new FinanceiroErro("invalido"), statusCode: StatusCodes.Status400BadRequest),
        };

    private static async Task<Dictionary<Guid, string>> CategoriasAsync(RequestContextAccessor request, GestaoDeCategoriasDeDespesa categorias, CancellationToken cancellationToken) =>
        (await categorias.ListarAsync(request, cancellationToken)).ToDictionary(c => c.Id, c => c.Nome);

    private static async Task<IResult> Detalhe(RespostaDaConta r, RequestContextAccessor request, GestaoDeCategoriasDeDespesa categorias, IContaStore pessoas, IUnitOfWork unitOfWork, CancellationToken cancellationToken)
    {
        if (r.Detalhe is not { } d)
        {
            return Erro(r.Resultado);
        }

        var nomes = await ComprasEndpoints.NomesAsync(request, pessoas, unitOfWork, cancellationToken);
        string Quem(Guid id) => nomes.GetValueOrDefault(id, "Sistema");
        return Results.Ok(new DetalheDaContaAPagarDto(
            Dto(d.Conta, await CategoriasAsync(request, categorias, cancellationToken)),
            [.. d.Pagamentos.Select(p => new PagamentoDaContaDto(p.Id, p.ValorCentavos, p.Metodo, p.PagoEm, Quem(p.UsuarioId), p.CriadoEm, p.Estorno is { } e ? new EstornoDoPagamentoDto(Quem(e.UsuarioId), e.Em, e.Motivo) : null))],
            [.. d.Anexos.Select(a => new AnexoDaContaDto(a.Id, a.Nome, a.Tipo, a.Tamanho, a.CriadoEm))]));
    }

    private static ContaAPagarDto Dto(ContaDaLista item, Dictionary<Guid, string> categorias)
    {
        var c = item.Conta;
        return new ContaAPagarDto(c.Id, c.GrupoId, c.Parcela, c.Parcelas, c.Tipo, c.Descricao, c.CategoriaId, categorias.GetValueOrDefault(c.CategoriaId, ""), c.ValorCentavos, c.PagoCentavos, c.SaldoCentavos, c.VenceEm, item.Situacao, c.Versao, c.Cancelamento?.Motivo, c.CompraId, c.PendenciaMotivo);
    }

    private static IResult Erro(ResultadoDaConta resultado)
    {
        if (resultado == ResultadoDaConta.Negado)
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        var (status, codigo) = resultado switch
        {
            ResultadoDaConta.NaoEncontrado => (StatusCodes.Status404NotFound, "nao-encontrado"),
            ResultadoDaConta.VersaoDesatualizada => (StatusCodes.Status409Conflict, "versao-desatualizada"),
            ResultadoDaConta.AcimaDoSaldo => (StatusCodes.Status409Conflict, "acima-do-saldo"),
            ResultadoDaConta.Encerrada => (StatusCodes.Status409Conflict, "conta-encerrada"),
            ResultadoDaConta.TemPagamento => (StatusCodes.Status409Conflict, "tem-pagamento"),
            ResultadoDaConta.JaEstornado => (StatusCodes.Status409Conflict, "ja-estornado"),
            ResultadoDaConta.AnexosDemais => (StatusCodes.Status409Conflict, "anexos-demais"),
            ResultadoDaConta.ContaFinanceiraInvalida => (StatusCodes.Status400BadRequest, "conta-financeira-invalida"),
            _ => (StatusCodes.Status400BadRequest, "invalido"),
        };
        return Results.Json(new FinanceiroErro(codigo), statusCode: status);
    }
}
