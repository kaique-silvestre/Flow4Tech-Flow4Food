using Flow4Tech.Plataforma.Application;
using Flow4Tech.Plataforma.Domain;

namespace Flow4Tech.Api;

internal sealed record ControlReautenticarRequest(string? Senha)
{
    public override string ToString() => "[reautenticar do control]";
}

internal sealed record ControlCriarAdministradorRequest(string? Nome, string? Email, string? Perfil);

internal sealed record ControlMudarPerfilRequest(string? Perfil);

/// <summary>The temporary credential is a secret shown ONCE: it prints as a placeholder, travels only in this answer (no-store).</summary>
internal sealed record ControlAdministradorCriadoResponse(Guid Id, string CredencialTemporaria, DateTimeOffset ExpiraEm)
{
    public override string ToString() => "[administrador criado]";
}

internal sealed record ControlAdministradorResumo(Guid Id, string Nome, string Email, string Perfil, bool SuperAdmin, bool Ativo, bool Pendente, DateTimeOffset? UltimoLoginEm, string? UltimoIp);

internal sealed record ControlAdministradorFicha(
    Guid Id,
    string Nome,
    string Email,
    string Perfil,
    bool SuperAdmin,
    bool Ativo,
    bool Pendente,
    DateTimeOffset? UltimoLoginEm,
    string? UltimoIp,
    DateTimeOffset CriadoEm,
    string? CriadoPor,
    int SessoesAtivas,
    DateTimeOffset? DesativadoEm,
    string? DesativadoPor,
    IReadOnlyList<string> Permissoes);

internal sealed record ControlPermissaoDaMatriz(string Nome, bool Auditada, bool ComLimite, IReadOnlyList<string> Perfis);

internal sealed record ControlMatrizDePerfis(IReadOnlyList<string> Perfis, IReadOnlyList<ControlPermissaoDaMatriz> Permissoes);

/// <summary>The answer of a refused change: a code the screen can act on ("reautenticacao-necessaria" opens the password box).</summary>
internal sealed record ControlErro(string Codigo);

/// <summary>Administrators of the Control Tower (F4-0279). Every route needs <c>admin_plataforma:gerenciar</c> (the super admin only, 02d section 4); a change also needs the password retyped recently in the same session.</summary>
internal static class ControlAdministradores
{
    private const long SmallBody = 1024;

