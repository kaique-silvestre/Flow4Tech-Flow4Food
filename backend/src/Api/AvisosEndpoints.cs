using System.Text.Json.Serialization;
using Flow4Tech.Comandas.Application;
using Flow4Tech.Identidade.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Authorization;
using Flow4Tech.Notificacoes.Application;
using Flow4Tech.Notificacoes.Domain;
using Flow4Tech.Permissoes.Application;
using Flow4Tech.Plataforma.Application;
using Microsoft.AspNetCore.Http.Features;

namespace Flow4Tech.Api;

/// <summary>A notice of the caller. <c>Natureza</c>: acao (stays open until resolved) or aviso. <c>Gravidade</c>: info, atencao or critico.</summary>
internal sealed record AvisoDto(Guid Id, string Tipo, string Area, string Gravidade, string Natureza, string Titulo, string Texto, string? Link, DateTimeOffset CriadoEm, bool Lida, bool Resolvida);

/// <summary><c>Acoes</c>: open Actions; <c>Avisos</c>: unread Notices. This is the number on the bell.</summary>
internal sealed record ContadoresDeAvisosDto(int Acoes, int Avisos);

internal sealed record ListaDeAvisosDto(ContadoresDeAvisosDto Contadores, List<AvisoDto> Itens);

/// <summary><c>Ids</c> omitted or null marks every unread notice of the caller; ids of notices of other people change nothing.</summary>
internal sealed record MarcarAvisosLidosRequest(List<Guid>? Ids = null);

internal sealed record AvisosMarcadosDto(int Marcados);

internal sealed record AjusteDeDestinatarioDto([property: JsonRequired] Guid PerfilId, [property: JsonRequired] bool Recebe);

internal sealed record TipoDeAvisoDto(string Chave, string Area, string Gravidade, bool Obrigatorio, List<AjusteDeDestinatarioDto> Ajustes);

internal sealed record DestinatariosDeAvisosDto(List<TipoDeAvisoDto> Tipos);

/// <summary>The profiles that receive (<c>Recebe</c> true) or do not receive the kind. A profile not listed keeps the default (whoever may act receives the Action). Replaces the previous adjustments of the kind.</summary>
internal sealed record DefinirDestinatariosDeAvisoRequest([property: JsonRequired] string Tipo, [property: JsonRequired] List<AjusteDeDestinatarioDto> Perfis);

internal sealed record AvisosErro(string Codigo);

/// <summary>Adapts the one authorization engine to the center: who of the unit may do the permission that settles the notice. Owners and people of the unit only; an inactive account never.</summary>
internal sealed class CandidatosAoAvisoDaOrganizacao(IUsuariosDaOrganizacao usuarios, IPerfisDoUsuario perfis, IAuthorizationEngine engine) : ICandidatosAoAviso
{
    public async Task<IReadOnlyList<CandidatoAoAviso>> ListarAsync(OrganizationContext organization, Guid? unidadeId, string permissaoParaAgir, Guid? somente, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        var lista = new List<CandidatoAoAviso>();
        foreach (var u in await usuarios.ListarAsync(organization.OrganizationId, cancellationToken))
        {
            if (!u.Ativo || (somente is { } pessoa && u.Id != pessoa) || (unidadeId is { } unidade && !u.Dono && !u.Unidades.Any(x => x.Id == unidade)))
            {
                continue;
            }

            var chaves = await perfis.ListarAsync(organization, u.Id, cancellationToken);
            var decisao = await engine.DecidirAsync(new Subject(u.Id, chaves), permissaoParaAgir, new Scope(organization.OrganizationId, unidadeId), new DecisionContext(new Money(0, "BRL")), cancellationToken);
            lista.Add(new CandidatoAoAviso(u.Id, decisao.IsAllowed, [.. u.Perfis.Select(p => p.Id)]));
        }

        return lista;
    }
}

/// <summary>The e-mail channel of the center through the same sender of the account flows. An account without a usable address, or a provider that fails, simply gets no e-mail (the bell still has the notice).</summary>
internal sealed class EmailDeAvisoPorEmail(IContaStore contas, IEnviadorDeEmail email) : IEmailDeAviso
{
    public async Task<bool> EnviarAsync(OrganizationContext organization, Guid usuarioId, string assunto, string texto, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        if (await contas.ObterAsync(organization.OrganizationId, usuarioId, cancellationToken) is not { Ativa: true, Email: { Length: > 0 } endereco })
        {
            return false;
        }

        try
        {
            await email.EnviarAsync(new MensagemDeEmail(endereco, assunto, texto), cancellationToken);
            return true;
        }
        catch (FalhaNoEnvioDeEmailException)
        {
            return false;
        }
    }
}

internal static class AvisosEndpoints
{
    private const long Body = 32 * 1024;

