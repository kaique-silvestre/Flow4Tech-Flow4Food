using System.Text.Json.Serialization;
using Flow4Tech.Estoque.Application;
using Flow4Tech.Estoque.Domain;
using Flow4Tech.Identidade.Application;
using Flow4Tech.Kernel;

namespace Flow4Tech.Api;

/// <summary><c>Quantidade</c> is in the item's base unit, exact.</summary>
internal sealed record EmbalagemDto(string Nome, decimal Quantidade);

/// <summary>Average cost per <c>CustoMedioPor</c> (un, kg or L) and the value in stock of the session's unit.</summary>
internal sealed record CustoDoInsumoDto(long ValorEmEstoqueCentavos, long CustoMedioCentavos, string CustoMedioPor);

/// <summary>The balance of the session's unit, in the base unit. <c>Divergente</c>: the automatic check found it different from the sum of the movements.</summary>
internal sealed record SaldoDoInsumoDto(decimal Quantidade, decimal Reservado, decimal Disponivel, bool Divergente);

/// <summary><c>Custo</c> is null without <c>estoque:ver-custo</c> or without a positive balance; <c>Saldo</c> is null while the unit never moved the item (and in the answer of a write).</summary>
internal sealed record InsumoDto(
    Guid Id,
    string Nome,
    string Categoria,
    string UnidadeBase,
    string? CodigoDeBarras,
    bool ControlaEstoque,
    bool Ativo,
    int Versao,
    List<EmbalagemDto> Embalagens,
    CustoDoInsumoDto? Custo,
    SaldoDoInsumoDto? Saldo);

/// <summary><c>Medida</c> is the base unit (default) or its multiple: kg for g, L for ml.</summary>
internal sealed record EmbalagemRequest(string? Nome, decimal Quantidade, string? Medida = null);

internal sealed record CriarInsumoRequest(string? Nome, string? Categoria, string? UnidadeBase, string? CodigoDeBarras = null, bool ControlaEstoque = true, List<EmbalagemRequest>? Embalagens = null);

internal sealed record AlterarInsumoRequest(string? Nome, string? Categoria, int Versao, string? CodigoDeBarras = null, bool ControlaEstoque = true, List<EmbalagemRequest>? Embalagens = null);

internal sealed record AtivarInsumoRequest([property: JsonRequired] bool Ativo, int Versao);

internal sealed record EstoqueErro(string Codigo);

/// <summary><c>Medida</c>: blank for the base unit, kg, L or the name of a package. <c>ValorTotalCentavos</c> is what the whole quantity cost. <c>Chave</c> makes a repeat harmless.</summary>
internal sealed record EntradaDeEstoqueRequest([property: JsonRequired] decimal Quantidade, string? Motivo, [property: JsonRequired] Guid Chave, string? Medida = null, long? ValorTotalCentavos = null);

internal sealed record EstornoDeMovimentoRequest(string? Motivo, [property: JsonRequired] Guid Chave);

/// <summary>Signed <c>Quantidade</c> in the base unit and the balance right after. The two values are null without <c>estoque:ver-custo</c>.</summary>
internal sealed record MovimentoDeEstoqueDto(
    Guid Id,
    long Sequencia,
    string Tipo,
    decimal Quantidade,
    decimal SaldoQuantidade,
    string Motivo,
    string Quem,
    DateTimeOffset Quando,
    Guid? EstornaId,
    Guid? EstornadoPorId,
    long? ValorCentavos,
    long? SaldoValorCentavos,
    Guid? ItemDeComandaId,
    Guid? BaixaId);

/// <summary>Newest first. <c>Proxima</c> goes in <c>antes</c> to read the older ones.</summary>
internal sealed record ExtratoDeEstoqueDto(List<MovimentoDeEstoqueDto> Movimentos, long? Proxima);

internal static class EstoqueEndpoints
{
    private const long Body = 8 * 1024;

