using Flow4Tech.Assistente.Application;
using Flow4Tech.Assistente.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Plataforma;
using Microsoft.AspNetCore.Http.Features;

namespace Flow4Tech.Api;

/// <summary><c>Pronto</c>: a question would be answered. False: there is no AI for the active unit yet.</summary>
internal sealed record SituacaoDoAssistenteDto(bool Pronto);

internal sealed record ConversaDoAssistenteDto(Guid Id, string Titulo, DateTimeOffset UsadaEm);

/// <summary>A screen the person may open, to offer with a button. <c>Caminho</c>: always one of the app's own registered addresses.</summary>
internal sealed record TelaDoAssistenteDto(string Nome, string Caminho);

/// <summary><c>Estado</c>: <c>andamento</c>, <c>completa</c>, <c>interrompida</c> or <c>falhou</c> (then <c>Falha</c> has the code). <c>Resposta</c> is plain text.</summary>
internal sealed record TrocaDoAssistenteDto(Guid Id, string Pergunta, string Resposta, List<TelaDoAssistenteDto> Telas, List<PropostaDoAssistenteDto> Propostas, string Estado, string? Falha);

internal sealed record ConversaCompletaDoAssistenteDto(Guid Id, string Titulo, List<TrocaDoAssistenteDto> Trocas);

internal sealed record PerguntaAoAssistenteRequest(string? Texto);

/// <summary>
/// Talking to the assistant (F4-0373). The conversations are the caller's own, in the active unit; anybody else's answers 404, the owner included. A question is answered as Server-Sent Events: <c>inicio</c>
/// (<c>conversaId</c>, <c>trocaId</c>), then <c>texto</c> (<c>texto</c>) and <c>tela</c> (<c>nome</c>, <c>caminho</c>) and <c>proposta</c> (<see cref="PropostaDoAssistenteDto"/>) as they come, and <c>fim</c> (<c>estado</c>, <c>falha</c>). Closing the connection stops the answer.
/// </summary>
internal static class ConversasDoAssistenteEndpoints
{
    /// <summary>The longest question in the widest encoding, with room for the JSON around it.</summary>
    private const long Body = 16 * 1024;

    public static void MapConversasDoAssistente(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet("/assistente/situacao", async (RequestContextAccessor request, ConversasDoAssistente conversas, CancellationToken cancellationToken) =>
                Results.Ok(new SituacaoDoAssistenteDto(await conversas.ProntoAsync(request, cancellationToken))))
            .WithName("getSituacaoDoAssistente")
            .DaPropriaPessoa()
            .Produces<SituacaoDoAssistenteDto>();

        app.MapGet("/assistente/conversas", async (RequestContextAccessor request, ConversasDoAssistente conversas, CancellationToken cancellationToken) =>
                Results.Ok((await conversas.ListarAsync(request, cancellationToken)).Select(c => new ConversaDoAssistenteDto(c.Id, c.Titulo, c.UsadaEm)).ToList()))
            .WithName("listConversasDoAssistente")
            .DaPropriaPessoa()
            .Produces<List<ConversaDoAssistenteDto>>();

        app.MapGet("/assistente/conversas/{conversaId:guid}", async (Guid conversaId, RequestContextAccessor request, ConversasDoAssistente conversas, CancellationToken cancellationToken) =>
                await conversas.LerAsync(request, conversaId, cancellationToken) is { } lida
                    ? Results.Ok(new ConversaCompletaDoAssistenteDto(
                        lida.Conversa.Id,
                        lida.Conversa.Titulo,
                        [.. lida.Trocas.Select(t => new TrocaDoAssistenteDto(t.Troca.Id, t.Troca.Pergunta, t.Troca.Resposta, [.. t.Telas.Select(Dto)], [.. t.Propostas.Select(PropostaDoAssistenteDto.De)], Nome(t.Troca.Estado), t.Troca.Falha))]))
                    : Results.NotFound())
            .WithName("getConversaDoAssistente")
            .DaPropriaPessoa()
            .Produces<ConversaCompletaDoAssistenteDto>()
            .Produces(StatusCodes.Status404NotFound);

        app.MapDelete("/assistente/conversas/{conversaId:guid}", async (Guid conversaId, RequestContextAccessor request, ConversasDoAssistente conversas, CancellationToken cancellationToken) =>
                await conversas.ApagarAsync(request, conversaId, cancellationToken) ? Results.NoContent() : Results.NotFound())
            .WithName("apagarConversaDoAssistente")
            .DaPropriaPessoa()
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status404NotFound);

        app.MapPost("/assistente/conversas", (PerguntaAoAssistenteRequest body, HttpContext http, RequestContextAccessor request, ConversasDoAssistente conversas, CancellationToken cancellationToken) =>
                ResponderAsync(http, request, conversas, null, body.Texto, cancellationToken))
            .WithName("iniciarConversaDoAssistente")
            .WithBodyLimit(Body)
            .DaPropriaPessoa()
            .Produces<string>(StatusCodes.Status200OK, Sse.ContentType)
            .Produces<AssistenteErro>(StatusCodes.Status400BadRequest)
            .Produces<AssistenteErro>(StatusCodes.Status409Conflict);

