using Flow4Tech.Kernel;
using Flow4Tech.Plataforma.Application;

namespace Flow4Tech.Api;

/// <summary>Login body of the Control Tower. Carries a password: it prints as a placeholder.</summary>
internal sealed record ControlLoginRequest(string? Email, string? Senha)
{
    public override string ToString() => "[login do control]";
}

internal sealed record ControlTrocarSenhaRequest(string? SenhaAtual, string? NovaSenha)
{
    public override string ToString() => "[trocar-senha do control]";
}

/// <summary>A session of the Control Tower as the client needs it. The refresh token is NOT here: it travels only in the HttpOnly cookie.</summary>
internal sealed record ControlSessaoResponse(string Token, DateTimeOffset ExpiraEm, bool DeveTrocarSenha)
{
    public override string ToString() => "[sessao do control]";
}

/// <summary>Who is signed in, what the menu may show and where from: the bar of the Control Tower (environment and address).</summary>
internal sealed record ControlEuResponse(Guid Id, string Nome, string Email, string Perfil, IReadOnlyList<string> Permissoes, string? Ip, string Ambiente);

internal static class ControlEndpoints
{
    private const long CredentialBody = 4096;
    private const long SmallBody = 1024;

    /// <summary>The refresh cookie of the control realm: another name than the app's, so neither realm ever reads the other's.</summary>
    public const string RefreshCookieName = "__Host-f4t_control_refresh";

    public static void MapControl(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapPost("/control/login", async (ControlLoginRequest body, HttpContext http, AcessoDoControl acesso, IClock clock, CancellationToken cancellationToken) =>
            {
                // One failure for everything (S13): wrong password, unknown e-mail, deactivated, locked after five attempts.
                var emitida = await acesso.EntrarAsync(body.Email, body.Senha, Cliente(http), cancellationToken);
                return emitida is null ? Results.Unauthorized() : Entregar(http, emitida, clock);
            })
            .WithName("controlLogin")
            .ControlPublic()
            .WithBodyLimit(CredentialBody)
            .Produces<ControlSessaoResponse>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status413PayloadTooLarge);

        app.MapPost("/control/renovar", async (HttpContext http, AcessoDoControl acesso, IClock clock, CancellationToken cancellationToken) =>
            {
                var emitida = await acesso.RenovarAsync(RefreshCookie.Read(http.Request, RefreshCookieName), cancellationToken);
                if (emitida is null)
                {
                    RefreshCookie.Clear(http.Response, RefreshCookieName);
                    return Results.Unauthorized();
                }

                return Entregar(http, emitida, clock);
            })
            .WithName("controlRenovar")
            .ControlPublic()
            .RequireCsrfGuard()
            .WithBodyLimit(SmallBody)
            .Produces<ControlSessaoResponse>()
            .Produces(StatusCodes.Status401Unauthorized);

        app.MapPost("/control/sair", async (HttpContext http, AcessoDoControl acesso, CancellationToken cancellationToken) =>
            {
                // The cookie names the session, or (an access token that is still valid) the Bearer header: either ends it. Nothing tells whether there was one.
                await acesso.SairPorRefreshAsync(RefreshCookie.Read(http.Request, RefreshCookieName), cancellationToken);
                var header = http.Request.Headers.Authorization;
                if (header.Count == 1 && header[0] is { } valor && valor.StartsWith("Bearer ", StringComparison.Ordinal)
                    && await acesso.AutenticarAsync(valor["Bearer ".Length..].Trim(), cancellationToken) is { } autenticado)
                {
                    await acesso.SairAsync(autenticado.SessaoId, cancellationToken);
                }

                RefreshCookie.Clear(http.Response, RefreshCookieName);
                return Results.NoContent();
            })
            .WithName("controlSair")
            .ControlPublic()
            .RequireCsrfGuard()
            .WithBodyLimit(SmallBody)
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized);

        app.MapPost("/control/trocar-senha", async (ControlTrocarSenhaRequest body, HttpContext http, AcessoDoControl acesso, IClock clock, CancellationToken cancellationToken) =>
            {
                var administrador = http.Administrador()!;
                var resultado = await acesso.TrocarSenhaAsync(administrador.AdministradorId, body.SenhaAtual, body.NovaSenha, Cliente(http), cancellationToken);
                return resultado.Status switch
                {
                    StatusDaTrocaDeSenha.Trocada => Entregar(http, resultado.Sessao!, clock),
                    StatusDaTrocaDeSenha.SenhaAtualInvalida => Results.BadRequest(new TrocarSenhaErro("senha-atual-invalida", [])),
                    StatusDaTrocaDeSenha.SenhaInvalida => Results.BadRequest(new TrocarSenhaErro("senha-invalida", [])),
                    StatusDaTrocaDeSenha.SenhaVazada => Results.BadRequest(new TrocarSenhaErro("senha-vazada", [])),
                    StatusDaTrocaDeSenha.VerificacaoIndisponivel => Results.Json(new TrocarSenhaErro("verificacao-indisponivel", []), statusCode: StatusCodes.Status503ServiceUnavailable),
                    _ => Results.StatusCode(StatusCodes.Status403Forbidden),
                };
            })
            .WithName("controlTrocarSenha")
            .RequireControlSession(null, allowPasswordChangePending: true)
            .WithBodyLimit(CredentialBody)
            .Produces<ControlSessaoResponse>()
            .Produces<TrocarSenhaErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<TrocarSenhaErro>(StatusCodes.Status503ServiceUnavailable);

        app.MapGet("/control/eu", async (HttpContext http, AcessoDoControl acesso, OpcoesDoControl opcoes, CancellationToken cancellationToken) =>
            {
                var eu = await acesso.EuAsync(http.Administrador()!.AdministradorId, cancellationToken);
                http.Response.Headers.CacheControl = "no-store";
                return eu is null
                    ? Results.Unauthorized()
                    : Results.Ok(new ControlEuResponse(eu.Id, eu.Nome, eu.Email, eu.Perfil, eu.Permissoes, http.Connection.RemoteIpAddress?.ToString(), opcoes.Ambiente));
            })
            .WithName("controlEu")
            .RequireControlSession(null)
            .Produces<ControlEuResponse>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapControlAdministradores();
    }

    private static ClienteDoControl Cliente(HttpContext http) => new(http.Connection.RemoteIpAddress?.ToString(), http.Request.Headers.UserAgent.ToString());

    /// <summary>The access token goes in the body (the client keeps it in memory), the refresh token only in the cookie; neither may be cached.</summary>
    private static IResult Entregar(HttpContext http, SessaoDoControlEmitida emitida, IClock clock)
    {
        http.Response.Headers.CacheControl = "no-store";
        RefreshCookie.Set(http.Response, emitida.RefreshToken, emitida.SessaoExpiraEm - clock.UtcNow, RefreshCookieName);
        return Results.Ok(new ControlSessaoResponse(emitida.AccessToken, emitida.AccessExpiraEm, emitida.DeveTrocarSenha));
    }
}