    public static void MapEstoque(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet("/estoque/insumos", async (RequestContextAccessor request, GestaoDeInsumos insumos, CancellationToken cancellationToken) =>
                Results.Ok((await insumos.ListarAsync(request, cancellationToken)).Select(i => Dto(i.Insumo, i.Saldo, i.VeCusto)).ToList()))
            .WithName("listInsumos")
            .RequireSession()
            .RequirePermission(EstoquePermissions.Ver)
            .Produces<List<InsumoDto>>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapPost("/estoque/insumos", async (CriarInsumoRequest body, RequestContextAccessor request, GestaoDeInsumos insumos, CancellationToken cancellationToken) =>
            {
                var r = await insumos.CriarAsync(request, new DadosDoInsumo(body.Nome, body.Categoria, body.CodigoDeBarras, body.ControlaEstoque, Domain(body.Embalagens)), body.UnidadeBase, cancellationToken);
                return r.Resultado == ResultadoDoInsumo.Ok ? Results.Json(Dto(r.Insumo!), statusCode: StatusCodes.Status201Created) : Erro(r.Resultado);
            })
            .WithName("criarInsumo")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(EstoquePermissions.CriarInsumo)
            .Produces<InsumoDto>(StatusCodes.Status201Created)
            .Produces<EstoqueErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<EstoqueErro>(StatusCodes.Status409Conflict);

        app.MapPut("/estoque/insumos/{id:guid}", async (Guid id, AlterarInsumoRequest body, RequestContextAccessor request, GestaoDeInsumos insumos, CancellationToken cancellationToken) =>
            {
                var r = await insumos.AlterarAsync(request, id, new DadosDoInsumo(body.Nome, body.Categoria, body.CodigoDeBarras, body.ControlaEstoque, Domain(body.Embalagens)), body.Versao, cancellationToken);
                return r.Resultado == ResultadoDoInsumo.Ok ? Results.Ok(Dto(r.Insumo!)) : Erro(r.Resultado);
            })
            .WithName("alterarInsumo")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(EstoquePermissions.EditarInsumo)
            .Produces<InsumoDto>()
            .Produces<EstoqueErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<EstoqueErro>(StatusCodes.Status404NotFound)
            .Produces<EstoqueErro>(StatusCodes.Status409Conflict);

        app.MapPut("/estoque/insumos/{id:guid}/ativo", async (Guid id, AtivarInsumoRequest body, RequestContextAccessor request, GestaoDeInsumos insumos, CancellationToken cancellationToken) =>
            {
                var r = await insumos.DefinirAtivoAsync(request, id, body.Ativo, body.Versao, cancellationToken);
                return r.Resultado == ResultadoDoInsumo.Ok ? Results.Ok(Dto(r.Insumo!)) : Erro(r.Resultado);
            })
            .WithName("definirInsumoAtivo")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(EstoquePermissions.DesativarInsumo)
            .Produces<InsumoDto>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<EstoqueErro>(StatusCodes.Status404NotFound)
            .Produces<EstoqueErro>(StatusCodes.Status409Conflict);

        app.MapMovimentosDeEstoque();
        app.MapFichas();
        app.MapBaixas();
        app.MapAlertas();
        app.MapContagens();
        app.MapTransferencias();
    }

    private static void MapMovimentosDeEstoque(this IEndpointRouteBuilder app)
    {
        app.MapGet("/estoque/insumos/{id:guid}/movimentos", async (Guid id, long? antes, RequestContextAccessor request, GestaoDeMovimentos movimentos, IContaStore contas, IUnitOfWork unitOfWork, CancellationToken cancellationToken) =>
            {
                if (await movimentos.ExtratoAsync(request, id, antes, cancellationToken) is not { } extrato)
                {
                    return Erro(ResultadoDoLancamento.NaoEncontrado);
                }

                var nomes = await NomesAsync(request, contas, unitOfWork, cancellationToken);
                return Results.Ok(new ExtratoDeEstoqueDto([.. extrato.Movimentos.Select(m => Dto(m, nomes, extrato.VeCusto))], extrato.Proxima));
            })
            .WithName("listMovimentosDoInsumo")
            .RequireSession()
            .RequirePermission(EstoquePermissions.Ver)
            .Produces<ExtratoDeEstoqueDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<EstoqueErro>(StatusCodes.Status404NotFound);

        app.MapPost("/estoque/insumos/{id:guid}/entradas", async (Guid id, EntradaDeEstoqueRequest body, RequestContextAccessor request, GestaoDeMovimentos movimentos, IContaStore contas, IUnitOfWork unitOfWork, CancellationToken cancellationToken) =>
            {
                var r = await movimentos.DarEntradaAsync(request, id, new EntradaManual(body.Quantidade, body.Medida, body.ValorTotalCentavos, body.Motivo, body.Chave), cancellationToken);
                return await RespostaAsync(r, request, contas, unitOfWork, cancellationToken);
            })
            .WithName("darEntradaDeEstoque")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(EstoquePermissions.EntradaManual)
            .Produces<MovimentoDeEstoqueDto>(StatusCodes.Status201Created)
            .Produces<MovimentoDeEstoqueDto>()
            .Produces<EstoqueErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<EstoqueErro>(StatusCodes.Status404NotFound)
            .Produces<EstoqueErro>(StatusCodes.Status409Conflict);

        app.MapPost("/estoque/insumos/{id:guid}/movimentos/{movimentoId:guid}/estorno", async (Guid id, Guid movimentoId, EstornoDeMovimentoRequest body, RequestContextAccessor request, GestaoDeMovimentos movimentos, IContaStore contas, IUnitOfWork unitOfWork, CancellationToken cancellationToken) =>
            {
                var r = await movimentos.EstornarAsync(request, id, movimentoId, body.Motivo, body.Chave, cancellationToken);
                return await RespostaAsync(r, request, contas, unitOfWork, cancellationToken);
            })
            .WithName("estornarMovimentoDeEstoque")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(EstoquePermissions.EstornarMovimento)
            .Produces<MovimentoDeEstoqueDto>(StatusCodes.Status201Created)
            .Produces<MovimentoDeEstoqueDto>()
            .Produces<EstoqueErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<EstoqueErro>(StatusCodes.Status404NotFound)
            .Produces<EstoqueErro>(StatusCodes.Status409Conflict);
    }

