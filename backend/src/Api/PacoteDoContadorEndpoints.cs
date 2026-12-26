using Flow4Tech.Financeiro.Application;
using Flow4Tech.Infrastructure.ColdStorage;
using Flow4Tech.Relatorios.Application;

namespace Flow4Tech.Api;

/// <summary>Ask for the package of a month: <c>Mes</c> is the FIRST day of the month (<c>2026-11-01</c>); <c>UnidadeIds</c> omitted or empty means the session's unit.</summary>
internal sealed record PedirPacoteDoContadorRequest(DateOnly Mes, List<Guid>? UnidadeIds);

/// <summary><c>Estado</c>: pendente, pronto, falhou or expirado. Download is only possible when pronto and before <c>ExpiraEm</c>.</summary>
internal sealed record PacoteDoContadorDto(Guid Id, DateOnly Mes, List<Guid> Unidades, string Estado, DateTimeOffset CriadoEm, DateTimeOffset? ProntoEm, DateTimeOffset? ExpiraEm, long? TamanhoBytes, string? Sha256, int? Arquivos);

internal sealed record PacotesDoContadorDto(List<PacoteDoContadorDto> Pacotes);

/// <summary>The host's door to the cold layer for the package: the ZIP is sealed with the organization's key.</summary>
internal sealed class ArquivoDoPacoteNaCamadaFria(CamadaFria camada) : IArquivoDoPacote
{
    public bool Disponivel => true;

    public Task GravarAsync(Guid organizationId, string chave, byte[] conteudo, CancellationToken cancellationToken) => camada.GravarBlocoAsync(organizationId, chave, conteudo, cancellationToken);

    public Task<byte[]?> LerAsync(Guid organizationId, string chave, CancellationToken cancellationToken) => camada.LerBlocoAsync(organizationId, chave, cancellationToken);

    public Task ApagarAsync(string chave, CancellationToken cancellationToken) => camada.ApagarBlocoAsync(chave, cancellationToken);
}

/// <summary>
/// The monthly accountant package (F4-0316). Error codes: <c>invalido</c> (400), <c>nao-encontrado</c> (404), <c>expirado</c> (410), <c>nao-pronto</c> (409), <c>indisponivel</c> (503: no cold layer), 403 without the permission.
/// </summary>
internal static class PacoteDoContadorEndpoints
{
    private const string Rota = "/financeiro/pacotes-contador";

    public static void MapPacoteDoContador(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapPost(Rota, async (PedirPacoteDoContadorRequest body, RequestContextAccessor request, GestaoDoPacoteDoContador gestao, CancellationToken cancellationToken) =>
            {
                var r = await gestao.SolicitarAsync(request, body.Mes, body.UnidadeIds, cancellationToken);
                return r.Resultado switch
                {
                    ResultadoDoPacote.Ok => Results.Accepted($"{Rota}/{r.Pacote!.Id:D}", Dto(r.Pacote)),
                    ResultadoDoPacote.Negado => Results.StatusCode(StatusCodes.Status403Forbidden),
                    ResultadoDoPacote.Indisponivel => Results.Json(new RelatorioErro("indisponivel"), statusCode: StatusCodes.Status503ServiceUnavailable),
                    _ => Results.Json(new RelatorioErro("invalido"), statusCode: StatusCodes.Status400BadRequest),
                };
            })
            .WithName("pedirPacoteDoContador")
            .RequireSession()
            .DenyDuringImpersonation()
            .WithBodyLimit(4096)
            .RequirePermission(FinanceiroPermissions.Exportar)
            .Produces<PacoteDoContadorDto>(StatusCodes.Status202Accepted)
            .Produces<RelatorioErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<RelatorioErro>(StatusCodes.Status503ServiceUnavailable);

        app.MapGet(Rota, async (RequestContextAccessor request, GestaoDoPacoteDoContador gestao, CancellationToken cancellationToken) =>
            Results.Ok(new PacotesDoContadorDto([.. (await gestao.ListarAsync(request, cancellationToken)).Pacotes.Select(Dto)])))
            .WithName("listarPacotesDoContador")
            .RequireSession()
            .RequirePermission(FinanceiroPermissions.Exportar)
            .Produces<PacotesDoContadorDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapGet($"{Rota}/{{id:guid}}", async (Guid id, RequestContextAccessor request, GestaoDoPacoteDoContador gestao, CancellationToken cancellationToken) =>
            {
                var r = await gestao.ObterAsync(request, id, cancellationToken);
                return r.Resultado == ResultadoDoPacote.Ok ? Results.Ok(Dto(r.Pacote!)) : Results.Json(new RelatorioErro("nao-encontrado"), statusCode: StatusCodes.Status404NotFound);
            })
            .WithName("getPacoteDoContador")
            .RequireSession()
            .RequirePermission(FinanceiroPermissions.Exportar)
            .Produces<PacoteDoContadorDto>()
            .Produces<RelatorioErro>(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapGet($"{Rota}/{{id:guid}}/arquivo", async (Guid id, RequestContextAccessor request, GestaoDoPacoteDoContador gestao, CancellationToken cancellationToken) =>
            {
                var r = await gestao.BaixarAsync(request, id, cancellationToken);
                return r.Resultado switch
                {
                    ResultadoDoPacote.Ok => Results.Bytes(r.Arquivo!.Conteudo, r.Arquivo.TipoDoConteudo, r.Arquivo.Nome),
                    ResultadoDoPacote.Expirado => Results.Json(new RelatorioErro("expirado"), statusCode: StatusCodes.Status410Gone),
                    ResultadoDoPacote.NaoPronto => Results.Json(new RelatorioErro("nao-pronto"), statusCode: StatusCodes.Status409Conflict),
                    _ => Results.Json(new RelatorioErro("nao-encontrado"), statusCode: StatusCodes.Status404NotFound),
                };
            })
            .WithName("baixarPacoteDoContador")
            .RequireSession()
            .DenyDuringImpersonation()
            .RequirePermission(FinanceiroPermissions.Exportar)
            .Produces<byte[]>(StatusCodes.Status200OK, "application/zip")
            .Produces<RelatorioErro>(StatusCodes.Status404NotFound)
            .Produces<RelatorioErro>(StatusCodes.Status409Conflict)
            .Produces<RelatorioErro>(StatusCodes.Status410Gone)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);
    }

    private static PacoteDoContadorDto Dto(PacoteDoContador p) => new(p.Id, p.Mes, [.. p.Unidades], p.Estado, p.CriadoEm, p.ProntoEm, p.ExpiraEm, p.TamanhoBytes, p.Sha256, p.Arquivos);
}
