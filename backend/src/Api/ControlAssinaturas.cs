using Flow4Tech.Kernel.Plataforma;
using Flow4Tech.Plataforma.Application;
using Flow4Tech.Plataforma.Domain;

namespace Flow4Tech.Api;

internal sealed record AssinaturaAgendamentoResponse(Guid Id, string Para, string? Modo, DateTimeOffset Quando, string Motivo, string Origem, DateTimeOffset CriadoEm);

internal sealed record AssinaturaEventoResponse(DateTimeOffset Em, string Por, string Acao, string? De, string? Para, string? Motivo);

internal sealed record AssinaturaLimitesResponse(int? ProrrogarTesteDias, int? CortesiaDias, int? ExcecaoDias);

/// <summary>The subscription of one organization for the Assinatura tab: the state, the dates, what the state allows, where it can go, the schedule, the history and what THIS administrator may do on their own.</summary>
internal sealed record AssinaturaResponse(
    Guid OrganizacaoId,
    string Nome,
    string Estado,
    string? Modo,
    DateTimeOffset? Desde,
    string? Motivo,
    DateTimeOffset? TesteFim,
    DateTimeOffset? PeriodoPagoAte,
    int ToleranciaDias,
    DateTimeOffset? ExcecaoAte,
    DateTimeOffset? LeituraAte,
    string Acesso,
    bool EmAtraso,
    DateTimeOffset? FimDaTolerancia,
    bool TravaDeEmergencia,
    IReadOnlyList<string> Alcancaveis,
    IReadOnlyList<AssinaturaAgendamentoResponse> Agendamentos,
    IReadOnlyList<AssinaturaEventoResponse> Historico,
    AssinaturaLimitesResponse Limites,
    bool PodeLiberarBloqueada,
    DateTimeOffset Agora);

internal sealed record IniciarTesteRequest(int? Dias, DateTimeOffset? Ate, string? Motivo);

internal sealed record AssinaturaDiasRequest(int? Dias, string? Motivo);

internal sealed record AssinaturaExcecaoRequest(DateTimeOffset? Ate, string? Motivo);

internal sealed record AssinaturaSuspenderRequest(string? Modo, string? Motivo);

internal sealed record AssinaturaReativarRequest(string? Para, string? Modo, string? Motivo);

internal sealed record AssinaturaAgendarRequest(string? Para, string? Modo, DateTimeOffset? Quando, string? Motivo);

internal sealed record AssinaturaEncerrarRequest(string? Motivo, string? Confirmacao);

/// <summary>
/// The cycle of the subscription in the Control Tower (F4-0286): <c>/control/api/organizacoes/{id}/assinatura...</c>. Each act has its own permission (the [L] limits and "only the super admin releases a blocked
/// organization" are decided inside, on the server). The scope of the administrator is applied by the service: outside it the answer is the same 404 as for an organization that does not exist.
/// </summary>
internal static class ControlAssinaturas
{
    private const long SmallBody = 4096;
    private const string Base = "/control/api/organizacoes/{id:guid}/assinatura";

