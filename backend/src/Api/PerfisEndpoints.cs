using Flow4Tech.Identidade.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Permissoes.Application;
using Flow4Tech.Permissoes.Domain;

namespace Flow4Tech.Api;

/// <summary>A rule as the owner proposes or reads it (<c>UnidadeDaRegraId</c> limits the rule to one unit of the SESSION organization; it is not the request context). <c>Efeito</c> is <c>allow</c> or <c>deny</c>; limits (cents, percent) only on allow. Nothing here names an organization: it is the session's.</summary>
internal sealed record RegraDto(string? Efeito, string? Permissao, Guid? UnidadeDaRegraId, decimal? MaxPercentual, long? MaxValorCentavos, long? TetoDiarioCentavos);

internal sealed record PerfilDto(Guid Id, string Nome, string? Modelo, bool AcompanhaModelo, List<RegraDto> Regras, bool Ativo, bool Bloqueado, string? ModeloChave);

internal sealed record ModeloCriadoDto(string Chave, string Nome, bool Criado, Guid? PerfilId);

internal sealed record DefinirOverridesRequest(List<RegraDto>? Regras);

internal sealed record SubstituirRegrasRequest(List<RegraDto>? Regras);

/// <summary>One column of the matrix: <c>Id</c> is null and <c>Editavel</c> false for a factory profile (read-only, only duplicable).</summary>
internal sealed record ColunaDaMatrizDto(string Chave, string Nome, Guid? Id, bool Editavel, string? Modelo, bool AcompanhaModelo, List<RegraDto> Regras, bool Ativo, bool Bloqueado);

internal sealed record MatrizDto(List<string> Permissoes, List<ColunaDaMatrizDto> Perfis);

internal sealed record PerfisDaPessoaResponse(List<PerfilDto> Perfis, List<RegraDto> Overrides);

internal sealed record ContaDaListaDto(Guid Id, string Nome, string? Usuario, bool Dono, bool Ativa, List<Guid> UnidadeIds, List<Guid> PerfilIds, DateTimeOffset? UltimoAcessoEm, string? UltimoDispositivo, string? UltimoIp);

internal sealed record DefinirAtivoRequest(bool? Ativo);

internal sealed record DefinirBloqueioRequest(bool? Bloqueado);

internal sealed record DistribuirPermissoesRequest(List<string>? Permissoes);

/// <summary>The permissions of the ready-made model that a profile lacks; only the owner's explicit call hands them over.</summary>
internal sealed record PendenciaDePerfilDto(Guid PerfilId, string Nome, string ModeloChave, List<string> Permissoes);

internal sealed record PerfilErro(string Codigo);

internal static class PerfisEndpoints
{
    private const long Body = 64 * 1024;

