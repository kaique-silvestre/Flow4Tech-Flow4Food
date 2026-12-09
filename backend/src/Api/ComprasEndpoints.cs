using System.Text.Json.Serialization;
using Flow4Tech.Compras.Application;
using Flow4Tech.Compras.Domain;
using Flow4Tech.Identidade.Application;
using Flow4Tech.Kernel;

namespace Flow4Tech.Api;

internal sealed record FornecedorDto(Guid Id, string Nome, string? Cnpj, string? Contato, string? Telefone, string? Email, bool Ativo, int Versao, List<Guid> InsumoIds);

/// <summary><c>Ativo</c> and <c>Versao</c> only matter when changing an existing supplier.</summary>
internal sealed record SalvarFornecedorRequest(string? Nome, string? Cnpj = null, string? Contato = null, string? Telefone = null, string? Email = null, List<Guid>? InsumoIds = null, bool Ativo = true, int Versao = 0);

/// <summary><c>Medida</c>: blank for the base unit, kg, L or the name of a package. <c>ValorTotalCentavos</c> is what the whole line cost.</summary>
internal sealed record ItemDaCompraRequest([property: JsonRequired] Guid InsumoId, [property: JsonRequired] decimal Quantidade, [property: JsonRequired] long ValorTotalCentavos, string? Medida = null);

/// <summary>An immediate purchase: paid and received now. <c>Chave</c> makes a repeat harmless.</summary>
internal sealed record RegistrarCompraRequest([property: JsonRequired] Guid FornecedorId, [property: JsonRequired] Guid Chave, List<ItemDaCompraRequest>? Itens = null);

/// <summary><c>ValorTotalCentavos</c> is null without <c>compra:ver-precos</c>.</summary>
internal sealed record ItemDaCompraDto(Guid InsumoId, string Insumo, string UnidadeBase, decimal Quantidade, string? Medida, decimal QuantidadeNaBase, long? ValorTotalCentavos, bool EntrouNoEstoque);

internal sealed record CompraDto(Guid Id, long Numero, Guid FornecedorId, string Fornecedor, string Tipo, string Situacao, string Quem, DateTimeOffset Quando, long? TotalCentavos, List<ItemDaCompraDto> Itens);

/// <summary>Newest first. <c>Proxima</c> goes in <c>antes</c> to read the older ones.</summary>
internal sealed record ListaDeComprasDto(List<CompraDto> Compras, long? Proxima);

internal sealed record ComprasErro(string Codigo);

internal static class ComprasEndpoints
{
    private const long Body = 32 * 1024;

    public static void MapCompras(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet("/compras/fornecedores", async (RequestContextAccessor request, GestaoDeFornecedores fornecedores, CancellationToken cancellationToken) =>
                Results.Ok((await fornecedores.ListarAsync(request, cancellationToken)).Select(Dto).ToList()))
            .WithName("listFornecedores")
            .RequireSession()
            .RequirePermission(ComprasPermissions.VerFornecedores)
            .Produces<List<FornecedorDto>>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapPost("/compras/fornecedores", async (SalvarFornecedorRequest body, RequestContextAccessor request, GestaoDeFornecedores fornecedores, CancellationToken cancellationToken) =>
            {
                var r = await fornecedores.CriarAsync(request, Dados(body), cancellationToken);
                return r.Resultado == ResultadoDoFornecedor.Ok ? Results.Json(Dto(r.Fornecedor!), statusCode: StatusCodes.Status201Created) : Erro(r.Resultado);
            })
            .WithName("criarFornecedor")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(ComprasPermissions.GerenciarFornecedores)
            .Produces<FornecedorDto>(StatusCodes.Status201Created)
            .Produces<ComprasErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<ComprasErro>(StatusCodes.Status409Conflict);

        app.MapPut("/compras/fornecedores/{id:guid}", async (Guid id, SalvarFornecedorRequest body, RequestContextAccessor request, GestaoDeFornecedores fornecedores, CancellationToken cancellationToken) =>
            {
                var r = await fornecedores.AlterarAsync(request, id, Dados(body), body.Versao, cancellationToken);
                return r.Resultado == ResultadoDoFornecedor.Ok ? Results.Ok(Dto(r.Fornecedor!)) : Erro(r.Resultado);
            })
            .WithName("alterarFornecedor")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(ComprasPermissions.GerenciarFornecedores)
            .Produces<FornecedorDto>()
            .Produces<ComprasErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<ComprasErro>(StatusCodes.Status404NotFound)
            .Produces<ComprasErro>(StatusCodes.Status409Conflict);

        app.MapGet("/compras", async (long? antes, RequestContextAccessor request, GestaoDeCompras compras, IContaStore contas, IUnitOfWork unitOfWork, CancellationToken cancellationToken) =>
            {
                var lista = await compras.ListarAsync(request, antes, cancellationToken);
                var nomes = await NomesAsync(request, contas, unitOfWork, cancellationToken);
                return Results.Ok(new ListaDeComprasDto([.. lista.Itens.Select(c => Dto(c, lista, nomes))], lista.Proxima));
            })
            .WithName("listCompras")
            .RequireSession()
            .RequirePermission(ComprasPermissions.VerFornecedores)
            .Produces<ListaDeComprasDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapPost("/compras", async (RegistrarCompraRequest body, RequestContextAccessor request, GestaoDeCompras compras, IContaStore contas, IUnitOfWork unitOfWork, CancellationToken cancellationToken) =>
            {
                var itens = body.Itens?.Select(i => i is null ? null! : new LinhaPedida(i.InsumoId, i.Quantidade, i.Medida, i.ValorTotalCentavos)).ToList();
                var r = await compras.RegistrarAVistaAsync(request, new PedidoDeCompra(body.FornecedorId, itens, body.Chave), cancellationToken);
                if (r.Compra is not { } feita)
                {
                    return Erro(r.Resultado);
                }

                var dto = Dto(feita.Itens[0], feita, await NomesAsync(request, contas, unitOfWork, cancellationToken));
                return Results.Json(dto, statusCode: r.Resultado == ResultadoDaCompra.Ok ? StatusCodes.Status201Created : StatusCodes.Status200OK);
            })
            .WithName("registrarCompra")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(ComprasPermissions.Criar)
            .Produces<CompraDto>(StatusCodes.Status201Created)
            .Produces<CompraDto>()
            .Produces<ComprasErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<ComprasErro>(StatusCodes.Status404NotFound)
            .Produces<ComprasErro>(StatusCodes.Status409Conflict);
    }

