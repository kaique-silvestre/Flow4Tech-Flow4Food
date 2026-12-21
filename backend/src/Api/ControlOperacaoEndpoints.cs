using Flow4Tech.Plataforma.Application;
using Flow4Tech.Plataforma.Domain;

namespace Flow4Tech.Api;

internal sealed record OperacaoFilaResponse(Guid OrganizacaoId, string Nome, int Pendentes, int Falhas, DateTimeOffset? MaisAntigaEm);

internal sealed record OperacaoRotinaResponse(string Chave, string Nome, string Situacao, string Detalhe);

internal sealed record OperacaoViolacaoResponse(Guid OrganizacaoId, string Nome, long Sequencia, string? Tipo, DateTimeOffset VerificadoEm);

internal sealed record OperacaoAuditoriaResponse(string Situacao, int Verificadas, int SemVerificacao, DateTimeOffset? VerificadaMaisAntigaEm, IReadOnlyList<OperacaoViolacaoResponse> Violacoes);

internal sealed record OperacaoChaveResponse(bool Desligada, string? Motivo, DateTimeOffset? Em, string? Por);

internal sealed record OperacaoPainelResponse(
    int Pendentes,
    int Falhas,
    DateTimeOffset? MaisAntigaEm,
    string SituacaoDaFila,
    IReadOnlyList<OperacaoFilaResponse> Filas,
    IReadOnlyList<OperacaoRotinaResponse> Rotinas,
    OperacaoAuditoriaResponse Auditoria,
    OperacaoChaveResponse Impersonacao);

/// <summary><c>Confirmacao</c> must be the word CONFIRMAR and <c>Motivo</c> 5 to 500 characters, in every emergency button.</summary>
internal sealed record EmergenciaRequest(string? Motivo, string? Confirmacao);

internal sealed record EmergenciaImpersonacaoRequest(bool Desligada, string? Motivo, string? Confirmacao);

internal sealed record EmergenciaResponse(int Organizacoes, int Sessoes, int Falhas, IReadOnlyList<string>? Roteiro);

/// <summary>The Operation panel and the emergency buttons of the Control Tower (F4-0281). The panel needs <c>operacao:ver_filas_e_jobs</c>; every button needs <c>seguranca:emergencia</c> (only the super admin has it).</summary>
internal static class ControlOperacaoEndpoints
{
    private const long SmallBody = 4096;