    public static void MapAvisos(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet("/avisos", async (string? aba, RequestContextAccessor request, CentralDeAvisos central, CancellationToken cancellationToken) =>
            {
                var r = await central.ListarAsync(request, aba, cancellationToken);
                return Results.Ok(new ListaDeAvisosDto(new ContadoresDeAvisosDto(r.Contadores.Acoes, r.Contadores.Avisos), [.. r.Itens.Select(Dto)]));
            })
            .WithName("listAvisos")
            .RequireSession()
            .RequirePermission(NotificacoesPermissions.VerProprios)
            .Produces<ListaDeAvisosDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapPost("/avisos/lidos", async (MarcarAvisosLidosRequest body, RequestContextAccessor request, CentralDeAvisos central, CancellationToken cancellationToken) =>
                Results.Ok(new AvisosMarcadosDto(await central.MarcarLidosAsync(request, body.Ids, cancellationToken))))
            .WithName("marcarAvisosComoLidos")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(NotificacoesPermissions.VerProprios)
            .Produces<AvisosMarcadosDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        // SSE: event `avisos` with the counters on open and whenever they change; read only. The stream ends after FluxoOptions.DuracaoMaxima and the client reconnects (the session is checked again).
        app.MapGet("/avisos/fluxo", async (HttpContext http, RequestContextAccessor request, CentralDeAvisos central, FluxoOptions options, ISessionSource sessions, CancellationToken cancellationToken) =>
            {
                http.Response.ContentType = Sse.ContentType;
                http.Response.Headers.CacheControl = "no-cache";
                http.Response.Headers["X-Accel-Buffering"] = "no";
                http.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();
                using var limite = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                limite.CancelAfter(options.DuracaoMaxima);
                try
                {
                    var atual = await central.ContarAsync(request, limite.Token);
                    await Escrever(http, Sse.Comentario("aberto") + Sse.Evento("avisos", new ContadoresDeAvisosDto(atual.Acoes, atual.Avisos)), limite.Token);
                    var ultimaEscrita = DateTimeOffset.UtcNow;
                    var ultimaChecagem = ultimaEscrita;
                    while (true)
                    {
                        await Task.Delay(options.Intervalo, limite.Token);
                        if (DateTimeOffset.UtcNow - ultimaChecagem >= options.Revalidacao)
                        {
                            if (await sessions.ReadAsync(http, limite.Token) is not { } s || s.SessionId != request.SessionId || s.ActiveUnitId != request.Organization.UnitId)
                            {
                                break;
                            }

                            ultimaChecagem = DateTimeOffset.UtcNow;
                        }

                        var novo = await central.ContarAsync(request, limite.Token);
                        if (novo != atual)
                        {
                            atual = novo;
                            await Escrever(http, Sse.Evento("avisos", new ContadoresDeAvisosDto(novo.Acoes, novo.Avisos)), limite.Token);
                            ultimaEscrita = DateTimeOffset.UtcNow;
                        }
                        else if (DateTimeOffset.UtcNow - ultimaEscrita >= options.Batimento)
                        {
                            await Escrever(http, Sse.Comentario("batimento"), limite.Token);
                            ultimaEscrita = DateTimeOffset.UtcNow;
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    // The client left or the stream reached its maximum life: an ordinary end, the client reconnects.
                }

                return Results.Empty;
            })
            .WithName("streamAvisos")
            .RequireSession()
            .RequirePermission(NotificacoesPermissions.VerProprios)
            .Produces<string>(StatusCodes.Status200OK, Sse.ContentType)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapGet("/avisos/destinatarios", async (RequestContextAccessor request, CentralDeAvisos central, CancellationToken cancellationToken) =>
                Results.Ok(DtoDosTipos(await central.DestinatariosAsync(request, cancellationToken))))
            .WithName("listDestinatariosDeAvisos")
            .RequireSession()
            .RequirePermission(NotificacoesPermissions.DestinatariosDefinir, sensitive: true)
            .Produces<DestinatariosDeAvisosDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapPut("/avisos/destinatarios", async (DefinirDestinatariosDeAvisoRequest body, RequestContextAccessor request, CentralDeAvisos central, CancellationToken cancellationToken) =>
            {
                var r = await central.DefinirDestinatariosAsync(request, body.Tipo, [.. body.Perfis.Select(p => new AjusteDeDestinatario(p.PerfilId, p.Recebe))], cancellationToken);
                return r.Resultado switch
                {
                    ResultadoDosAvisos.Ok => Results.Ok(DtoDosTipos(r)),
                    ResultadoDosAvisos.Obrigatorio => Results.Json(new AvisosErro("obrigatorio"), statusCode: StatusCodes.Status409Conflict),
                    ResultadoDosAvisos.PerfilInexistente => Results.Json(new AvisosErro("perfil-inexistente"), statusCode: StatusCodes.Status400BadRequest),
                    _ => Results.Json(new AvisosErro("invalido"), statusCode: StatusCodes.Status400BadRequest),
                };
            })
            .WithName("definirDestinatariosDeAviso")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(NotificacoesPermissions.DestinatariosDefinir, sensitive: true)
            .Produces<DestinatariosDeAvisosDto>()
            .Produces<AvisosErro>(StatusCodes.Status400BadRequest)
            .Produces<AvisosErro>(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);
    }

    private static AvisoDto Dto(Aviso a) => new(a.Id, a.Tipo, a.Area, a.Gravidade, a.Natureza, a.Titulo, a.Texto, a.Link, a.CriadoEm, a.LidaEm is not null, a.ResolvidaEm is not null);

    private static DestinatariosDeAvisosDto DtoDosTipos(RespostaDosAvisos r) =>
        new([.. r.Tipos!.Select(t => new TipoDeAvisoDto(t.Chave, t.Area, t.Gravidade, t.Obrigatorio, [.. t.Ajustes.Select(a => new AjusteDeDestinatarioDto(a.PerfilId, a.Recebe))]))]);

    private static async Task Escrever(HttpContext http, string texto, CancellationToken cancellationToken)
    {
        await http.Response.WriteAsync(texto, cancellationToken);
        await http.Response.Body.FlushAsync(cancellationToken);
    }
}
