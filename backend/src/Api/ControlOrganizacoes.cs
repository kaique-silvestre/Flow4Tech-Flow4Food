using Flow4Tech.Organizacao.Application;
using Flow4Tech.Plataforma.Application;
using Flow4Tech.Plataforma.Domain;

namespace Flow4Tech.Api;

internal sealed record OrganizacaoResumoResponse(
    Guid Id,
    string Nome,
    string? Documento,
    string? ContatoEmail,
    string? ContatoTelefone,
    string Situacao,
    DateTimeOffset? SuspensaEm,
    string? SuspensaoMotivo,
    DateTimeOffset? EncerradaEm,
    int Unidades,
    int? LimiteDeUnidades,
    int? LimiteProprio,
    int Usuarios,
    int? LimiteDeUsuarios,
    Guid? PlanoId,
    string? PlanoNome,
    DateTimeOffset? UltimoAcesso,
    string? DonoNome,
    string? DonoEmail,
    DateTimeOffset CriadaEm,
    string? ModoDaSuspensao = null,
    DateTimeOffset? TesteFim = null,
    DateTimeOffset? PeriodoPagoAte = null,
    DateTimeOffset? FimDaTolerancia = null);

internal sealed record OrganizacoesPaginaResponse(IReadOnlyList<OrganizacaoResumoResponse> Itens, int Total, int Pagina, int Tamanho, IReadOnlyDictionary<string, int> Contagens);

internal sealed record OrganizacaoUnidadeResponse(Guid Id, string Nome);

internal sealed record OrganizacaoUsuarioResponse(Guid Id, string Nome, string? Email, string? Usuario, bool Dono, bool Ativo, IReadOnlyList<string> Perfis, DateTimeOffset? UltimoAcesso);

internal sealed record OrganizacaoEventoResponse(DateTimeOffset Em, string Por, string Acao, string? Motivo);

internal sealed record OrganizacaoFichaResponse(OrganizacaoResumoResponse Resumo, IReadOnlyList<OrganizacaoUnidadeResponse> Unidades, IReadOnlyList<OrganizacaoUsuarioResponse> Usuarios, IReadOnlyList<OrganizacaoEventoResponse> Historico);

/// <summary>The key makes the creation repeatable: the form sends the SAME key again and gets the same organization, with no second owner and no credential.</summary>
internal sealed record CriarOrganizacaoRequest(string? Chave, string? Nome, string? PrimeiraUnidade, string? DonoEmail, string? DonoNome);

/// <summary>The temporary credential of the owner is present only when THIS call made the owner: shown once, never stored, never in a log or in the platform trail.</summary>
internal sealed record OrganizacaoCriadaResponse(Guid OrganizacaoId, Guid? UnidadeId, Guid? DonoId, string? CredencialTemporaria, bool JaExistia)
{
    public override string ToString() => "[organizacao criada]";
}

internal sealed record EditarOrganizacaoRequest(string? Nome, string? Documento, string? ContatoEmail, string? ContatoTelefone, string? Motivo);

internal sealed record MotivoRequest(string? Motivo);

internal sealed record EncerrarOrganizacaoRequest(string? Motivo, string? Confirmacao);

internal sealed record CriarUnidadeDaOrganizacaoRequest(string? Nome, string? Motivo);

internal sealed record DefinirLimiteDeUnidadesRequest(int? Limite, string? Motivo);

internal sealed record TrocarPlanoRequest(Guid? PlanoId, string? Motivo);

internal sealed record UnidadeCriadaResponse(Guid UnidadeId, int Usadas, int? Limite);

/// <summary>A business refusal: <see cref="Codigo"/> is stable (the screens translate it); the numbers are what the server found.</summary>
internal sealed record ControlRecusaResponse(string Codigo, int? Usadas = null, int? Limite = null, IReadOnlyList<string>? Divergencias = null);

/// <summary>The organizations and units of the Control Tower (F4-0277). Permission by route (the platform catalog); the scope of the administrator is applied inside the service: outside it the answer is 404.</summary>
internal static class ControlOrganizacoes
{
    private const long SmallBody = 4096;