    public static void MapControlOperacao(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet("/control/api/operacao/painel", async (HttpContext http, PainelDeOperacao painel, CancellationToken cancellationToken) =>
            {
                var p = await painel.LerAsync(http.Administrador()!.AdministradorId, cancellationToken);
                http.Response.Headers.CacheControl = "no-store";
                return Results.Ok(new OperacaoPainelResponse(
                    p.Pendentes,
                    p.Falhas,
                    p.MaisAntigaEm,
                    p.SituacaoDaFila,
                    [.. p.Filas.Select(f => new OperacaoFilaResponse(f.OrganizacaoId, f.Nome, f.Pendentes, f.Falhas, f.MaisAntigaEm))],
                    [.. p.Rotinas.Select(r => new OperacaoRotinaResponse(r.Chave, r.Nome, r.Situacao, r.Detalhe))],
                    new OperacaoAuditoriaResponse(p.Auditoria.Situacao, p.Auditoria.Verificadas, p.Auditoria.SemVerificacao, p.Auditoria.VerificadaMaisAntigaEm, [.. p.Auditoria.Violacoes.Select(v => new OperacaoViolacaoResponse(v.OrganizacaoId, v.Nome, v.Sequencia, v.Tipo, v.VerificadoEm))]),
                    new OperacaoChaveResponse(p.ImpersonacaoDesligada.Valor, p.ImpersonacaoDesligada.Motivo, p.ImpersonacaoDesligada.Em, p.ImpersonacaoDesligada.PorNome)));
            })
            .WithName("controlOperacaoPainel")
            .RequireControlSession(PermissoesDaPlataforma.OperacaoVerFilasEJobs)
            .Produces<OperacaoPainelResponse>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapPost("/control/api/operacao/emergencia/organizacoes/{id:guid}/revogar-sessoes", async (Guid id, EmergenciaRequest body, HttpContext http, EmergenciaDaPlataforma emergencia, CancellationToken cancellationToken) =>
                Resposta(await emergencia.RevogarOrganizacaoAsync(Ator(http), id, body.Motivo, body.Confirmacao, cancellationToken)))
            .WithName("controlEmergenciaRevogarOrganizacao")
            .RequireControlSession(PermissoesDaPlataforma.SegurancaEmergencia)
            .WithBodyLimit(SmallBody)
            .Produces<EmergenciaResponse>()
            .ProducesEmergencia();

        app.MapPost("/control/api/operacao/emergencia/organizacoes/{id:guid}/contas/{contaId:guid}/revogar-sessoes", async (Guid id, Guid contaId, EmergenciaRequest body, HttpContext http, EmergenciaDaPlataforma emergencia, CancellationToken cancellationToken) =>
                Resposta(await emergencia.RevogarUsuarioAsync(Ator(http), id, contaId, body.Motivo, body.Confirmacao, cancellationToken)))
            .WithName("controlEmergenciaRevogarUsuario")
            .RequireControlSession(PermissoesDaPlataforma.SegurancaEmergencia)
            .WithBodyLimit(SmallBody)
            .Produces<EmergenciaResponse>()
            .ProducesEmergencia();

        app.MapPost("/control/api/operacao/emergencia/revogar-todas", async (EmergenciaRequest body, HttpContext http, EmergenciaDaPlataforma emergencia, CancellationToken cancellationToken) =>
                Resposta(await emergencia.RevogarTodasAsync(Ator(http), body.Motivo, body.Confirmacao, cancellationToken)))
            .WithName("controlEmergenciaRevogarTodas")
            .RequireControlSession(PermissoesDaPlataforma.SegurancaEmergencia)
            .WithBodyLimit(SmallBody)
            .Produces<EmergenciaResponse>()
            .ProducesEmergencia();

        app.MapPost("/control/api/operacao/emergencia/revogar-administradores", async (EmergenciaRequest body, HttpContext http, EmergenciaDaPlataforma emergencia, CancellationToken cancellationToken) =>
                Resposta(await emergencia.RevogarAdministradoresAsync(Ator(http), body.Motivo, body.Confirmacao, cancellationToken)))
            .WithName("controlEmergenciaRevogarAdministradores")
            .RequireControlSession(PermissoesDaPlataforma.SegurancaEmergencia)
            .WithBodyLimit(SmallBody)
            .Produces<EmergenciaResponse>()
            .ProducesEmergencia();

        app.MapPost("/control/api/operacao/emergencia/organizacoes/{id:guid}/suspender", async (Guid id, EmergenciaRequest body, HttpContext http, EmergenciaDaPlataforma emergencia, CancellationToken cancellationToken) =>
                Resposta(await emergencia.SuspenderAgoraAsync(Ator(http), id, body.Motivo, body.Confirmacao, cancellationToken)))
            .WithName("controlEmergenciaSuspenderOrganizacao")
            .RequireControlSession(PermissoesDaPlataforma.SegurancaEmergencia)
            .WithBodyLimit(SmallBody)
            .Produces<EmergenciaResponse>()
            .ProducesEmergencia();

        app.MapPost("/control/api/operacao/emergencia/rotacionar-segredos", async (EmergenciaRequest body, HttpContext http, EmergenciaDaPlataforma emergencia, CancellationToken cancellationToken) =>
                Resposta(await emergencia.RotacionarSegredosAsync(Ator(http), body.Motivo, body.Confirmacao, cancellationToken)))
            .WithName("controlEmergenciaRotacionarSegredos")
            .RequireControlSession(PermissoesDaPlataforma.SegurancaEmergencia)
            .WithBodyLimit(SmallBody)
            .Produces<EmergenciaResponse>()
            .ProducesEmergencia();

        // The global switch is only data here: F4-0288 (impersonation) reads it. Switching it back on is the same button with the other value.
        app.MapPut("/control/api/operacao/emergencia/impersonacao", async (EmergenciaImpersonacaoRequest body, HttpContext http, EmergenciaDaPlataforma emergencia, CancellationToken cancellationToken) =>
            {
                var r = await emergencia.DefinirImpersonacaoDesligadaAsync(Ator(http), body.Desligada, body.Motivo, body.Confirmacao, cancellationToken);
                return r.Status switch
                {
                    StatusDaAcao.Feito or StatusDaAcao.JaEstava => Results.Ok(new OperacaoChaveResponse(r.Valor!.Valor, r.Valor.Motivo, r.Valor.Em, r.Valor.PorNome)),
                    _ => Results.BadRequest(new ControlRecusaResponse("invalido")),
                };
            })
            .WithName("controlEmergenciaImpersonacao")
            .RequireControlSession(PermissoesDaPlataforma.SegurancaEmergencia)
            .WithBodyLimit(SmallBody)
            .Produces<OperacaoChaveResponse>()
            .Produces<ControlRecusaResponse>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);
    }

    private static RouteHandlerBuilder ProducesEmergencia(this RouteHandlerBuilder builder) =>
        builder
            .Produces<ControlRecusaResponse>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

    private static AtorDoControl Ator(HttpContext http)
    {
        var a = http.Administrador()!;
        return new AtorDoControl(a.AdministradorId, a.SessaoId, http.Connection.RemoteIpAddress?.ToString());
    }

    private static IResult Resposta(ResultadoDaAcao<ResultadoDaEmergencia> r)
    {
        return r.Status switch
        {
            StatusDaAcao.Feito or StatusDaAcao.JaEstava => Results.Ok(new EmergenciaResponse(r.Valor!.Organizacoes, r.Valor.Sessoes, r.Valor.Falhas, r.Valor.Roteiro)),
            StatusDaAcao.NaoEncontrada => Results.NotFound(),
            _ => Results.BadRequest(new ControlRecusaResponse(r.Codigo ?? "invalido")),
        };
    }
}
