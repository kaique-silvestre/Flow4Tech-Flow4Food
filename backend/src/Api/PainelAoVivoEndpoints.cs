using Flow4Tech.Comandas.Application;
using Flow4Tech.Identidade.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Relatorios.Application;
using Microsoft.AspNetCore.Http.Features;

namespace Flow4Tech.Api;

/// <summary>The live panel (F4-0237): the house right now, read only, from the read model. A section is present only for who holds the permission of what it shows; cost fields only with <c>relatorio:ver-custos</c>.</summary>
internal static class PainelAoVivoEndpoints
{
    public static void MapPainelAoVivo(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        // The unit is the session's; <c>consolidado=true</c> sums every unit and needs painel-ao-vivo:ver-consolidado (403 {codigo:"negado"} without it).
        app.MapGet("/relatorios/ao-vivo", async (bool? consolidado, RequestContextAccessor request, GestaoDoPainelAoVivo gestao, CancellationToken cancellationToken) =>
            {
                if (await gestao.VarianteAsync(request, consolidado == true, cancellationToken) is not { } variante)
                {
                    return Results.Json(new RelatorioErro("negado"), statusCode: StatusCodes.Status403Forbidden);
                }

                return Results.Ok(await gestao.LerAsync(request, variante, cancellationToken));
            })
            .WithName("getPainelAoVivo")
            .RequireSession()
            .RequirePermission(PainelAoVivoPermissions.Ver)
            .Produces<PainelAoVivo>()
            .Produces<RelatorioErro>(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status401Unauthorized);

        // SSE event "painel": the whole panel on opening and whenever it changes, with a heartbeat comment otherwise. Many screens share one computed panel (no read per client) and each poll is one short unit of
        // work, so the stream pins no connection. Same timings and revalidation of the session and the permission as the other streams.
        app.MapGet("/relatorios/ao-vivo/fluxo", async (bool? consolidado, HttpContext http, RequestContextAccessor request, GestaoDoPainelAoVivo gestao, FluxoOptions options, ISessionSource sessions, IPermissaoDeRelatorios permissoes, CancellationToken cancellationToken) =>
            {
                if (await gestao.VarianteAsync(request, consolidado == true, cancellationToken) is not { } variante)
                {
                    return Results.Json(new RelatorioErro("negado"), statusCode: StatusCodes.Status403Forbidden);
                }

                http.Response.ContentType = Sse.ContentType;
                http.Response.Headers.CacheControl = "no-cache";
                http.Response.Headers["X-Accel-Buffering"] = "no";
                http.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();

                using var limite = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                limite.CancelAfter(options.DuracaoMaxima);
                try
                {
                    string? enviado = null;
                    var ultimaEscrita = DateTimeOffset.UtcNow;
                    var ultimaChecagem = ultimaEscrita;
                    while (true)
                    {
                        if (DateTimeOffset.UtcNow - ultimaChecagem >= options.Revalidacao)
                        {
                            if (await sessions.ReadAsync(http, limite.Token) is not { } atual
                                || atual.SessionId != request.SessionId
                                || atual.ActiveUnitId != request.Organization.UnitId
                                || !await permissoes.PodeAsync(request, PainelAoVivoPermissions.Ver, limite.Token)
                                || await gestao.VarianteAsync(request, consolidado == true, limite.Token) is not { } nova)
                            {
                                break;
                            }

                            variante = nova;
                            ultimaChecagem = DateTimeOffset.UtcNow;
                        }

                        var painel = await gestao.LerAsync(request, variante, limite.Token);
                        // Change detection ignores GeradoEm (it moves on every recompute); only a change in the figures is sent as an event.
                        var corpo = Sse.Evento("painel", painel with { GeradoEm = default });
                        if (corpo != enviado || DateTimeOffset.UtcNow - ultimaEscrita >= options.Batimento)
                        {
                            await http.Response.WriteAsync(corpo != enviado ? Sse.Evento("painel", painel) : Sse.Comentario("batimento"), limite.Token);
                            await http.Response.Body.FlushAsync(limite.Token);
                            enviado = corpo;
                            ultimaEscrita = DateTimeOffset.UtcNow;
                        }

                        await Task.Delay(options.Intervalo, limite.Token);
                    }
                }
                catch (OperationCanceledException)
                {
                    // The client left or the stream reached its maximum life: an ordinary end, the client reconnects.
                }

                return Results.Empty;
            })
            .WithName("streamPainelAoVivo")
            .RequireSession()
            .RequirePermission(PainelAoVivoPermissions.Ver)
            .Produces<string>(StatusCodes.Status200OK, Sse.ContentType)
            .Produces<RelatorioErro>(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status401Unauthorized);
    }
}