    public static void MapControlOrganizacoes(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet("/control/api/organizacoes", async (string? busca, string? situacao, int? pagina, int? tamanho, HttpContext http, OrganizacoesDaPlataforma organizacoes, CancellationToken cancellationToken) =>
            {
                var r = await organizacoes.ListarAsync(http.Administrador()!.AdministradorId, busca, situacao, pagina ?? 1, tamanho ?? OrganizacoesDaPlataforma.TamanhoPadrao, cancellationToken);
                http.Response.Headers.CacheControl = "no-store";
                return r.Status == StatusDaAcao.Feito
                    ? Results.Ok(new OrganizacoesPaginaResponse([.. r.Valor!.Itens.Select(Resumir)], r.Valor.Total, r.Valor.Pagina, r.Valor.Tamanho, r.Valor.Contagens))
                    : Resposta(r);
            })
            .WithName("controlListarOrganizacoes")
            .RequireControlSession(PermissoesDaPlataforma.OrganizacaoVer)
            .Produces<OrganizacoesPaginaResponse>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<ControlRecusaResponse>(StatusCodes.Status503ServiceUnavailable);

        app.MapGet("/control/api/organizacoes/{id:guid}", async (Guid id, HttpContext http, OrganizacoesDaPlataforma organizacoes, CancellationToken cancellationToken) =>
            {
                var r = await organizacoes.FichaAsync(http.Administrador()!.AdministradorId, id, cancellationToken);
                http.Response.Headers.CacheControl = "no-store";
                if (r.Status != StatusDaAcao.Feito)
                {
                    return Resposta(r);
                }

                var f = r.Valor!;
                return Results.Ok(new OrganizacaoFichaResponse(
                    Resumir(f.Resumo),
                    [.. f.Unidades.Select(u => new OrganizacaoUnidadeResponse(u.Id, u.Nome))],
                    [.. f.Usuarios.Select(u => new OrganizacaoUsuarioResponse(u.Id, u.Nome, u.Email, u.Usuario, u.Dono, u.Ativo, u.Perfis, u.UltimoAcesso))],
                    [.. f.Historico.Select(e => new OrganizacaoEventoResponse(e.Em, e.Por, e.Acao, e.Motivo))]));
            })
            .WithName("controlObterOrganizacao")
            .RequireControlSession(PermissoesDaPlataforma.OrganizacaoVer)
            .Produces<OrganizacaoFichaResponse>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces<ControlRecusaResponse>(StatusCodes.Status503ServiceUnavailable);

        app.MapPost("/control/api/organizacoes", async (CriarOrganizacaoRequest body, HttpContext http, OrganizacoesDaPlataforma organizacoes, CancellationToken cancellationToken) =>
            {
                var r = await organizacoes.CriarAsync(Ator(http), new ComandoDeCriarOrganizacao(body.Chave, body.Nome, body.PrimeiraUnidade, body.DonoEmail, body.DonoNome), cancellationToken);
                // The credential, when there is one, must not be cached by anything.
                http.Response.Headers.CacheControl = "no-store";
                if (r.Status is not (StatusDaAcao.Feito or StatusDaAcao.JaEstava))
                {
                    return Resposta(r);
                }

                var c = r.Valor!;
                var corpo = new OrganizacaoCriadaResponse(c.OrganizacaoId, c.UnidadeId, c.DonoId, c.CredencialTemporaria, c.JaExistia);
                return r.Status == StatusDaAcao.Feito ? Results.Json(corpo, statusCode: StatusCodes.Status201Created) : Results.Ok(corpo);
            })
            .WithName("controlCriarOrganizacao")
            .RequireControlSession(PermissoesDaPlataforma.OrganizacaoCriar)
            .WithBodyLimit(SmallBody)
            .Produces<OrganizacaoCriadaResponse>(StatusCodes.Status201Created)
            .Produces<OrganizacaoCriadaResponse>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<ControlRecusaResponse>(StatusCodes.Status409Conflict)
            .Produces<ControlRecusaResponse>(StatusCodes.Status503ServiceUnavailable);

        app.MapPut("/control/api/organizacoes/{id:guid}", async (Guid id, EditarOrganizacaoRequest body, HttpContext http, OrganizacoesDaPlataforma organizacoes, CancellationToken cancellationToken) =>
                Resposta(await organizacoes.EditarAsync(Ator(http), id, new NovosDados(body.Nome, body.Documento, body.ContatoEmail, body.ContatoTelefone), body.Motivo, cancellationToken)))
            .WithName("controlEditarOrganizacao")
            .RequireControlSession(PermissoesDaPlataforma.OrganizacaoEditar)
            .WithBodyLimit(SmallBody)
            .Produces<OrganizacaoResumoResponse>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces<ControlRecusaResponse>(StatusCodes.Status503ServiceUnavailable);

        app.MapPost("/control/api/organizacoes/{id:guid}/suspender", async (Guid id, MotivoRequest body, HttpContext http, OrganizacoesDaPlataforma organizacoes, CancellationToken cancellationToken) =>
                Resposta(await organizacoes.SuspenderAsync(Ator(http), id, body.Motivo, cancellationToken)))
            .WithName("controlSuspenderOrganizacao")
            .RequireControlSession(PermissoesDaPlataforma.AssinaturaSuspender)
            .WithBodyLimit(SmallBody)
            .Produces<OrganizacaoResumoResponse>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces<ControlRecusaResponse>(StatusCodes.Status503ServiceUnavailable);

        app.MapPost("/control/api/organizacoes/{id:guid}/reativar", async (Guid id, MotivoRequest body, HttpContext http, OrganizacoesDaPlataforma organizacoes, CancellationToken cancellationToken) =>
                Resposta(await organizacoes.ReativarAsync(Ator(http), id, body.Motivo, cancellationToken)))
            .WithName("controlReativarOrganizacao")
            .RequireControlSession(PermissoesDaPlataforma.AssinaturaReativar)
            .WithBodyLimit(SmallBody)
            .Produces<OrganizacaoResumoResponse>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces<ControlRecusaResponse>(StatusCodes.Status409Conflict)
            .Produces<ControlRecusaResponse>(StatusCodes.Status503ServiceUnavailable);

        app.MapPost("/control/api/organizacoes/{id:guid}/encerrar", async (Guid id, EncerrarOrganizacaoRequest body, HttpContext http, OrganizacoesDaPlataforma organizacoes, CancellationToken cancellationToken) =>
                Resposta(await organizacoes.EncerrarAsync(Ator(http), id, body.Motivo, body.Confirmacao, cancellationToken)))
            .WithName("controlEncerrarOrganizacao")
            .RequireControlSession(PermissoesDaPlataforma.OrganizacaoExcluir)
            .WithBodyLimit(SmallBody)
            .Produces<OrganizacaoResumoResponse>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces<ControlRecusaResponse>(StatusCodes.Status409Conflict)
            .Produces<ControlRecusaResponse>(StatusCodes.Status503ServiceUnavailable);

        app.MapPost("/control/api/organizacoes/{id:guid}/unidades", async (Guid id, CriarUnidadeDaOrganizacaoRequest body, HttpContext http, OrganizacoesDaPlataforma organizacoes, CancellationToken cancellationToken) =>
            {
                var r = await organizacoes.CriarUnidadeAsync(Ator(http), id, body.Nome, body.Motivo, cancellationToken);
                if (r.Status == StatusDaAcao.Feito)
                {
                    return Results.Json(new UnidadeCriadaResponse(r.Valor!.UnidadeId!.Value, r.Valor.Usadas, r.Valor.Limite), statusCode: StatusCodes.Status201Created);
                }

                return r.Status == StatusDaAcao.Recusada
                    ? Results.Json(new ControlRecusaResponse(r.Codigo!, r.Valor?.Usadas, r.Valor?.Limite), statusCode: StatusCodes.Status409Conflict)
                    : Resposta(r);
            })
            .WithName("controlCriarUnidadeDaOrganizacao")
            .RequireControlSession(PermissoesDaPlataforma.UnidadeOrganizacaoCriar)
            .WithBodyLimit(SmallBody)
            .Produces<UnidadeCriadaResponse>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces<ControlRecusaResponse>(StatusCodes.Status409Conflict)
            .Produces<ControlRecusaResponse>(StatusCodes.Status503ServiceUnavailable);

        app.MapPut("/control/api/organizacoes/{id:guid}/limite-de-unidades", async (Guid id, DefinirLimiteDeUnidadesRequest body, HttpContext http, OrganizacoesDaPlataforma organizacoes, CancellationToken cancellationToken) =>
                Resposta(await organizacoes.DefinirLimiteDeUnidadesAsync(Ator(http), id, body.Limite, body.Motivo, cancellationToken)))
            .WithName("controlDefinirLimiteDeUnidades")
            .RequireControlSession(PermissoesDaPlataforma.UnidadeOrganizacaoDefinirLimite)
            .WithBodyLimit(SmallBody)
            .Produces<OrganizacaoResumoResponse>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces<ControlRecusaResponse>(StatusCodes.Status409Conflict)
            .Produces<ControlRecusaResponse>(StatusCodes.Status503ServiceUnavailable);

        // F4-0285: the plan of the organization. The catalog is /control/api/planos; this route only moves one organization to a plan, with a reason.
        app.MapPut("/control/api/organizacoes/{id:guid}/plano", async (Guid id, TrocarPlanoRequest body, HttpContext http, OrganizacoesDaPlataforma organizacoes, CancellationToken cancellationToken) =>
                Resposta(await organizacoes.TrocarPlanoAsync(Ator(http), id, body.PlanoId ?? Guid.Empty, body.Motivo, cancellationToken)))
            .WithName("controlTrocarPlanoDaOrganizacao")
            .RequireControlSession(PermissoesDaPlataforma.PlanoGerenciar)
            .WithBodyLimit(SmallBody)
            .Produces<OrganizacaoResumoResponse>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces<ControlRecusaResponse>(StatusCodes.Status409Conflict)
            .Produces<ControlRecusaResponse>(StatusCodes.Status503ServiceUnavailable);
    }