    public static void MapControlAssinaturas(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet(Base, async (Guid id, HttpContext http, AssinaturasDaPlataforma assinaturas, CancellationToken cancellationToken) =>
            {
                http.Response.Headers.CacheControl = "no-store";
                return Resposta(await assinaturas.LerAsync(http.Administrador()!.AdministradorId, id, cancellationToken));
            })
            .WithName("controlObterAssinatura")
            .RequireControlSession(PermissoesDaPlataforma.AssinaturaVer)
            .Produces<AssinaturaResponse>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        Acao(app, "/iniciar-teste", "controlIniciarTeste", PermissoesDaPlataforma.AssinaturaIniciarTeste, (IniciarTesteRequest b, Guid id, HttpContext http, AssinaturasDaPlataforma s, CancellationToken ct) =>
            s.IniciarTesteAsync(Ator(http), id, b.Dias, b.Ate, b.Motivo, ct));
        Acao(app, "/prorrogar-teste", "controlProrrogarTeste", PermissoesDaPlataforma.AssinaturaProrrogarTeste, (AssinaturaDiasRequest b, Guid id, HttpContext http, AssinaturasDaPlataforma s, CancellationToken ct) =>
            s.ProrrogarTesteAsync(Ator(http), id, b.Dias ?? 0, b.Motivo, ct));
        Acao(app, "/converter", "controlConverterAssinatura", PermissoesDaPlataforma.AssinaturaConverter, (MotivoRequest b, Guid id, HttpContext http, AssinaturasDaPlataforma s, CancellationToken ct) =>
            s.ConverterAsync(Ator(http), id, b.Motivo, ct));
        Acao(app, "/cortesia", "controlConcederCortesia", PermissoesDaPlataforma.AssinaturaConcederCortesia, (AssinaturaDiasRequest b, Guid id, HttpContext http, AssinaturasDaPlataforma s, CancellationToken ct) =>
            s.ConcederCortesiaAsync(Ator(http), id, b.Dias ?? 0, b.Motivo, ct));
        Acao(app, "/excecao", "controlExcecaoManual", PermissoesDaPlataforma.AssinaturaExcecaoManual, (AssinaturaExcecaoRequest b, Guid id, HttpContext http, AssinaturasDaPlataforma s, CancellationToken ct) =>
            b.Ate is { } ate ? s.ExcecaoManualAsync(Ator(http), id, ate, b.Motivo, ct) : Task.FromResult(new ResultadoDaAcao<FichaDaAssinatura>(StatusDaAcao.Invalida)));
        Acao(app, "/suspender", "controlSuspenderAssinatura", PermissoesDaPlataforma.AssinaturaSuspender, (AssinaturaSuspenderRequest b, Guid id, HttpContext http, AssinaturasDaPlataforma s, CancellationToken ct) =>
            s.SuspenderAsync(Ator(http), id, b.Modo, b.Motivo, ct));
        Acao(app, "/bloquear", "controlBloquearAssinatura", PermissoesDaPlataforma.AssinaturaBloquear, (MotivoRequest b, Guid id, HttpContext http, AssinaturasDaPlataforma s, CancellationToken ct) =>
            s.BloquearAsync(Ator(http), id, b.Motivo, ct));
        Acao(app, "/reativar", "controlReativarAssinatura", PermissoesDaPlataforma.AssinaturaReativar, (AssinaturaReativarRequest b, Guid id, HttpContext http, AssinaturasDaPlataforma s, CancellationToken ct) =>
            s.ReativarAsync(Ator(http), id, b.Para == EstadosDaAssinatura.Suspensa, b.Modo, b.Motivo, ct));
        Acao(app, "/cancelar", "controlCancelarAssinatura", PermissoesDaPlataforma.AssinaturaCancelar, (MotivoRequest b, Guid id, HttpContext http, AssinaturasDaPlataforma s, CancellationToken ct) =>
            s.CancelarAsync(Ator(http), id, b.Motivo, ct));
        Acao(app, "/desfazer-cancelamento", "controlDesfazerCancelamento", PermissoesDaPlataforma.AssinaturaCancelar, (MotivoRequest b, Guid id, HttpContext http, AssinaturasDaPlataforma s, CancellationToken ct) =>
            s.DesfazerCancelamentoAsync(Ator(http), id, b.Motivo, ct));
        Acao(app, "/agendar", "controlAgendarMudanca", PermissoesDaPlataforma.AssinaturaAgendarMudanca, (AssinaturaAgendarRequest b, Guid id, HttpContext http, AssinaturasDaPlataforma s, CancellationToken ct) =>
            b.Quando is { } quando ? s.AgendarAsync(Ator(http), id, b.Para, b.Modo, quando, b.Motivo, ct) : Task.FromResult(new ResultadoDaAcao<FichaDaAssinatura>(StatusDaAcao.Invalida)));
        Acao(app, "/encerrar", "controlEncerrarAssinatura", PermissoesDaPlataforma.OrganizacaoExcluir, (AssinaturaEncerrarRequest b, Guid id, HttpContext http, AssinaturasDaPlataforma s, CancellationToken ct) =>
            s.EncerrarAsync(Ator(http), id, b.Confirmacao, b.Motivo, ct));

        app.MapPost(Base + "/agendamentos/{agendamentoId:guid}/cancelar", async (Guid id, Guid agendamentoId, MotivoRequest body, HttpContext http, AssinaturasDaPlataforma assinaturas, CancellationToken cancellationToken) =>
                Resposta(await assinaturas.CancelarAgendamentoAsync(Ator(http), id, agendamentoId, body.Motivo, cancellationToken)))
            .WithName("controlCancelarAgendamento")
            .RequireControlSession(PermissoesDaPlataforma.AssinaturaAgendarMudanca)
            .WithBodyLimit(SmallBody)
            .Produces<AssinaturaResponse>()
            .Produces<ControlRecusaResponse>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces<ControlRecusaResponse>(StatusCodes.Status409Conflict);
    }