    /// <summary>The names of the people of the organization: the stock module keeps only ids.</summary>
    internal static Task<Dictionary<Guid, string>> NomesAsync(IRequestContext request, IContaStore contas, IUnitOfWork unitOfWork, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(request, async ct => (await contas.ListarAsync(request.Organization.OrganizationId, ct)).ToDictionary(c => c.Id, c => c.Nome), cancellationToken);

    private static async Task<IResult> RespostaAsync(RespostaDoLancamento r, IRequestContext request, IContaStore contas, IUnitOfWork unitOfWork, CancellationToken cancellationToken)
    {
        if (r.Movimento is null)
        {
            return Erro(r.Resultado);
        }

        var dto = Dto(r.Movimento, await NomesAsync(request, contas, unitOfWork, cancellationToken), r.VeCusto);
        return Results.Json(dto, statusCode: r.Resultado == ResultadoDoLancamento.Ok ? StatusCodes.Status201Created : StatusCodes.Status200OK);
    }

    private static MovimentoDeEstoqueDto Dto(Movimento m, Dictionary<Guid, string> nomes, bool veCusto) => new(
        m.Id,
        m.Sequencia,
        m.Tipo,
        m.Quantidade,
        m.SaldoQuantidade,
        m.Motivo,
        nomes.GetValueOrDefault(m.UsuarioId, "Sistema"),
        m.CriadoEm,
        m.EstornaId,
        m.EstornadoPorId,
        veCusto ? m.ValorCentavos : null,
        veCusto ? m.SaldoValorCentavos : null,
        m.Origem is { Tipo: "item-comanda" } origem ? origem.Id : null,
        m.Origem is { Tipo: "baixa" } baixa ? baixa.Id : null);

    private static IResult Erro(ResultadoDoLancamento resultado)
    {
        var (status, codigo) = resultado switch
        {
            ResultadoDoLancamento.NaoEncontrado => (StatusCodes.Status404NotFound, "nao-encontrado"),
            ResultadoDoLancamento.InsumoInativo => (StatusCodes.Status409Conflict, "insumo-inativo"),
            ResultadoDoLancamento.SemControle => (StatusCodes.Status409Conflict, "sem-controle"),
            ResultadoDoLancamento.ChaveReutilizada => (StatusCodes.Status409Conflict, "chave-reutilizada"),
            ResultadoDoLancamento.JaEstornado => (StatusCodes.Status409Conflict, "ja-estornado"),
            ResultadoDoLancamento.NaoEstornavel => (StatusCodes.Status409Conflict, "nao-estornavel"),
            _ => (StatusCodes.Status400BadRequest, "invalido"),
        };
        return Results.Json(new EstoqueErro(codigo), statusCode: status);
    }

    private static List<NovaEmbalagem>? Domain(List<EmbalagemRequest>? embalagens) => embalagens?.Select(e => new NovaEmbalagem(e?.Nome, e?.Quantidade ?? 0, e?.Medida)).ToList();

    private static InsumoDto Dto(Insumo i, Saldo? saldo = null, bool veCusto = false) => new(
        i.Id,
        i.Nome,
        i.Categoria,
        i.UnidadeBase,
        i.CodigoDeBarras,
        i.ControlaEstoque,
        i.Ativo,
        i.Versao,
        i.Embalagens.Select(e => new EmbalagemDto(e.Nome, e.Quantidade)).ToList(),
        veCusto && saldo is not null && CustoMedio.Centavos(saldo.Quantidade, saldo.ValorCentavos, i.UnidadeBase) is { } medio
            ? new CustoDoInsumoDto(saldo.ValorCentavos, medio, CustoMedio.Por(i.UnidadeBase))
            : null,
        saldo is null ? null : new SaldoDoInsumoDto(saldo.Quantidade, saldo.Reservado, saldo.Quantidade - saldo.Reservado, saldo.Divergente));

    private static IResult Erro(ResultadoDoInsumo resultado)
    {
        var (status, codigo) = resultado switch
        {
            ResultadoDoInsumo.NaoEncontrado => (StatusCodes.Status404NotFound, "nao-encontrado"),
            ResultadoDoInsumo.NomeEmUso => (StatusCodes.Status409Conflict, "nome-em-uso"),
            ResultadoDoInsumo.CodigoDeBarrasEmUso => (StatusCodes.Status409Conflict, "codigo-de-barras-em-uso"),
            ResultadoDoInsumo.VersaoDesatualizada => (StatusCodes.Status409Conflict, "versao-desatualizada"),
            _ => (StatusCodes.Status400BadRequest, "invalido"),
        };
        return Results.Json(new EstoqueErro(codigo), statusCode: status);
    }
}