    public static void MapControlAdministradores(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapPost("/control/api/reautenticar", async (ControlReautenticarRequest body, HttpContext http, GestaoDeAdministradores gestao, CancellationToken cancellationToken) =>
            {
                var eu = http.Administrador()!;
                var resultado = await gestao.ReautenticarAsync(eu.AdministradorId, eu.SessaoId, body.Senha, Ip(http), cancellationToken);
                return resultado.Status == StatusDaGestao.Ok ? Results.NoContent() : Results.BadRequest(new ControlErro("senha-invalida"));
            })
            .WithName("controlReautenticar")
            .RequireControlSession(PermissoesDaPlataforma.AdminPlataformaGerenciar)
            .WithBodyLimit(SmallBody)
            .Produces(StatusCodes.Status204NoContent)
            .Produces<ControlErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapGet("/control/api/perfis", () =>
            {
                var matriz = GestaoDeAdministradores.Matriz();
                return Results.Ok(new ControlMatrizDePerfis(matriz.Perfis, [.. matriz.Permissoes.Select(p => new ControlPermissaoDaMatriz(p.Nome, p.Auditada, p.ComLimite, p.Perfis))]));
            })
            .WithName("controlPerfis")
            .RequireControlSession(PermissoesDaPlataforma.AdminPlataformaGerenciar)
            .Produces<ControlMatrizDePerfis>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapGet("/control/api/administradores", async (GestaoDeAdministradores gestao, CancellationToken cancellationToken) =>
            Results.Ok((await gestao.ListarAsync(cancellationToken)).Select(Resumir).ToList()))
            .WithName("controlAdministradores")
            .RequireControlSession(PermissoesDaPlataforma.AdminPlataformaGerenciar)
            .Produces<List<ControlAdministradorResumo>>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapGet("/control/api/administradores/{id:guid}", async (Guid id, GestaoDeAdministradores gestao, CancellationToken cancellationToken) =>
            {
                var ficha = await gestao.ObterAsync(id, cancellationToken);
                if (ficha is null)
                {
                    return Results.NotFound();
                }

                var r = ficha.Resumo;
                return Results.Ok(new ControlAdministradorFicha(
                    r.Id, r.Nome, r.Email, r.Perfil, r.SuperAdmin, r.Ativo, r.Pendente, r.UltimoLoginEm, r.UltimoIp, ficha.CriadoEm, ficha.CriadoPor, ficha.SessoesAtivas, ficha.DesativadoEm, ficha.DesativadoPor,
                    PerfisDaPlataforma.PermissoesDe(r.Perfil)));
            })
            .WithName("controlAdministrador")
            .RequireControlSession(PermissoesDaPlataforma.AdminPlataformaGerenciar)
            .Produces<ControlAdministradorFicha>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        app.MapPost("/control/api/administradores", async (ControlCriarAdministradorRequest body, HttpContext http, GestaoDeAdministradores gestao, CancellationToken cancellationToken) =>
            {
                var eu = http.Administrador()!;
                var resultado = await gestao.CriarAsync(eu.AdministradorId, eu.SessaoId, body.Nome, body.Email, body.Perfil, Ip(http), cancellationToken);
                http.Response.Headers.CacheControl = "no-store";
                return resultado.Status == StatusDaGestao.Criado
                    ? Results.Created($"/control/api/administradores/{resultado.Id}", new ControlAdministradorCriadoResponse(resultado.Id!.Value, resultado.Credencial!.Valor, resultado.CredencialExpiraEm!.Value))
                    : Recusa(resultado.Status);
            })
            .WithName("controlCriarAdministrador")
            .RequireControlSession(PermissoesDaPlataforma.AdminPlataformaGerenciar)
            .WithBodyLimit(SmallBody)
            .Produces<ControlAdministradorCriadoResponse>(StatusCodes.Status201Created)
            .Produces<ControlErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces<ControlErro>(StatusCodes.Status403Forbidden)
            .Produces<ControlErro>(StatusCodes.Status409Conflict);

        app.MapPost("/control/api/administradores/{id:guid}/desativar", async (Guid id, HttpContext http, GestaoDeAdministradores gestao, CancellationToken cancellationToken) =>
            {
                var eu = http.Administrador()!;
                var resultado = await gestao.DesativarAsync(eu.AdministradorId, eu.SessaoId, id, Ip(http), cancellationToken);
                return resultado.Status == StatusDaGestao.Ok ? Results.NoContent() : Recusa(resultado.Status);
            })
            .WithName("controlDesativarAdministrador")
            .RequireControlSession(PermissoesDaPlataforma.AdminPlataformaGerenciar)
            .WithBodyLimit(SmallBody)
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces<ControlErro>(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces<ControlErro>(StatusCodes.Status409Conflict);

        app.MapPost("/control/api/administradores/{id:guid}/perfil", async (Guid id, ControlMudarPerfilRequest body, HttpContext http, GestaoDeAdministradores gestao, CancellationToken cancellationToken) =>
            {
                var eu = http.Administrador()!;
                var resultado = await gestao.MudarPerfilAsync(eu.AdministradorId, eu.SessaoId, id, body.Perfil, Ip(http), cancellationToken);
                return resultado.Status == StatusDaGestao.Ok ? Results.NoContent() : Recusa(resultado.Status);
            })
            .WithName("controlMudarPerfilDoAdministrador")
            .RequireControlSession(PermissoesDaPlataforma.AdminPlataformaGerenciar)
            .WithBodyLimit(SmallBody)
            .Produces(StatusCodes.Status204NoContent)
            .Produces<ControlErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces<ControlErro>(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces<ControlErro>(StatusCodes.Status409Conflict);
    }

    private static string? Ip(HttpContext http) => http.Connection.RemoteIpAddress?.ToString();

    private static ControlAdministradorResumo Resumir(ResumoDeAdministrador r) => new(r.Id, r.Nome, r.Email, r.Perfil, r.SuperAdmin, r.Ativo, r.Pendente, r.UltimoLoginEm, r.UltimoIp);

    private static IResult Recusa(StatusDaGestao status) => status switch
    {
        StatusDaGestao.ReautenticacaoNecessaria => Results.Json(new ControlErro("reautenticacao-necessaria"), statusCode: StatusCodes.Status403Forbidden),
        StatusDaGestao.SuperProtegido => Results.Conflict(new ControlErro("super-protegido")),
        StatusDaGestao.EmailEmUso => Results.Conflict(new ControlErro("email-em-uso")),
        StatusDaGestao.JaDesativado => Results.Conflict(new ControlErro("ja-desativado")),
        StatusDaGestao.PerfilNaoOferecido => Results.BadRequest(new ControlErro("perfil-nao-oferecido")),
        StatusDaGestao.NaoEncontrado => Results.NotFound(),
        _ => Results.BadRequest(new ControlErro("dados-invalidos")),
    };
}
