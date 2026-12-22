using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Plataforma.Application;
using Flow4Tech.Plataforma.Domain;

namespace Flow4Tech.Api;

/// <summary>One record of the platform trail. <c>Antes</c>/<c>Depois</c> are the stored JSON texts (the trail refuses secrets, so nothing here is one).</summary>
internal sealed record ControlAuditoriaItem(
    Guid Id,
    long Sequencia,
    DateTimeOffset Em,
    Guid? AdministradorId,
    string? AdministradorNome,
    string? Ip,
    string Acao,
    string Tipo,
    string Resultado,
    string? ObjetoTipo,
    string? ObjetoId,
    string? Antes,
    string? Depois,
    string HashAnterior,
    string Hash);

internal sealed record ControlAuditoriaTipo(string Tipo, long Total);

internal sealed record ControlAuditoriaPessoa(Guid Id, string Nome);

internal sealed record ControlAuditoriaPagina(IReadOnlyList<ControlAuditoriaItem> Itens, long Total, int Pagina, int Tamanho, IReadOnlyList<ControlAuditoriaTipo> Tipos, IReadOnlyList<ControlAuditoriaPessoa> Administradores);

/// <summary><c>Tipo</c> is null when the chain holds, else <c>alterado</c> (content changed), <c>removido</c> (a number is missing) or <c>religado</c> (the link to the previous record broke).</summary>
internal sealed record ControlAuditoriaVerificacao(bool Integra, long Registros, long? PrimeiraSequenciaViolada, string? Tipo, DateTimeOffset VerificadoEm);

internal static class ControlAuditoriaEndpoints
{
    private const int TamanhoPadrao = 25;
    private const int TamanhoMaximo = 100;
    private const int TextoMaximo = 200;

    public static void MapControlAuditoria(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet("/control/api/auditoria/registros", async (string? q, Guid? administrador, string? tipo, DateTimeOffset? de, DateTimeOffset? ate, int? pagina, int? tamanho, IConsultaDaAuditoria consulta, HttpContext http, CancellationToken cancellationToken) =>
            {
                var numero = pagina ?? 1;
                var tamanhoDaPagina = tamanho ?? TamanhoPadrao;
                if (numero < 1 || tamanhoDaPagina is < 1 or > TamanhoMaximo || (q is not null && q.Length > TextoMaximo) || (tipo is not null && !TipoValido(tipo)) || (de is { } inicio && ate is { } fim && fim <= inicio))
                {
                    return Results.BadRequest();
                }

                var resultado = await consulta.ListarAsync(new FiltroDaAuditoria(q, administrador, tipo, de, ate, numero, tamanhoDaPagina), cancellationToken);
                http.Response.Headers.CacheControl = "no-store";
                return Results.Ok(new ControlAuditoriaPagina(
                    [.. resultado.Itens.Select(i => new ControlAuditoriaItem(i.Id, i.Sequencia, i.Em, i.AdministradorId, i.AdministradorNome, i.Ip, i.Acao, i.Tipo, i.Resultado, i.ObjetoTipo, i.ObjetoId, i.Antes, i.Depois, i.HashAnterior, i.Hash))],
                    resultado.Total,
                    numero,
                    tamanhoDaPagina,
                    [.. resultado.Tipos.Select(t => new ControlAuditoriaTipo(t.Tipo, t.Total))],
                    [.. resultado.Administradores.Select(a => new ControlAuditoriaPessoa(a.Id, a.Nome))]));
            })
            .WithName("controlAuditoriaListar")
            .RequireControlSession(PermissoesDaPlataforma.AuditoriaPlataformaVer)
            .Produces<ControlAuditoriaPagina>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        // Re-walks the whole chain with the platform's OWN verifier (never the organizations' one). A broken chain is an incident: it also goes to the technical log.
        app.MapPost("/control/api/auditoria/verificar", async (IAuditoriaDaPlataforma auditoria, IClock clock, ITechnicalLog log, HttpContext http, CancellationToken cancellationToken) =>
            {
                var verificacao = await auditoria.VerificarAsync(cancellationToken);
                if (!verificacao.Integra)
                {
                    log.Write(
                        LogSeverity.Error,
                        "control.auditoria-integridade-quebrada",
                        new Dictionary<string, object?> { ["sequencia"] = verificacao.PrimeiraSequenciaViolada, ["tipo"] = verificacao.Tipo?.ToString(), ["administrador"] = http.Administrador()?.AdministradorId });
                }

                http.Response.Headers.CacheControl = "no-store";
                return Results.Ok(new ControlAuditoriaVerificacao(verificacao.Integra, verificacao.Registros, verificacao.PrimeiraSequenciaViolada, NomeDaViolacao(verificacao.Tipo), clock.UtcNow));
            })
            .WithName("controlAuditoriaVerificar")
            .RequireControlSession(PermissoesDaPlataforma.AuditoriaPlataformaVer)
            .Produces<ControlAuditoriaVerificacao>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);
    }

    private static string? NomeDaViolacao(ViolacaoDaCadeia? tipo) => tipo switch
    {
        ViolacaoDaCadeia.Alterado => "alterado",
        ViolacaoDaCadeia.Removido => "removido",
        ViolacaoDaCadeia.Religado => "religado",
        _ => null,
    };

    /// <summary>A type is the part of an action before the colon: lower-case letters, digits and hyphens.</summary>
    private static bool TipoValido(string tipo) => tipo.Length is >= 1 and <= 40 && tipo.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-');
}
