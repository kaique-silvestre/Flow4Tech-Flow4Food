using Flow4Tech.Assistente.Application;
using Flow4Tech.Assistente.Domain;

namespace Flow4Tech.Api;

/// <summary><c>Aviso</c>: the notice of this provider, one paragraph per item.</summary>
internal sealed record ProvedorDeIaDto(string Id, string Nome, List<string> Aviso);

/// <summary>What is ever shown of a registered key: the provider and the last four characters. <c>AceitarDeNovo</c>: the notice changed since it was accepted.</summary>
internal sealed record ChaveDeIaDto(string Provedor, string Final, string Modelo, string ModeloNome, DateTimeOffset AceitoEm, bool AceitarDeNovo);

/// <summary>
/// The assistant's configuration as the ACTIVE unit sees it. <c>Disponivel</c> false: the server is not prepared to keep a key. <c>DaOrganizacao</c>: the key every unit uses. <c>DaUnidade</c>: the active unit's own.
/// <c>UnidadeSemIa</c>: the active unit works without AI.
/// </summary>
internal sealed record ConfiguracaoDoAssistenteDto(bool Disponivel, int AvisoVersao, List<ProvedorDeIaDto> Provedores, ChaveDeIaDto? DaOrganizacao, ChaveDeIaDto? DaUnidade, bool UnidadeSemIa);

/// <summary><c>Camada</c>: <c>organizacao</c>, or <c>unidade</c> for the unit ACTIVE in the session (never named by the client). <c>Chave</c> null: the stored one.</summary>
internal sealed record TestarChaveDeIaRequest(string? Camada, string? Provedor, string? Chave);

internal sealed record ModeloDeIaDto(string Id, string Nome);

internal sealed record ModelosDeIaDto(List<ModeloDeIaDto> Modelos);

/// <summary><c>AvisoVersao</c>: the notice the person accepted on the screen, null when none was asked.</summary>
internal sealed record SalvarChaveDeIaRequest(string? Camada, string? Provedor, string? Chave, string? Modelo, int? AvisoVersao);

/// <summary>
/// 400 <c>invalido</c>. 409 <c>indisponivel</c>, <c>sem-chave</c>, <c>aceite-necessario</c>, <c>mudou</c>. 422, what the provider answered: <c>chave-recusada</c>, <c>sem-credito</c>, <c>sem-permissao</c>,
/// <c>muitos-pedidos</c>, <c>modelo-recusado</c>, <c>provedor-fora</c>. Never 401 or 403 for the provider's refusal: those are about the person's own session.
/// </summary>
internal sealed record AssistenteErro(string Codigo);

internal static class AssistenteEndpoints
{
    private const long Body = 4096;