        app.MapPost("/assistente/conversas/{conversaId:guid}/perguntas", (Guid conversaId, PerguntaAoAssistenteRequest body, HttpContext http, RequestContextAccessor request, ConversasDoAssistente conversas, CancellationToken cancellationToken) =>
                ResponderAsync(http, request, conversas, conversaId, body.Texto, cancellationToken))
            .WithName("continuarConversaDoAssistente")
            .WithBodyLimit(Body)
            .DaPropriaPessoa()
            .Produces<string>(StatusCodes.Status200OK, Sse.ContentType)
            .Produces<AssistenteErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status404NotFound)
            .Produces<AssistenteErro>(StatusCodes.Status409Conflict);
    }

    private static RouteHandlerBuilder DaPropriaPessoa(this RouteHandlerBuilder rota) => rota
        .RequireSession()
        .DenyDuringImpersonation()
        .RequirePermission(AssistentePermissions.Usar)
        .Produces(StatusCodes.Status401Unauthorized)
        .Produces(StatusCodes.Status403Forbidden);

    private static async Task<IResult> ResponderAsync(HttpContext http, RequestContextAccessor request, ConversasDoAssistente conversas, Guid? conversaId, string? texto, CancellationToken cancellationToken)
    {
        var pergunta = await conversas.PerguntarAsync(request, conversaId, texto, cancellationToken);
        if (pergunta.Eventos is null)
        {
            return pergunta.Resultado switch
            {
                ResultadoDaPergunta.NaoEncontrada => Results.NotFound(),
                ResultadoDaPergunta.Limitada => Results.Json(new AssistenteErro(pergunta.Limite!), statusCode: StatusCodes.Status409Conflict),
                ResultadoDaPergunta.SemChave => Results.Json(new AssistenteErro("sem-chave"), statusCode: StatusCodes.Status409Conflict),
                _ => Results.Json(new AssistenteErro("invalido"), statusCode: StatusCodes.Status400BadRequest),
            };
        }

        http.Response.ContentType = Sse.ContentType;
        http.Response.Headers.CacheControl = "no-cache";
        http.Response.Headers["X-Accel-Buffering"] = "no";
        http.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();
        try
        {
            await foreach (var evento in pergunta.Eventos.WithCancellation(cancellationToken))
            {
                await http.Response.WriteAsync(
                    evento switch
                    {
                        RespostaIniciada i => Sse.Evento("inicio", new { i.ConversaId, i.TrocaId }),
                        TextoDaResposta t => Sse.Evento("texto", new { t.Texto }),
                        TelaDaResposta t => Sse.Evento("tela", Dto(t.Tela)),
                        PropostaDaResposta p => Sse.Evento("proposta", PropostaDoAssistenteDto.De(p.Proposta)),
                        RespostaEncerrada f => Sse.Evento("fim", new { Estado = Nome(f.Estado), f.Falha }),
                        _ => Sse.Comentario("pensando"),
                    },
                    cancellationToken);
                await http.Response.Body.FlushAsync(cancellationToken);
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException && cancellationToken.IsCancellationRequested)
        {
            // The person stopped or left: the answer is already kept as interrupted.
        }

        return Results.Empty;
    }

    private static TelaDoAssistenteDto Dto(TelaDoSistema tela) => new(tela.Nome, tela.Caminho);

    private static string Nome(EstadoDaTroca estado) => estado switch
    {
        EstadoDaTroca.Andamento => "andamento",
        EstadoDaTroca.Completa => "completa",
        EstadoDaTroca.Interrompida => "interrompida",
        _ => "falhou",
    };
}

/// <summary>The registered screens this person may open now: the same permissions and areas the menu of the app goes by, decided by the engine.</summary>
internal sealed class TelasDaPessoa(ConhecimentoDoSistema conhecimento, IPermissaoDoAssistente permissoes, IFuncionalidades funcionalidades) : ITelasDaPessoa
{
    public async Task<IReadOnlyList<TelaDoSistema>> ListarAsync(IRequestContext request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var organizacao = request.Organization;
        var ligadas = await funcionalidades.LigadasAsync(organizacao.OrganizationId, organizacao.UnitId == Guid.Empty ? null : organizacao.UnitId, cancellationToken);
        var decididas = new Dictionary<string, bool>(StringComparer.Ordinal);
        var abertas = new List<TelaDoSistema>();
        foreach (var tela in conhecimento.Telas.Where(t => t.Area is null || ligadas.Contains(t.Area)))
        {
            foreach (var abertura in tela.Aberturas.Where(a => a.Area is null || ligadas.Contains(a.Area)))
            {
                if (!decididas.TryGetValue(abertura.Permissao, out var pode))
                {
                    decididas[abertura.Permissao] = pode = await permissoes.PodeAsync(request, abertura.Permissao, cancellationToken);
                }

                if (pode)
                {
                    abertas.Add(tela);
                    break;
                }
            }
        }

        return abertas;
    }
}
