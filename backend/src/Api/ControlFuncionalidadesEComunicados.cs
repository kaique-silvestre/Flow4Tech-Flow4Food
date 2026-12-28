using Flow4Tech.Plataforma.Application;
using Flow4Tech.Plataforma.Domain;

namespace Flow4Tech.Api;

/// <summary><c>LigadaPorPadrao</c>: the state of the area while no rule names it.</summary>
internal sealed record CatalogoItemResponse(string Chave, string Nome, string Grupo, bool LigadaPorPadrao);

internal sealed record RegraDeFuncionalidadeResponse(string Funcionalidade, Guid? OrganizacaoId, string? OrganizacaoNome, Guid? UnidadeId, string? UnidadeNome, bool Ligada, string Motivo, string Autor, DateTimeOffset AlteradaEm, Guid? PlanoId, string? PlanoNome);

/// <summary>A column of the matrix (F4-0287): a plan of the catalog; <c>ativo</c> false = archived.</summary>
internal sealed record PlanoDaMatrizResponse(Guid Id, string Nome, bool Ativo);

internal sealed record MatrizDeFuncionalidadesResponse(IReadOnlyList<CatalogoItemResponse> Catalogo, IReadOnlyList<RegraDeFuncionalidadeResponse> Regras, bool PodeAlterarGlobal, IReadOnlyList<PlanoDaMatrizResponse> Planos);

/// <summary><c>ligada</c> null removes the rule at that level (inherits). <c>organizacaoAlvo</c> and <c>planoAlvo</c> null = all organizations; <c>planoAlvo</c> = the organizations of a plan (never with an organization).</summary>
internal sealed record DefinirFuncionalidadeRequest(string? Funcionalidade, Guid? OrganizacaoAlvo, Guid? UnidadeAlvo, bool? Ligada, string? Motivo, Guid? PlanoAlvo = null);

internal sealed record AfetadasResponse(int Afetadas);

internal sealed record PublicarComunicadoRequest(string? Titulo, string? Corpo, string? Tipo, bool ParaTodas, List<Guid>? Organizacoes, DateTimeOffset? ExpiraEm);

internal sealed record ComunicadoCriadoResponse(Guid Id);

internal sealed record ComunicadoResumoResponse(Guid Id, string Titulo, string Corpo, string Tipo, bool ParaTodas, DateTimeOffset PublicadoEm, DateTimeOffset ExpiraEm, string Estado, string Autor, int Organizacoes, int Usuarios, int Lidos);

internal sealed record ComunicadoOrganizacaoResponse(Guid OrganizacaoId, string Nome, int Usuarios, int Lidos);

internal sealed record ComunicadoLeituraResponse(Guid OrganizacaoId, Guid UsuarioId, string Nome, DateTimeOffset LidoEm);

internal sealed record ComunicadoDetalheResponse(ComunicadoResumoResponse Resumo, IReadOnlyList<ComunicadoOrganizacaoResponse> Organizacoes, IReadOnlyList<ComunicadoLeituraResponse> Leituras);

/// <summary>Features and announcements of the Control Tower (F4-0283, F4-0284), under <c>/control/api/*</c>.</summary>
internal static class ControlFuncionalidadesEComunicados
{
    private const long SmallBody = 8192;