    public static void MapPerfis(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapPost("/perfis/modelos", async (RequestContextAccessor request, GestaoDePerfis perfis, CancellationToken cancellationToken) =>
            {
                var r = await perfis.CriarModelosAsync(request, cancellationToken);
                return r.Resultado == ResultadoGestao.Ok
                    ? Results.Json(r.Modelos.Select(m => new ModeloCriadoDto(m.Chave, m.Nome, m.Criado, m.PerfilId)).ToList(), statusCode: StatusCodes.Status201Created)
                    : Erro(r.Resultado);
            })
            .WithName("criarPerfisModelo")
            .RequireSession()
            .WithBodyLimit(1024)
            .RequirePermission(PerfisPermissions.Gerir)
            .Produces<List<ModeloCriadoDto>>(StatusCodes.Status201Created)
            .Produces<PerfilErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapGet("/perfis", async (RequestContextAccessor request, GestaoDePerfis perfis, CancellationToken cancellationToken) =>
            {
                var r = await perfis.ListarAsync(request, cancellationToken);
                return r.Resultado == ResultadoGestao.Ok ? Results.Ok(r.Perfis.Select(Dto).ToList()) : Erro(r.Resultado);
            })
            .WithName("listPerfis")
            .RequireSession()
            .RequirePermission(PerfisPermissions.Ver)
            .Produces<List<PerfilDto>>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapGet("/perfis/matriz", async (RequestContextAccessor request, GestaoDePerfis perfis, CancellationToken cancellationToken) =>
            {
                var r = await perfis.MatrizAsync(request, cancellationToken);
                return r.Resultado == ResultadoGestao.Ok
                    ? Results.Ok(new MatrizDto([.. r.Permissoes], [.. r.Perfis.Select(p => new ColunaDaMatrizDto(p.Chave, p.Nome, p.Id, p.Editavel, p.Modelo, p.AcompanhaModelo, [.. p.Regras.Select(Dto)], p.Ativo, p.Bloqueado))]))
                    : Erro(r.Resultado);
            })
            .WithName("getMatrizDePerfis")
            .RequireSession()
            .RequirePermission(PerfisPermissions.Ver)
            .Produces<MatrizDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapPut("/perfis/{perfil}/regras", async (string perfil, SubstituirRegrasRequest body, RequestContextAccessor request, GestaoDePerfis perfis, CancellationToken cancellationToken) =>
            {
                var regras = Regras(body.Regras);
                return regras is null ? Erro(ResultadoGestao.Invalido) : Resposta(await perfis.SubstituirRegrasAsync(request, perfil, regras, cancellationToken));
            })
            .WithName("substituirRegrasDoPerfil")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(PerfisPermissions.Gerir)
            .Produces(StatusCodes.Status204NoContent)
            .Produces<PerfilErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<PerfilErro>(StatusCodes.Status404NotFound)
            .Produces<PerfilErro>(StatusCodes.Status409Conflict);

        app.MapGet("/perfis/permissoes-pendentes", async (RequestContextAccessor request, GestaoDePerfis perfis, CancellationToken cancellationToken) =>
            {
                var r = await perfis.PendenciasAsync(request, cancellationToken);
                return r.Resultado == ResultadoGestao.Ok
                    ? Results.Ok(r.Pendencias.Select(p => new PendenciaDePerfilDto(p.PerfilId, p.Nome, p.ModeloChave, [.. p.Permissoes])).ToList())
                    : Erro(r.Resultado);
            })
            .WithName("listPermissoesPendentesDosPerfis")
            .RequireSession()
            .RequirePermission(PerfisPermissions.Ver)
            .Produces<List<PendenciaDePerfilDto>>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapPost("/perfis/{id:guid}/distribuir-permissoes", async (Guid id, DistribuirPermissoesRequest body, RequestContextAccessor request, GestaoDePerfis perfis, CancellationToken cancellationToken) =>
                body.Permissoes is null ? Erro(ResultadoGestao.Invalido) : Resposta(await perfis.DistribuirPermissoesAsync(request, id, body.Permissoes, cancellationToken)))
            .WithName("distribuirPermissoesAoPerfil")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(PerfisPermissions.Gerir)
            .Produces(StatusCodes.Status204NoContent)
            .Produces<PerfilErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<PerfilErro>(StatusCodes.Status404NotFound)
            .Produces<PerfilErro>(StatusCodes.Status409Conflict);

        app.MapDelete("/perfis/{id:guid}", async (Guid id, RequestContextAccessor request, GestaoDePerfis perfis, CancellationToken cancellationToken) =>
                Resposta(await perfis.ExcluirAsync(request, id, cancellationToken)))
            .WithName("excluirPerfil")
            .RequireSession()
            .RequirePermission(PerfisPermissions.Gerir)
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<PerfilErro>(StatusCodes.Status404NotFound)
            .Produces<PerfilErro>(StatusCodes.Status409Conflict);

        app.MapPut("/perfis/{id:guid}/ativo", async (Guid id, DefinirAtivoRequest body, RequestContextAccessor request, GestaoDePerfis perfis, CancellationToken cancellationToken) =>
                body.Ativo is null ? Erro(ResultadoGestao.Invalido) : Resposta(await perfis.DefinirAtivoAsync(request, id, body.Ativo.Value, cancellationToken)))
            .WithName("definirAtivoDoPerfil")
            .RequireSession()
            .WithBodyLimit(1024)
            .RequirePermission(PerfisPermissions.Gerir)
            .Produces(StatusCodes.Status204NoContent)
            .Produces<PerfilErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<PerfilErro>(StatusCodes.Status404NotFound)
            .Produces<PerfilErro>(StatusCodes.Status409Conflict);

        app.MapPut("/perfis/{id:guid}/bloqueio", async (Guid id, DefinirBloqueioRequest body, RequestContextAccessor request, GestaoDePerfis perfis, CancellationToken cancellationToken) =>
                body.Bloqueado is null ? Erro(ResultadoGestao.Invalido) : Resposta(await perfis.DefinirBloqueioAsync(request, id, body.Bloqueado.Value, cancellationToken)))
            .WithName("definirBloqueioDoPerfil")
            .RequireSession()
            .WithBodyLimit(1024)
            .RequirePermission(PerfisPermissions.Gerir)
            .Produces(StatusCodes.Status204NoContent)
            .Produces<PerfilErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<PerfilErro>(StatusCodes.Status404NotFound);

        app.MapGet("/contas", async (RequestContextAccessor request, IUnitOfWork unitOfWork, IContaStore contas, IPerfilStore perfis, CancellationToken cancellationToken) =>
            {
                var organizationId = request.Organization.OrganizationId;
                var lista = await unitOfWork.ExecuteAsync(
                    request,
                    async ct =>
                    {
                        var todas = await contas.ListarAsync(organizationId, ct);
                        var atribuicoes = (await perfis.AtribuicoesAsync(organizationId, ct)).ToLookup(a => a.UsuarioId, a => a.PerfilId);
                        return todas.Select(c => new ContaDaListaDto(c.Id, c.Nome, c.Usuario, c.Dono, c.Ativa, [.. c.Unidades], [.. atribuicoes[c.Id].Order()], c.UltimoAcessoEm, c.UltimoDispositivo, c.UltimoIp)).ToList();
                    },
                    cancellationToken);
                return Results.Ok(lista);
            })
            .WithName("listContas")
            .RequireSession()
            .RequirePermission(PerfisPermissions.Ver)
            .Produces<List<ContaDaListaDto>>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapGet("/contas/{id:guid}/perfis", async (Guid id, RequestContextAccessor request, GestaoDePerfis perfis, CancellationToken cancellationToken) =>
            {
                var r = await perfis.PerfisDaPessoaAsync(request, id, cancellationToken);
                return r.Resultado == ResultadoGestao.Ok
                    ? Results.Ok(new PerfisDaPessoaResponse([.. r.Perfis.Select(Dto)], [.. r.Overrides.Select(Dto)]))
                    : Erro(r.Resultado);
            })
            .WithName("listPerfisDaConta")
            .RequireSession()
            .RequirePermission(PerfisPermissions.Ver)
            .Produces<PerfisDaPessoaResponse>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<PerfilErro>(StatusCodes.Status404NotFound);

        app.MapPut("/contas/{id:guid}/perfis/{perfilId:guid}", async (Guid id, Guid perfilId, RequestContextAccessor request, GestaoDePerfis perfis, CancellationToken cancellationToken) =>
                Resposta(await perfis.AtribuirAsync(request, id, perfilId, cancellationToken)))
            .WithName("atribuirPerfil")
            .RequireSession()
            .RequirePermission(PerfisPermissions.Atribuir)
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<PerfilErro>(StatusCodes.Status404NotFound);

        app.MapDelete("/contas/{id:guid}/perfis/{perfilId:guid}", async (Guid id, Guid perfilId, RequestContextAccessor request, GestaoDePerfis perfis, CancellationToken cancellationToken) =>
                Resposta(await perfis.RemoverAtribuicaoAsync(request, id, perfilId, cancellationToken)))
            .WithName("removerAtribuicaoDePerfil")
            .RequireSession()
            .RequirePermission(PerfisPermissions.Atribuir)
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<PerfilErro>(StatusCodes.Status404NotFound);

        app.MapPut("/contas/{id:guid}/overrides", async (Guid id, DefinirOverridesRequest body, RequestContextAccessor request, GestaoDePerfis perfis, CancellationToken cancellationToken) =>
            {
                var regras = Regras(body.Regras);
                return regras is null ? Erro(ResultadoGestao.Invalido) : Resposta(await perfis.DefinirOverridesAsync(request, id, regras, cancellationToken));
            })
            .WithName("definirOverridesDaConta")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(PerfisPermissions.Atribuir)
            .Produces(StatusCodes.Status204NoContent)
            .Produces<PerfilErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<PerfilErro>(StatusCodes.Status404NotFound);
    }

