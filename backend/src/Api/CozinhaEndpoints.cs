using Flow4Tech.Cozinha.Application;
using Flow4Tech.Cozinha.Domain;

namespace Flow4Tech.Api;

/// <summary>A station. <c>NaUnidade</c>: the active unit works with it; <c>Padrao</c>: it takes what has no station of its own there.</summary>
internal sealed record PracaDto(Guid Id, string Nome, int Ordem, bool Ativa, bool NaUnidade, bool Padrao);

internal sealed record CriarPracaRequest(string? Nome);

internal sealed record AlterarPracaRequest(string? Nome, int Ordem, bool Ativa);

/// <summary>The stations the active unit works with; <c>PracaPadraoId</c> is one of them, null only when the list is empty.</summary>
internal sealed record DefinirPracasDaUnidadeRequest(List<Guid>? PracaIds, Guid? PracaPadraoId);

/// <summary><c>Modo</c>: <c>herdar</c> (nothing set here), <c>praca</c> (goes to <c>PracaId</c>) or <c>nao-passa</c>.</summary>
internal sealed record DefinirDestinoRequest(string? Modo, Guid? PracaId);

/// <summary>What is set (<c>Modo</c>, as in <see cref="DefinirDestinoRequest"/>) and what applies in the active unit with nothing set: <c>HerdadoModo</c> is <c>praca</c>, <c>nao-passa</c> or <c>sem-praca</c> (the unit has none).</summary>
internal sealed record DestinoDePreparoDto(string Modo, Guid? PracaId, string HerdadoModo, Guid? HerdadoPracaId);

internal sealed record CozinhaErro(string Codigo);

internal static class CozinhaEndpoints
{
    private const long Body = 4096;

    private const string Herdar = "herdar";

    private const string NaPraca = "praca";

    private const string NaoPassa = "nao-passa";

    public static void MapCozinha(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet("/cozinha/pracas", async (RequestContextAccessor request, GestaoDePracas pracas, CancellationToken cancellationToken) =>
                Results.Ok((await pracas.ListarAsync(request, cancellationToken)).Select(Dto).ToList()))
            .WithName("listPracas")
            .RequireSession()
            .RequirePermission(CozinhaPermissions.ConfigurarPracas)
            .Produces<List<PracaDto>>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapPost("/cozinha/pracas", async (CriarPracaRequest body, RequestContextAccessor request, GestaoDePracas pracas, CancellationToken cancellationToken) =>
            {
                var r = await pracas.CriarAsync(request, body.Nome, cancellationToken);
                return r.Resultado == ResultadoDePraca.Ok ? Results.Json(Dto(r.Praca!), statusCode: StatusCodes.Status201Created) : Erro(r.Resultado);
            })
            .WithName("criarPraca")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(CozinhaPermissions.ConfigurarPracas)
            .Produces<PracaDto>(StatusCodes.Status201Created)
            .Produces<CozinhaErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<CozinhaErro>(StatusCodes.Status409Conflict);

        app.MapPut("/cozinha/pracas/{pracaId:guid}", async (Guid pracaId, AlterarPracaRequest body, RequestContextAccessor request, GestaoDePracas pracas, CancellationToken cancellationToken) =>
            {
                var r = await pracas.AlterarAsync(request, pracaId, body.Nome, body.Ordem, body.Ativa, cancellationToken);
                return r.Resultado == ResultadoDePraca.Ok ? Results.Ok(Dto(r.Praca!)) : Erro(r.Resultado);
            })
            .WithName("alterarPraca")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(CozinhaPermissions.ConfigurarPracas)
            .Produces<PracaDto>()
            .Produces<CozinhaErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<CozinhaErro>(StatusCodes.Status404NotFound)
            .Produces<CozinhaErro>(StatusCodes.Status409Conflict);

        app.MapPut("/cozinha/pracas-da-unidade", async (DefinirPracasDaUnidadeRequest body, RequestContextAccessor request, GestaoDePracas pracas, CancellationToken cancellationToken) =>
            {
                var r = await pracas.DefinirDaUnidadeAsync(request, body.PracaIds, body.PracaPadraoId, cancellationToken);
                return r == ResultadoDePraca.Ok ? Results.NoContent() : Erro(r);
            })
            .WithName("definirPracasDaUnidade")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(CozinhaPermissions.ConfigurarPracas)
            .Produces(StatusCodes.Status204NoContent)
            .Produces<CozinhaErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<CozinhaErro>(StatusCodes.Status404NotFound);

        MapDestino(app, "produtos", "Produto", ehCategoria: false);
        MapDestino(app, "categorias", "Categoria", ehCategoria: true);
    }

