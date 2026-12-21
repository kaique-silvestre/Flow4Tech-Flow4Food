using Flow4Tech.Identidade.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Plataforma;
using Flow4Tech.Plataforma.Application;
using Flow4Tech.Plataforma.Domain;

namespace Flow4Tech.Api;

/// <summary>Who to call and what to read on the informative screens (the contact and the texts are the global parameters of the platform).</summary>
internal sealed record AssinaturaContatoResponse(string Email, string Telefone);

/// <summary>
/// What the app needs to show the strip of the trial and of the tolerance and the informative screens (F4-0286). The server already decided the access (<c>Acesso</c>): the screen only shows it. The reason is for the
/// suspended organization only (a blocked or ended one gets the neutral text, no data).
/// </summary>
internal sealed record AssinaturaEstadoResponse(
    string Estado,
    string Acesso,
    string? Modo,
    string? Motivo,
    DateTimeOffset? TesteFim,
    int? DiasRestantesDoTeste,
    DateTimeOffset? PeriodoPagoAte,
    bool EmTolerancia,
    DateTimeOffset? FimDaTolerancia,
    DateTimeOffset? LeituraAte,
    string? Texto,
    AssinaturaContatoResponse Contato);

/// <summary>The subscription state of the organization of the session, for the app. Reachable in every state (it is how a person without access learns why).</summary>
internal static class AssinaturaDoAppEndpoints
{
    public static void MapAssinaturaDoApp(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet("/assinatura/estado", async (HttpContext http, RequestContextAccessor request, ILeitorDeParametros parametros, IClock clock, CancellationToken cancellationToken) =>
            {
                var a = request.Session.Assinatura;
                var agora = clock.UtcNow;
                var vigentes = (await parametros.LerAsync(cancellationToken)).Parametros.Plataforma;
                var texto = a.Estado switch
                {
                    EstadosDaAssinatura.Suspensa => vigentes.TextoSuspensa,
                    EstadosDaAssinatura.Bloqueada => vigentes.TextoBloqueada,
                    EstadosDaAssinatura.Encerrada => vigentes.TextoEncerrada,
                    _ => null,
                };
                http.Response.Headers.CacheControl = "no-store";
                return Results.Ok(new AssinaturaEstadoResponse(
                    a.Estado,
                    a.Acesso(agora).Palavra(),
                    a.Modo,
                    a.Estado == EstadosDaAssinatura.Suspensa ? a.Motivo : null,
                    a.Estado == EstadosDaAssinatura.EmTeste ? a.TesteFim : null,
                    a.Estado == EstadosDaAssinatura.EmTeste && a.TesteFim is { } fim ? Math.Max(0, (int)Math.Ceiling((fim - agora).TotalDays)) : null,
                    a.PeriodoPagoAte,
                    a.EmAtraso(agora),
                    a.FimDaTolerancia,
                    a.Estado == EstadosDaAssinatura.Encerrada ? a.LeituraAte : null,
                    texto,
                    new AssinaturaContatoResponse(vigentes.ContatoEmail, vigentes.ContatoTelefone)));
            })
            .WithName("getAssinaturaEstado")
            .RequireSession(allowWithoutUnit: true)
            .SemRestricaoDeAssinatura()
            .RequirePermission(SessaoPermissions.VerProprias)
            .Produces<AssinaturaEstadoResponse>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);
    }
}