    /// <summary>The names of the people of the organization: the purchases keep only ids.</summary>
    private static Task<Dictionary<Guid, string>> NomesAsync(RequestContextAccessor request, IContaStore contas, IUnitOfWork unitOfWork, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(request, async ct => (await contas.ListarAsync(request.Organization.OrganizationId, ct)).ToDictionary(c => c.Id, c => c.Nome), cancellationToken);

    private static DadosDoFornecedor Dados(SalvarFornecedorRequest b) => new(b.Nome, b.Cnpj, b.Contato, b.Telefone, b.Email, b.Ativo, b.InsumoIds);

    private static FornecedorDto Dto(Fornecedor f) => new(f.Id, f.Nome, f.Cnpj, f.Contato, f.Telefone, f.Email, f.Ativo, f.Versao, [.. f.InsumoIds]);

    private static CompraDto Dto(CompraRegistrada c, ComprasComNomes lista, Dictionary<Guid, string> pessoas) => new(
        c.Id,
        c.Numero,
        c.FornecedorId,
        lista.Fornecedores[c.FornecedorId],
        c.Tipo,
        c.Situacao,
        pessoas.GetValueOrDefault(c.UsuarioId, "Sistema"),
        c.CriadaEm,
        lista.VePrecos ? c.TotalCentavos : null,
        [.. c.Itens.Select(i => new ItemDaCompraDto(i.InsumoId, lista.Insumos[i.InsumoId].Nome, lista.Insumos[i.InsumoId].UnidadeBase, i.Quantidade, i.Medida, i.QuantidadeNaBase, lista.VePrecos ? i.ValorTotalCentavos : null, i.MovimentoId is not null))]);

    private static IResult Erro(ResultadoDoFornecedor resultado)
    {
        var (status, codigo) = resultado switch
        {
            ResultadoDoFornecedor.NaoEncontrado => (StatusCodes.Status404NotFound, "nao-encontrado"),
            ResultadoDoFornecedor.NomeEmUso => (StatusCodes.Status409Conflict, "nome-em-uso"),
            ResultadoDoFornecedor.CnpjEmUso => (StatusCodes.Status409Conflict, "cnpj-em-uso"),
            ResultadoDoFornecedor.VersaoDesatualizada => (StatusCodes.Status409Conflict, "versao-desatualizada"),
            _ => (StatusCodes.Status400BadRequest, "invalido"),
        };
        return Results.Json(new ComprasErro(codigo), statusCode: status);
    }

    private static IResult Erro(ResultadoDaCompra resultado)
    {
        if (resultado == ResultadoDaCompra.Negado)
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        var (status, codigo) = resultado switch
        {
            ResultadoDaCompra.NaoEncontrado => (StatusCodes.Status404NotFound, "nao-encontrado"),
            ResultadoDaCompra.FornecedorInativo => (StatusCodes.Status409Conflict, "fornecedor-inativo"),
            ResultadoDaCompra.InsumoInativo => (StatusCodes.Status409Conflict, "insumo-inativo"),
            ResultadoDaCompra.ChaveReutilizada => (StatusCodes.Status409Conflict, "chave-reutilizada"),
            _ => (StatusCodes.Status400BadRequest, "invalido"),
        };
        return Results.Json(new ComprasErro(codigo), statusCode: status);
    }
}