    private static void MapDestino(IEndpointRouteBuilder app, string segmento, string nome, bool ehCategoria)
    {
        app.MapGet($"/cozinha/destinos/{segmento}/{{id:guid}}", async (Guid id, RequestContextAccessor request, GestaoDePracas pracas, CancellationToken cancellationToken) =>
                Destino(await pracas.DestinoAsync(request, new AlvoDoDestino(id, ehCategoria), cancellationToken)))
            .WithName($"getDestinoDePreparoDe{nome}")
            .RequireSession()
            .RequirePermission(CozinhaPermissions.ConfigurarPracas)
            .Produces<DestinoDePreparoDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<CozinhaErro>(StatusCodes.Status404NotFound);

        app.MapPut($"/cozinha/destinos/{segmento}/{{id:guid}}", async (Guid id, DefinirDestinoRequest body, RequestContextAccessor request, GestaoDePracas pracas, CancellationToken cancellationToken) =>
            {
                if (body.Modo is not (Herdar or NaPraca or NaoPassa) || (body.Modo == NaPraca) != body.PracaId.HasValue)
                {
                    return Erro(ResultadoDePraca.Invalido);
                }

                return Destino(await pracas.DefinirDestinoAsync(request, new AlvoDoDestino(id, ehCategoria), body.Modo == Herdar ? null : new DestinoDefinido(body.PracaId), cancellationToken));
            })
            .WithName($"definirDestinoDePreparoDe{nome}")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(CozinhaPermissions.ConfigurarPracas)
            .Produces<DestinoDePreparoDto>()
            .Produces<CozinhaErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<CozinhaErro>(StatusCodes.Status404NotFound);
    }

    private static PracaDto Dto(PracaNaUnidade p) => new(p.Praca.Id, p.Praca.Nome, p.Praca.Ordem, p.Praca.Ativa, p.NaUnidade, p.Padrao);

    private static IResult Destino(ResultadoDoDestino r)
    {
        if (r.Destino is not { } d)
        {
            return Erro(r.Resultado);
        }

        var modo = d.Definido is null ? Herdar : d.Definido.PracaId is null ? NaoPassa : NaPraca;
        var herdado = d.Herdado.Tipo switch
        {
            TipoDeDestino.Praca => NaPraca,
            TipoDeDestino.NaoPassa => NaoPassa,
            _ => "sem-praca",
        };
        return Results.Ok(new DestinoDePreparoDto(modo, d.Definido?.PracaId, herdado, d.Herdado.PracaId));
    }

    private static IResult Erro(ResultadoDePraca r) => r switch
    {
        ResultadoDePraca.Invalido => Results.Json(new CozinhaErro("invalido"), statusCode: StatusCodes.Status400BadRequest),
        ResultadoDePraca.NaoEncontrada => Results.Json(new CozinhaErro("nao-encontrada"), statusCode: StatusCodes.Status404NotFound),
        ResultadoDePraca.EmUso => Results.Json(new CozinhaErro("em-uso"), statusCode: StatusCodes.Status409Conflict),
        _ => Results.Json(new CozinhaErro("praca-padrao"), statusCode: StatusCodes.Status409Conflict),
    };
}
