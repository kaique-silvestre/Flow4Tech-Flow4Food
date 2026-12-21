using Flow4Tech.Permissoes.Application;
using Flow4Tech.Plataforma.Application;
using Flow4Tech.Plataforma.Domain;

namespace Flow4Tech.Api;

internal sealed record PerfilDoUsuarioResponse(Guid Id, string Nome);

internal sealed record UnidadeDoUsuarioResponse(Guid Id, string Nome);

internal sealed record UsuarioDaOrganizacaoResponse(
    Guid Id,
    string Nome,
    string? Email,
    string? Usuario,
    bool Dono,
    bool Ativo,
    bool DeveTrocarSenha,
    DateTimeOffset? CredencialExpiraEm,
    DateTimeOffset? UltimoAcesso,
    IReadOnlyList<PerfilDoUsuarioResponse> Perfis,
    IReadOnlyList<UnidadeDoUsuarioResponse> Unidades);

internal sealed record UsuariosDaOrganizacaoResponse(IReadOnlyList<UsuarioDaOrganizacaoResponse> Usuarios, IReadOnlyList<UnidadeDoUsuarioResponse> Unidades);

internal sealed record PerfilDaOrganizacaoResponse(Guid Id, string Nome, string? ModeloChave, bool Ativo, bool Bloqueado, int Regras, int Titulares);

internal sealed record ModeloOferecidoResponse(string Chave, string Nome, int Permissoes, Guid? PerfilId);

internal sealed record PerfisDaOrganizacaoResponse(IReadOnlyList<PerfilDaOrganizacaoResponse> Perfis, IReadOnlyList<ModeloOferecidoResponse> Modelos);

internal sealed record CriarUsuarioRequest(string? Usuario, string? Nome, List<Guid>? UnidadeIds, string? Motivo);

/// <summary>The temporary credential is shown once, by this answer only (never stored, never in a log or in any trail).</summary>
internal sealed record CredencialEmitidaResponse(Guid? Id, string CredencialTemporaria, DateTimeOffset ExpiraEm)
{
    public override string ToString() => "[credencial emitida]";
}

internal sealed record RenomearUsuarioRequest(string? Nome, string? Motivo);

internal sealed record DefinirDonoRequest(bool Dono, string? Motivo);

internal sealed record AplicarModeloRequest(string? Chave, string? Motivo);

internal sealed record ModeloAplicadoResponse(Guid? PerfilId);

/// <summary>Users and profiles of an organization in the Control Tower (F4-0278). Reads ask <c>organizacao:ver</c>, every change asks <c>usuario_organizacao:gerenciar</c>; the scope of the administrator is applied in the service (outside it: the same 404).</summary>
internal static class ControlUsuarios
{
    private const long SmallBody = 4096;