    public static void MapControlFuncionalidadesEComunicados(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet("/control/api/funcionalidades", async (HttpContext http, FuncionalidadesDaPlataforma funcionalidades, CancellationToken cancellationToken) =>
            {
                var r = await funcionalidades.ListarAsync(http.Administrador()!.AdministradorId, cancellationToken);
                http.Response.Headers.CacheControl = "no-store";
                var m = r.Valor!;
                return Results.Ok(new MatrizDeFuncionalidadesResponse(
                    [.. m.Catalogo.Select(c => new CatalogoItemResponse(c.Chave, c.Nome, c.Grupo, c.LigadaPorPadrao))],
                    [.. m.Regras.Select(x => new RegraDeFuncionalidadeResponse(x.Funcionalidade, x.OrganizacaoId, x.OrganizacaoNome, x.UnidadeId, x.UnidadeNome, x.Ligada, x.Motivo, x.AdministradorNome, x.AlteradaEm, x.PlanoId, x.PlanoNome))],
                    m.PodeAlterarGlobal,
                    [.. (m.Planos ?? []).Select(p => new PlanoDaMatrizResponse(p.Id, p.Nome, p.Ativo))]));
            })
            .WithName("controlListarFuncionalidades")
            .RequireControlSession(PermissoesDaPlataforma.PlataformaVer)
            .Produces<MatrizDeFuncionalidadesResponse>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapPost("/control/api/funcionalidades/previa", async (DefinirFuncionalidadeRequest body, HttpContext http, FuncionalidadesDaPlataforma funcionalidades, CancellationToken cancellationToken) =>
                Resposta(http, await funcionalidades.PreviaAsync(http.Administrador()!.AdministradorId, Comando(body), cancellationToken)))
            .WithName("controlPreviaDeFuncionalidade")
            .RequireControlSession(PermissoesDaPlataforma.FeatureFlagGerenciar)
            .WithBodyLimit(SmallBody)
            .Produces<AfetadasResponse>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces<ControlRecusaResponse>(StatusCodes.Status409Conflict);

        app.MapPut("/control/api/funcionalidades", async (DefinirFuncionalidadeRequest body, HttpContext http, FuncionalidadesDaPlataforma funcionalidades, CancellationToken cancellationToken) =>
                Resposta(http, await funcionalidades.DefinirAsync(Ator(http), Comando(body), cancellationToken)))
            .WithName("controlDefinirFuncionalidade")
            .RequireControlSession(PermissoesDaPlataforma.FeatureFlagGerenciar)
            .WithBodyLimit(SmallBody)
            .Produces<AfetadasResponse>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces<ControlRecusaResponse>(StatusCodes.Status409Conflict);

        app.MapGet("/control/api/comunicados", async (HttpContext http, ComunicadosDaPlataforma comunicados, CancellationToken cancellationToken) =>
            {
                var r = await comunicados.ListarAsync(http.Administrador()!.AdministradorId, cancellationToken);
                http.Response.Headers.CacheControl = "no-store";
                return Results.Ok(r.Valor!.Select(Resumir).ToList());
            })
            .WithName("controlListarComunicados")
            .RequireControlSession(PermissoesDaPlataforma.PlataformaVer)
            .Produces<List<ComunicadoResumoResponse>>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapGet("/control/api/comunicados/{id:guid}", async (Guid id, HttpContext http, ComunicadosDaPlataforma comunicados, CancellationToken cancellationToken) =>
            {
                var r = await comunicados.DetalheAsync(http.Administrador()!.AdministradorId, id, cancellationToken);
                http.Response.Headers.CacheControl = "no-store";
                if (r.Status != StatusDaAcao.Feito)
                {
                    return Results.NotFound();
                }

                var d = r.Valor!;
                return Results.Ok(new ComunicadoDetalheResponse(
                    Resumir(d.Resumo),
                    [.. d.Organizacoes.Select(o => new ComunicadoOrganizacaoResponse(o.OrganizacaoId, o.Nome, o.Usuarios, o.Lidos))],
                    [.. d.Leituras.Select(l => new ComunicadoLeituraResponse(l.OrganizacaoId, l.UsuarioId, l.Nome, l.LidoEm))]));
            })
            .WithName("controlObterComunicado")
            .RequireControlSession(PermissoesDaPlataforma.PlataformaVer)
            .Produces<ComunicadoDetalheResponse>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        app.MapPost("/control/api/comunicados", async (PublicarComunicadoRequest body, HttpContext http, ComunicadosDaPlataforma comunicados, CancellationToken cancellationToken) =>
            {
                var r = await comunicados.PublicarAsync(Ator(http), new ComandoDeComunicado(body.Titulo, body.Corpo, body.Tipo, body.ParaTodas, body.Organizacoes, body.ExpiraEm), cancellationToken);
                return r.Status switch
                {
                    StatusDaAcao.Feito => Results.Json(new ComunicadoCriadoResponse(r.Valor), statusCode: StatusCodes.Status201Created),
                    StatusDaAcao.Invalida => Results.BadRequest(new ControlRecusaResponse("invalido")),
                    StatusDaAcao.NaoEncontrada => Results.NotFound(),
                    _ => Results.Json(new ControlRecusaResponse(r.Codigo ?? "recusada"), statusCode: StatusCodes.Status409Conflict),
                };
            })
            .WithName("controlPublicarComunicado")
            .RequireControlSession(PermissoesDaPlataforma.ComunicadoPublicar)
            .WithBodyLimit(16 * 1024)
            .Produces<ComunicadoCriadoResponse>(StatusCodes.Status201Created)
            .Produces<ControlRecusaResponse>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces<ControlRecusaResponse>(StatusCodes.Status409Conflict);
    }

    private static AtorDaPlataforma Ator(HttpContext http) => new(http.Administrador()!.AdministradorId, http.Connection.RemoteIpAddress?.ToString());

    private static ComandoDeFuncionalidade Comando(DefinirFuncionalidadeRequest b) => new(b.Funcionalidade, b.OrganizacaoAlvo, b.UnidadeAlvo, b.Ligada, b.Motivo, b.PlanoAlvo);

    private static ComunicadoResumoResponse Resumir(ResumoDeComunicado r) =>
        new(r.Comunicado.Id, r.Comunicado.Titulo, r.Comunicado.Corpo, r.Comunicado.Tipo, r.Comunicado.ParaTodas, r.Comunicado.PublicadoEm, r.Comunicado.ExpiraEm, r.Estado, r.Comunicado.AdministradorNome, r.Destinatarias, r.Usuarios, r.Lidos);

    private static IResult Resposta(HttpContext http, ResultadoDaAcao<ResultadoDeFuncionalidade> r)
    {
        http.Response.Headers.CacheControl = "no-store";
        return r.Status switch
        {
            StatusDaAcao.Feito or StatusDaAcao.JaEstava => Results.Ok(new AfetadasResponse(r.Valor!.Afetadas)),
            StatusDaAcao.Invalida => Results.BadRequest(new ControlRecusaResponse("invalido")),
            StatusDaAcao.NaoEncontrada => Results.NotFound(),
            _ => Results.Json(new ControlRecusaResponse(r.Codigo ?? "recusada"), statusCode: StatusCodes.Status409Conflict),
        };
    }
}