    private static AtorDaPlataforma Ator(HttpContext http) => new(http.Administrador()!.AdministradorId, http.Connection.RemoteIpAddress?.ToString());

    private static OrganizacaoResumoResponse Resumir(ResumoDaOrganizacao o) =>
        new(o.Id, o.Nome, o.Documento, o.ContatoEmail, o.ContatoTelefone, o.Situacao, o.SuspensaEm, o.SuspensaoMotivo, o.EncerradaEm, o.Unidades, o.LimiteEfetivoDeUnidades, o.LimiteProprio, o.Usuarios, o.LimiteDeUsuarios, o.Plano?.Id, o.Plano?.Nome, o.UltimoAcesso, o.DonoNome, o.DonoEmail, o.CriadaEm, o.Assinatura?.Modo, o.Assinatura?.TesteFim, o.Assinatura?.PeriodoPagoAte, o.Assinatura?.FimDaTolerancia);

    /// <summary>One mapping of the status of an act to HTTP: a refusal of scope is 404 with no body, a business refusal is 409 with its stable code.</summary>
    private static IResult Resposta<T>(ResultadoDaAcao<T> r) =>
        r.Status switch
        {
            StatusDaAcao.Feito or StatusDaAcao.JaEstava => r.Valor switch
            {
                ResumoDaOrganizacao resumo => Results.Ok(Resumir(resumo)),
                _ => Results.NoContent(),
            },
            StatusDaAcao.Invalida => Results.BadRequest(new ControlRecusaResponse("invalido")),
            StatusDaAcao.NaoEncontrada => Results.NotFound(),
            StatusDaAcao.Recusada => Results.Json(new ControlRecusaResponse(r.Codigo ?? "recusada", Divergencias: r.Detalhes?.GetValueOrDefault("divergencias") as IReadOnlyList<string>), statusCode: StatusCodes.Status409Conflict),
            _ => throw new InvalidOperationException($"Unmapped status {r.Status}."),
        };
}