    public static void MapControlUsuarios(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet("/control/api/organizacoes/{id:guid}/usuarios", async (Guid id, HttpContext http, UsuariosDasOrganizacoes usuarios, CancellationToken cancellationToken) =>
            {
                var r = await usuarios.ListarAsync(http.Administrador()!.AdministradorId, id, cancellationToken);
                http.Response.Headers.CacheControl = "no-store";
                return r.Status == StatusDaAcao.Feito
                    ? Results.Ok(new UsuariosDaOrganizacaoResponse([.. r.Valor!.Usuarios.Select(Resumir)], [.. r.Valor.Unidades.Select(u => new UnidadeDoUsuarioResponse(u.Id, u.Nome))]))
                    : Resposta(r);
            })
            .WithName("controlListarUsuariosDaOrganizacao")
            .RequireControlSession(PermissoesDaPlataforma.OrganizacaoVer)
            .Produces<UsuariosDaOrganizacaoResponse>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        app.MapGet("/control/api/organizacoes/{id:guid}/perfis", async (Guid id, HttpContext http, UsuariosDasOrganizacoes usuarios, CancellationToken cancellationToken) =>
            {
                var r = await usuarios.PerfisAsync(http.Administrador()!.AdministradorId, id, cancellationToken);
                http.Response.Headers.CacheControl = "no-store";
                return r.Status == StatusDaAcao.Feito
                    ? Results.Ok(new PerfisDaOrganizacaoResponse(
                        [.. r.Valor!.Perfis.Select(p => new PerfilDaOrganizacaoResponse(p.Id, p.Nome, p.ModeloChave, p.Ativo, p.Bloqueado, p.Regras, p.Titulares))],
                        [.. r.Valor.Modelos.Select(m => new ModeloOferecidoResponse(m.Chave, m.Nome, m.Permissoes, m.PerfilId))]))
                    : Resposta(r);
            })
            .WithName("controlListarPerfisDaOrganizacao")
            .RequireControlSession(PermissoesDaPlataforma.OrganizacaoVer)
            .Produces<PerfisDaOrganizacaoResponse>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        app.MapPost("/control/api/organizacoes/{id:guid}/usuarios", async (Guid id, CriarUsuarioRequest body, HttpContext http, UsuariosDasOrganizacoes usuarios, CancellationToken cancellationToken) =>
            {
                var r = await usuarios.CriarAsync(Ator(http), id, body.Usuario, body.Nome, body.UnidadeIds, body.Motivo, cancellationToken);
                http.Response.Headers.CacheControl = "no-store";
                return r.Status == StatusDaAcao.Feito
                    ? Results.Json(new CredencialEmitidaResponse(r.Valor!.ContaId, r.Valor.Credencial, r.Valor.ExpiraEm), statusCode: StatusCodes.Status201Created)
                    : Resposta(r);
            })
            .WithName("controlCriarUsuarioDaOrganizacao")
            .RequireControlSession(PermissoesDaPlataforma.UsuarioOrganizacaoGerenciar)
            .WithBodyLimit(SmallBody)
            .Produces<CredencialEmitidaResponse>(StatusCodes.Status201Created)
            .Produces<ControlRecusaResponse>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces<ControlRecusaResponse>(StatusCodes.Status409Conflict);

        app.MapPut("/control/api/organizacoes/{id:guid}/usuarios/{contaId:guid}", async (Guid id, Guid contaId, RenomearUsuarioRequest body, HttpContext http, UsuariosDasOrganizacoes usuarios, CancellationToken cancellationToken) =>
                Resposta(await usuarios.RenomearAsync(Ator(http), id, contaId, body.Nome, body.Motivo, cancellationToken)))
            .WithName("controlEditarUsuarioDaOrganizacao")
            .RequireControlSession(PermissoesDaPlataforma.UsuarioOrganizacaoGerenciar)
            .WithBodyLimit(SmallBody)
            .Produces(StatusCodes.Status204NoContent)
            .Produces<ControlRecusaResponse>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces<ControlRecusaResponse>(StatusCodes.Status409Conflict);

        app.MapPost("/control/api/organizacoes/{id:guid}/usuarios/{contaId:guid}/redefinir-acesso", async (Guid id, Guid contaId, MotivoRequest body, HttpContext http, UsuariosDasOrganizacoes usuarios, CancellationToken cancellationToken) =>
            {
                var r = await usuarios.RedefinirAcessoAsync(Ator(http), id, contaId, body.Motivo, cancellationToken);
                http.Response.Headers.CacheControl = "no-store";
                return r.Status == StatusDaAcao.Feito
                    ? Results.Ok(new CredencialEmitidaResponse(r.Valor!.ContaId, r.Valor.Credencial, r.Valor.ExpiraEm))
                    : Resposta(r);
            })
            .WithName("controlRedefinirAcessoDoUsuario")
            .RequireControlSession(PermissoesDaPlataforma.UsuarioOrganizacaoGerenciar)
            .WithBodyLimit(SmallBody)
            .Produces<CredencialEmitidaResponse>()
            .Produces<ControlRecusaResponse>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces<ControlRecusaResponse>(StatusCodes.Status409Conflict);

        app.MapPost("/control/api/organizacoes/{id:guid}/usuarios/{contaId:guid}/desativar", async (Guid id, Guid contaId, MotivoRequest body, HttpContext http, UsuariosDasOrganizacoes usuarios, CancellationToken cancellationToken) =>
                Resposta(await usuarios.DesativarAsync(Ator(http), id, contaId, body.Motivo, cancellationToken)))
            .WithName("controlDesativarUsuarioDaOrganizacao")
            .RequireControlSession(PermissoesDaPlataforma.UsuarioOrganizacaoGerenciar)
            .WithBodyLimit(SmallBody)
            .Produces(StatusCodes.Status204NoContent)
            .Produces<ControlRecusaResponse>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces<ControlRecusaResponse>(StatusCodes.Status409Conflict);

        app.MapPost("/control/api/organizacoes/{id:guid}/usuarios/{contaId:guid}/dono", async (Guid id, Guid contaId, DefinirDonoRequest body, HttpContext http, UsuariosDasOrganizacoes usuarios, CancellationToken cancellationToken) =>
                Resposta(await usuarios.DefinirDonoAsync(Ator(http), id, contaId, body.Dono, body.Motivo, cancellationToken)))
            .WithName("controlDefinirDonoDoUsuario")
            .RequireControlSession(PermissoesDaPlataforma.UsuarioOrganizacaoGerenciar)
            .WithBodyLimit(SmallBody)
            .Produces(StatusCodes.Status204NoContent)
            .Produces<ControlRecusaResponse>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces<ControlRecusaResponse>(StatusCodes.Status409Conflict);

        app.MapPost("/control/api/organizacoes/{id:guid}/perfis/modelos", async (Guid id, AplicarModeloRequest body, HttpContext http, UsuariosDasOrganizacoes usuarios, CancellationToken cancellationToken) =>
            {
                var r = await usuarios.AplicarModeloAsync(Ator(http), id, body.Chave, body.Motivo, cancellationToken);
                return r.Status switch
                {
                    StatusDaAcao.Feito => Results.Json(new ModeloAplicadoResponse(r.Valor), statusCode: StatusCodes.Status201Created),
                    StatusDaAcao.JaEstava => Results.Ok(new ModeloAplicadoResponse(r.Valor)),
                    _ => Resposta(r),
                };
            })
            .WithName("controlAplicarModeloDePerfil")
            .RequireControlSession(PermissoesDaPlataforma.UsuarioOrganizacaoGerenciar)
            .WithBodyLimit(SmallBody)
            .Produces<ModeloAplicadoResponse>(StatusCodes.Status201Created)
            .Produces<ModeloAplicadoResponse>()
            .Produces<ControlRecusaResponse>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces<ControlRecusaResponse>(StatusCodes.Status409Conflict);

        app.MapPost("/control/api/organizacoes/{id:guid}/usuarios/{contaId:guid}/perfis/{perfilId:guid}/atribuir", async (Guid id, Guid contaId, Guid perfilId, MotivoRequest body, HttpContext http, UsuariosDasOrganizacoes usuarios, CancellationToken cancellationToken) =>
                Resposta(await usuarios.AtribuirPerfilAsync(Ator(http), id, contaId, perfilId, true, body.Motivo, cancellationToken)))
            .WithName("controlAtribuirPerfilAoUsuario")
            .RequireControlSession(PermissoesDaPlataforma.UsuarioOrganizacaoGerenciar)
            .WithBodyLimit(SmallBody)
            .Produces(StatusCodes.Status204NoContent)
            .Produces<ControlRecusaResponse>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces<ControlRecusaResponse>(StatusCodes.Status409Conflict);

        app.MapPost("/control/api/organizacoes/{id:guid}/usuarios/{contaId:guid}/perfis/{perfilId:guid}/remover", async (Guid id, Guid contaId, Guid perfilId, MotivoRequest body, HttpContext http, UsuariosDasOrganizacoes usuarios, CancellationToken cancellationToken) =>
                Resposta(await usuarios.AtribuirPerfilAsync(Ator(http), id, contaId, perfilId, false, body.Motivo, cancellationToken)))
            .WithName("controlRemoverPerfilDoUsuario")
            .RequireControlSession(PermissoesDaPlataforma.UsuarioOrganizacaoGerenciar)
            .WithBodyLimit(SmallBody)
            .Produces(StatusCodes.Status204NoContent)
            .Produces<ControlRecusaResponse>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces<ControlRecusaResponse>(StatusCodes.Status409Conflict);
    }