    public static void MapAssistente(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet("/assistente/configuracao", async (RequestContextAccessor request, ChaveDoAssistente chaves, CancellationToken cancellationToken) =>
            {
                var s = await chaves.SituacaoAsync(request, cancellationToken);
                return Results.Ok(new ConfiguracaoDoAssistenteDto(
                    s.Disponivel,
                    AvisoDeEnvio.Versao,
                    [.. chaves.Provedores.Select(p => new ProvedorDeIaDto(p.Id, p.Nome, [.. AvisoDeEnvio.Texto(p.Nome)]))],
                    Dto(s.DaOrganizacao?.Chave),
                    Dto(s.DaUnidade?.Chave),
                    s.DaUnidade is { SemIa: true }));
            })
            .WithName("getConfiguracaoDoAssistente")
            .RequireSession()
            .DenyDuringImpersonation()
            .RequirePermission(AssistentePermissions.ConfigurarChave)
            .Produces<ConfiguracaoDoAssistenteDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapPost("/assistente/chave/testar", async (TestarChaveDeIaRequest body, RequestContextAccessor request, ChaveDoAssistente chaves, CancellationToken cancellationToken) =>
            {
                if (DaUnidade(body.Camada) is not { } daUnidade)
                {
                    return Erro(ResultadoDaChave.Invalido, null);
                }

                var r = await chaves.TestarAsync(request, daUnidade, body.Provedor, body.Chave, cancellationToken);
                return r.Resultado == ResultadoDaChave.Ok ? Results.Ok(new ModelosDeIaDto([.. r.Modelos.Select(m => new ModeloDeIaDto(m.Id, m.Nome))])) : Erro(r.Resultado, r.Falha);
            })
            .WithName("testarChaveDoAssistente")
            .RequireSession()
            .DenyDuringImpersonation()
            .WithBodyLimit(Body)
            .RequirePermission(AssistentePermissions.ConfigurarChave, sensitive: true)
            .Produces<ModelosDeIaDto>()
            .Produces<AssistenteErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<AssistenteErro>(StatusCodes.Status409Conflict)
            .Produces<AssistenteErro>(StatusCodes.Status422UnprocessableEntity);

        app.MapPut("/assistente/chave", async (SalvarChaveDeIaRequest body, RequestContextAccessor request, ChaveDoAssistente chaves, CancellationToken cancellationToken) =>
            {
                if (DaUnidade(body.Camada) is not { } daUnidade)
                {
                    return Erro(ResultadoDaChave.Invalido, null);
                }

                var r = await chaves.SalvarAsync(request, new SalvarChave(daUnidade, body.Provedor, body.Chave, body.Modelo, body.AvisoVersao), cancellationToken);
                return r.Resultado == ResultadoDaChave.Ok ? Results.NoContent() : Erro(r.Resultado, r.Falha);
            })
            .WithName("salvarChaveDoAssistente")
            .RequireSession()
            .DenyDuringImpersonation()
            .WithBodyLimit(Body)
            .RequirePermission(AssistentePermissions.ConfigurarChave, sensitive: true)
            .Produces(StatusCodes.Status204NoContent)
            .Produces<AssistenteErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<AssistenteErro>(StatusCodes.Status409Conflict)
            .Produces<AssistenteErro>(StatusCodes.Status422UnprocessableEntity);

        app.MapDelete("/assistente/chave", async (string? camada, RequestContextAccessor request, ChaveDoAssistente chaves, CancellationToken cancellationToken) =>
            {
                if (DaUnidade(camada) is not { } daUnidade)
                {
                    return Erro(ResultadoDaChave.Invalido, null);
                }

                await chaves.RemoverAsync(request, daUnidade, cancellationToken);
                return Results.NoContent();
            })
            .WithName("removerChaveDoAssistente")
            .RequireSession()
            .DenyDuringImpersonation()
            .RequirePermission(AssistentePermissions.ConfigurarChave, sensitive: true)
            .Produces(StatusCodes.Status204NoContent)
            .Produces<AssistenteErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapPut("/assistente/unidade/sem-ia", async (RequestContextAccessor request, ChaveDoAssistente chaves, CancellationToken cancellationToken) =>
            {
                await chaves.DesligarNaUnidadeAsync(request, cancellationToken);
                return Results.NoContent();
            })
            .WithName("deixarUnidadeSemIa")
            .RequireSession()
            .DenyDuringImpersonation()
            .RequirePermission(AssistentePermissions.ConfigurarChave, sensitive: true)
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);
    }

    private static bool? DaUnidade(string? camada) => camada switch
    {
        "organizacao" => false,
        "unidade" => true,
        _ => null,
    };

    private static ChaveDeIaDto? Dto(ChaveDeIa? k) =>
        k is null ? null : new ChaveDeIaDto(k.Provedor, k.Final, k.Modelo, k.ModeloNome, k.AceitoEm, RegrasDaChave.PrecisaAceitar(k, k.Provedor, AvisoDeEnvio.Versao));

    private static IResult Erro(ResultadoDaChave resultado, FalhaDoProvedor? falha) => resultado switch
    {
        ResultadoDaChave.Invalido => Results.Json(new AssistenteErro("invalido"), statusCode: StatusCodes.Status400BadRequest),
        ResultadoDaChave.Indisponivel => Results.Json(new AssistenteErro("indisponivel"), statusCode: StatusCodes.Status409Conflict),
        ResultadoDaChave.SemChave => Results.Json(new AssistenteErro("sem-chave"), statusCode: StatusCodes.Status409Conflict),
        ResultadoDaChave.AceiteNecessario => Results.Json(new AssistenteErro("aceite-necessario"), statusCode: StatusCodes.Status409Conflict),
        ResultadoDaChave.Mudou => Results.Json(new AssistenteErro("mudou"), statusCode: StatusCodes.Status409Conflict),
        _ => Results.Json(
            new AssistenteErro(falha switch
            {
                FalhaDoProvedor.ChaveRecusada => "chave-recusada",
                FalhaDoProvedor.SemCredito => "sem-credito",
                FalhaDoProvedor.SemPermissao => "sem-permissao",
                FalhaDoProvedor.MuitosPedidos => "muitos-pedidos",
                FalhaDoProvedor.ModeloRecusado => "modelo-recusado",
                _ => "provedor-fora",
            }),
            statusCode: StatusCodes.Status422UnprocessableEntity),
    };
}
