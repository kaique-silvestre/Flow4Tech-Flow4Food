using Flow4Tech.Identidade.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Relatorios.Application;

namespace Flow4Tech.Api;

/// <summary>The sections the person receives (a key outside the catalog is refused, 400; an empty list shows none) and whether the summary also goes by e-mail.</summary>
internal sealed record DefinirDestinatarioDoResumoRequest([property: System.Text.Json.Serialization.JsonRequired] List<string> Secoes, bool PorEmail);

internal static class ResumoDoDiaEndpoints
{
    public static void MapResumoDoDia(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        // The central: the summary of the unit of the session (the newest, or the day asked) cut to what the reader chose and may see, plus the days that have one.
        app.MapGet("/relatorios/resumo-do-dia", async (DateOnly? dia, RequestContextAccessor request, GestaoDoResumoDoDia gestao, CancellationToken cancellationToken) =>
            {
                var r = await gestao.VerAsync(request, dia, cancellationToken);
                return r.Resultado == ResultadoDoResumo.Ok ? Results.Ok(r.Lido) : Results.Json(new RelatorioErro("nao-encontrado"), statusCode: StatusCodes.Status404NotFound);
            })
            .WithName("getResumoDoDia")
            .RequireSession()
            .RequirePermission(ResumoDoDiaPermissions.Ver)
            .Produces<ResumoDoDiaLido>()
            .Produces<RelatorioErro>(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapGet("/relatorios/resumo-do-dia/destinatarios", async (RequestContextAccessor request, GestaoDoResumoDoDia gestao, CancellationToken cancellationToken) =>
                Results.Ok(await gestao.DestinatariosAsync(request, cancellationToken)))
            .WithName("getDestinatariosDoResumoDoDia")
            .RequireSession()
            .RequirePermission(ResumoDoDiaPermissions.Configurar, sensitive: true)
            .Produces<DestinatariosDoResumo>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapPut("/relatorios/resumo-do-dia/destinatarios/{contaId:guid}", async (Guid contaId, DefinirDestinatarioDoResumoRequest body, RequestContextAccessor request, GestaoDoResumoDoDia gestao, CancellationToken cancellationToken) =>
            {
                var r = await gestao.DefinirAsync(request, contaId, body.Secoes, body.PorEmail, cancellationToken);
                return r.Resultado switch
                {
                    ResultadoDoResumo.Ok => Results.Ok(r.Destinatario),
                    ResultadoDoResumo.NaoEncontrado => Results.Json(new RelatorioErro("nao-encontrado"), statusCode: StatusCodes.Status404NotFound),
                    _ => Results.Json(new RelatorioErro("invalido"), statusCode: StatusCodes.Status400BadRequest),
                };
            })
            .WithName("definirDestinatarioDoResumoDoDia")
            .RequireSession()
            .WithBodyLimit(4096)
            .RequirePermission(ResumoDoDiaPermissions.Configurar, sensitive: true)
            .Produces<DestinatarioDoResumo>()
            .Produces<RelatorioErro>(StatusCodes.Status400BadRequest)
            .Produces<RelatorioErro>(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapDelete("/relatorios/resumo-do-dia/destinatarios/{contaId:guid}", async (Guid contaId, RequestContextAccessor request, GestaoDoResumoDoDia gestao, CancellationToken cancellationToken) =>
                await gestao.RemoverAsync(request, contaId, cancellationToken) == ResultadoDoResumo.Ok
                    ? Results.NoContent()
                    : Results.Json(new RelatorioErro("nao-encontrado"), statusCode: StatusCodes.Status404NotFound))
            .WithName("removerDestinatarioDoResumoDoDia")
            .RequireSession()
            .RequirePermission(ResumoDoDiaPermissions.Configurar, sensitive: true)
            .Produces(StatusCodes.Status204NoContent)
            .Produces<RelatorioErro>(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);
    }
}

/// <summary>Sends the daily summary of the unit to an account by e-mail, through the same sender of the account flows. An account without an e-mail (or inactive) gets nothing and is not retried.</summary>
internal sealed class EntregaDoResumoPorEmail(IContaStore contas, IEnviadorDeEmail email) : IEntregaDoResumo
{
    public async Task<bool> EnviarAsync(OrganizationContext organization, Guid contaId, string assunto, string texto, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        if (await contas.ObterAsync(organization.OrganizationId, contaId, cancellationToken) is not { Ativa: true, Email: { Length: > 0 } endereco })
        {
            return false;
        }

        await email.EnviarAsync(new MensagemDeEmail(endereco, assunto, texto), cancellationToken);
        return true;
    }
}