    private static PerfilDto Dto(PerfilPersonalizado p) => new(p.Id, p.Nome, p.Modelo, p.AcompanhaModelo, [.. p.Regras.Select(Dto)], p.Ativo, p.Bloqueado, p.ModeloChave);

    private static RegraDto Dto(RegraDeAcesso r) =>
        new(r.Effect == RuleEffect.Allow ? "allow" : "deny", r.Permission, r.UnitId, r.MaxPercent, r.MaxValueCents, r.DailyCapCents);

    /// <summary>Null when the body is missing or names an effect that is neither allow nor deny; the service validates the rest (catalog, limits, units).</summary>
    private static List<RegraDeAcesso>? Regras(List<RegraDto>? regras)
    {
        if (regras is null)
        {
            return null;
        }

        var result = new List<RegraDeAcesso>(regras.Count);
        foreach (var r in regras)
        {
            var effect = r.Efeito switch
            {
                "allow" => (RuleEffect?)RuleEffect.Allow,
                "deny" => RuleEffect.Deny,
                _ => null,
            };
            if (effect is null || r.Permissao is null)
            {
                return null;
            }

            result.Add(new RegraDeAcesso(effect.Value, r.Permissao, r.UnidadeDaRegraId, r.MaxPercentual, r.MaxValorCentavos, r.TetoDiarioCentavos));
        }

        return result;
    }

    private static IResult Resposta(ResultadoGestao resultado) => resultado == ResultadoGestao.Ok ? Results.NoContent() : Erro(resultado);

    // Refusals about rights (not allowed, own rights, escalation) are 403 with an EMPTY body: the reason is audited, never told.
    private static IResult Erro(ResultadoGestao resultado) => resultado switch
    {
        ResultadoGestao.Negado or ResultadoGestao.AutoPromocao or ResultadoGestao.EscalacaoNegada => Results.StatusCode(StatusCodes.Status403Forbidden),
        ResultadoGestao.PerfilDeFabrica => Results.Json(new PerfilErro("perfil-de-fabrica"), statusCode: StatusCodes.Status409Conflict),
        ResultadoGestao.PerfilEmUso => Results.Json(new PerfilErro("perfil-em-uso"), statusCode: StatusCodes.Status409Conflict),
        ResultadoGestao.PerfilBloqueado => Results.Json(new PerfilErro("perfil-bloqueado"), statusCode: StatusCodes.Status409Conflict),
        ResultadoGestao.NaoEncontrado => Results.Json(new PerfilErro("nao-encontrado"), statusCode: StatusCodes.Status404NotFound),
        _ => Results.Json(new PerfilErro("invalido"), statusCode: StatusCodes.Status400BadRequest),
    };
}