    private static AtorDaPlataforma Ator(HttpContext http) => new(http.Administrador()!.AdministradorId, http.Connection.RemoteIpAddress?.ToString());

    private static UsuarioDaOrganizacaoResponse Resumir(UsuarioDaOrganizacao u) =>
        new(u.Id, u.Nome, u.Email, u.Usuario, u.Dono, u.Ativo, u.DeveTrocarSenha, u.CredencialExpiraEm, u.UltimoAcesso,
            [.. u.Perfis.Select(p => new PerfilDoUsuarioResponse(p.Id, p.Nome))], [.. u.Unidades.Select(x => new UnidadeDoUsuarioResponse(x.Id, x.Nome))]);

    private static IResult Resposta<T>(ResultadoDaAcao<T> r) =>
        r.Status switch
        {
            StatusDaAcao.Feito or StatusDaAcao.JaEstava => Results.NoContent(),
            StatusDaAcao.Invalida => Results.BadRequest(new ControlRecusaResponse("invalido")),
            StatusDaAcao.NaoEncontrada => Results.NotFound(),
            StatusDaAcao.Recusada => Results.Json(new ControlRecusaResponse(r.Codigo ?? "recusada"), statusCode: StatusCodes.Status409Conflict),
            _ => throw new InvalidOperationException($"Unmapped status {r.Status}."),
        };
}
