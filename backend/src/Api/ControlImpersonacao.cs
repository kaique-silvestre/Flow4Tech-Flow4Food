using Flow4Tech.Plataforma.Application;
using Flow4Tech.Plataforma.Domain;

namespace Flow4Tech.Api;

internal sealed record ImpersonacaoSituacaoResponse(bool Permitido, string? Razao, bool Livre, bool PermiteEscrita, int? MinutosMaximos, bool MotivoObrigatorio, bool Desligada);

/// <summary>The body of the request: who to enter as, the mode, how long (null only for the free administrator) and why. The organization is the one of the route; nothing here names an administrator.</summary>
internal sealed record PedirImpersonacaoRequest(Guid? ContaId, string? Modo, int? Minutos, string? Motivo);

/// <summary>The one-time code is a secret: it is in this answer only, never stored in the platform, never in a log or in the trail. <see cref="UrlDoApp"/> carries it in the FRAGMENT (never sent to a server nor written in a log).</summary>
internal sealed record ImpersonacaoPedidaResponse(Guid ImpersonacaoId, string Codigo, DateTimeOffset ExpiraEm, string UsuarioNome, string Modo, int? Minutos, string? UrlDoApp)
{
    public override string ToString() => "[impersonacao pedida]";
}

internal sealed record PoliticaDeImpersonacaoResponse(bool Livre, bool Padrao, bool PermiteEscrita, int MinutosMaximos, bool MotivoObrigatorio);

internal sealed record DefinirPoliticaDeImpersonacaoRequest(bool? PermiteEscrita, int? MinutosMaximos, bool? MotivoObrigatorio);

/// <summary>Impersonation in the Control Tower (F4-0288): the request on the organization's file and the policy on the administrator's file. Scope and policy are applied in the service.</summary>
internal static class ControlImpersonacao
{
    private const long SmallBody = 4096;

    public static void MapControlImpersonacao(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet("/control/api/organizacoes/{id:guid}/impersonacao", async (Guid id, HttpContext http, ImpersonacaoDaPlataforma impersonacao, CancellationToken cancellationToken) =>
            {
                var r = await impersonacao.SituacaoAsync(http.Administrador()!.AdministradorId, id, cancellationToken);
                http.Response.Headers.CacheControl = "no-store";
                return r.Status == StatusDaAcao.Feito
                    ? Results.Ok(new ImpersonacaoSituacaoResponse(r.Valor!.Permitido, r.Valor.Razao, r.Valor.Livre, r.Valor.PermiteEscrita, r.Valor.MinutosMaximos, r.Valor.MotivoObrigatorio, r.Valor.Desligada))
                    : Results.NotFound();
            })
            .WithName("controlImpersonacaoSituacao")
            .RequireControlSession(PermissoesDaPlataforma.SuporteImpersonar)
            .Produces<ImpersonacaoSituacaoResponse>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        app.MapPost("/control/api/organizacoes/{id:guid}/impersonacao", async (Guid id, PedirImpersonacaoRequest body, HttpContext http, ImpersonacaoDaPlataforma impersonacao, IConfiguration configuration, CancellationToken cancellationToken) =>
            {
                var eu = http.Administrador()!;
                var r = await impersonacao.PedirAsync(new AtorDaPlataforma(eu.AdministradorId, http.Connection.RemoteIpAddress?.ToString()), id, body.ContaId, body.Modo, body.Minutos, body.Motivo, cancellationToken);
                // The code must not be cached by anything.
                http.Response.Headers.CacheControl = "no-store";
                return r.Status switch
                {
                    StatusDaAcao.Feito => Results.Json(Responder(r.Valor!, configuration["Flow4Tech:App:BaseUrl"]), statusCode: StatusCodes.Status201Created),
                    StatusDaAcao.Invalida => Results.BadRequest(new ControlRecusaResponse(r.Codigo ?? "invalido")),
                    StatusDaAcao.NaoEncontrada => Results.NotFound(),
                    _ => Results.Json(new ControlRecusaResponse(r.Codigo ?? "recusada"), statusCode: r.Codigo is "modo-nao-permitido" or "tempo-excedido" or "motivo-obrigatorio" ? StatusCodes.Status403Forbidden : StatusCodes.Status409Conflict),
                };
            })
            .WithName("controlPedirImpersonacao")
            .RequireControlSession(PermissoesDaPlataforma.SuporteImpersonar)
            .WithBodyLimit(SmallBody)
            .Produces<ImpersonacaoPedidaResponse>(StatusCodes.Status201Created)
            .Produces<ControlRecusaResponse>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces<ControlRecusaResponse>(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces<ControlRecusaResponse>(StatusCodes.Status409Conflict);

        app.MapGet("/control/api/administradores/{id:guid}/politica-de-impersonacao", async (Guid id, HttpContext http, ImpersonacaoDaPlataforma impersonacao, CancellationToken cancellationToken) =>
            {
                var r = await impersonacao.LerPoliticaAsync(id, cancellationToken);
                http.Response.Headers.CacheControl = "no-store";
                return r.Status == StatusDaAcao.Feito ? Results.Ok(Politica(r.Valor!)) : Results.NotFound();
            })
            .WithName("controlPoliticaDeImpersonacao")
            .RequireControlSession(PermissoesDaPlataforma.AdminPlataformaGerenciar)
            .Produces<PoliticaDeImpersonacaoResponse>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        app.MapPut("/control/api/administradores/{id:guid}/politica-de-impersonacao", async (Guid id, DefinirPoliticaDeImpersonacaoRequest body, HttpContext http, ImpersonacaoDaPlataforma impersonacao, CancellationToken cancellationToken) =>
            {
                var eu = http.Administrador()!;
                var r = await impersonacao.DefinirPoliticaAsync(new AtorDaPlataforma(eu.AdministradorId, http.Connection.RemoteIpAddress?.ToString()), id, body.PermiteEscrita, body.MinutosMaximos, body.MotivoObrigatorio, cancellationToken);
                return r.Status switch
                {
                    StatusDaAcao.Feito => Results.Ok(Politica(r.Valor!)),
                    StatusDaAcao.Invalida => Results.BadRequest(new ControlRecusaResponse("invalido")),
                    StatusDaAcao.NaoEncontrada => Results.NotFound(),
                    _ => Results.Json(new ControlRecusaResponse(r.Codigo ?? "recusada"), statusCode: StatusCodes.Status409Conflict),
                };
            })
            .WithName("controlDefinirPoliticaDeImpersonacao")
            .RequireControlSession(PermissoesDaPlataforma.SuporteImpersonarPoliticaConfigurar)
            .WithBodyLimit(SmallBody)
            .Produces<PoliticaDeImpersonacaoResponse>()
            .Produces<ControlRecusaResponse>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces<ControlRecusaResponse>(StatusCodes.Status409Conflict);
    }

    private static PoliticaDeImpersonacaoResponse Politica(PoliticaDoAdministrador p) => new(p.Livre, p.Padrao, p.PermiteEscrita, p.MinutosMaximos, p.MotivoObrigatorio);

    private static ImpersonacaoPedidaResponse Responder(ImpersonacaoPedida p, string? baseDoApp) =>
        new(p.ImpersonacaoId, p.Codigo, p.ExpiraEm, p.UsuarioNome, p.Modo, p.Minutos, string.IsNullOrWhiteSpace(baseDoApp) ? null : $"{baseDoApp.TrimEnd('/')}/#imp={p.Codigo}");
}