    private static void Acao<TBody>(IEndpointRouteBuilder app, string caminho, string nome, string permissao, Func<TBody, Guid, HttpContext, AssinaturasDaPlataforma, CancellationToken, Task<ResultadoDaAcao<FichaDaAssinatura>>> ato)
    {
        app.MapPost(Base + caminho, async (Guid id, TBody body, HttpContext http, AssinaturasDaPlataforma assinaturas, CancellationToken cancellationToken) =>
                Resposta(await ato(body, id, http, assinaturas, cancellationToken)))
            .WithName(nome)
            .RequireControlSession(permissao)
            .WithBodyLimit(SmallBody)
            .Produces<AssinaturaResponse>()
            .Produces<ControlRecusaResponse>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces<ControlRecusaResponse>(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces<ControlRecusaResponse>(StatusCodes.Status409Conflict);
    }

    private static AtorDaPlataforma Ator(HttpContext http) => new(http.Administrador()!.AdministradorId, http.Connection.RemoteIpAddress?.ToString());

    private static IResult Resposta(ResultadoDaAcao<FichaDaAssinatura> r) =>
        r.Status switch
        {
            StatusDaAcao.Feito or StatusDaAcao.JaEstava => Results.Ok(Mapear(r.Valor!)),
            StatusDaAcao.Invalida => Results.BadRequest(new ControlRecusaResponse(r.Codigo ?? "invalido")),
            StatusDaAcao.NaoEncontrada => Results.NotFound(),
            StatusDaAcao.Recusada when r.Codigo == RecusasDaAssinatura.SoOSuperLibera => Results.Json(new ControlRecusaResponse(r.Codigo), statusCode: StatusCodes.Status403Forbidden),
            StatusDaAcao.Recusada => Results.Json(new ControlRecusaResponse(r.Codigo ?? "recusada", Limite: r.Detalhes?.GetValueOrDefault("limite") as int?), statusCode: StatusCodes.Status409Conflict),
            _ => throw new InvalidOperationException($"Unmapped status {r.Status}."),
        };

    internal static AssinaturaResponse Mapear(FichaDaAssinatura f) =>
        new(
            f.OrganizacaoId,
            f.Nome,
            f.Assinatura.Estado,
            f.Assinatura.Modo,
            f.Assinatura.Desde,
            f.Assinatura.Motivo,
            f.Assinatura.TesteFim,
            f.Assinatura.PeriodoPagoAte,
            f.Assinatura.ToleranciaDias,
            f.Assinatura.ExcecaoAte,
            f.Assinatura.LeituraAte,
            f.Acesso.Palavra(),
            f.EmAtraso,
            f.FimDaTolerancia,
            f.TravaDeEmergencia,
            f.Alcancaveis,
            [.. f.Agendamentos.Select(a => new AssinaturaAgendamentoResponse(a.Id, a.Para, a.Modo, a.Quando, a.Motivo, a.Origem, a.CriadoEm))],
            [.. f.Historico.Select(e => new AssinaturaEventoResponse(e.Em, e.Por, e.Acao, e.De, e.Para, e.Motivo))],
            new AssinaturaLimitesResponse(f.Limites.ProrrogarTesteDias, f.Limites.CortesiaDias, f.Limites.ExcecaoDias),
            f.PodeLiberarBloqueada,
            f.Agora);
}
