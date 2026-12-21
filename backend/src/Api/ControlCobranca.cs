using Flow4Tech.Plataforma.Application;
using Flow4Tech.Plataforma.Domain;

namespace Flow4Tech.Api;

internal sealed record CobrancaLinhaResponse(
    Guid OrganizacaoId,
    string Nome,
    string? PlanoNome,
    long? PrecoEmCentavos,
    long? ValorEmCentavos,
    DateTimeOffset Vencimento,
    int DiasDeAtraso,
    int ToleranciaRestanteDias,
    DateTimeOffset? FimDaTolerancia,
    int DiasParaVencer);

internal sealed record CobrancaPagamentoResponse(Guid Id, Guid OrganizacaoId, string Nome, long ValorEmCentavos, string Moeda, DateOnly PagoEm, string Referencia, string? Observacao, DateTimeOffset PeriodoDepois, string Por, DateTimeOffset RegistradoEm);

/// <summary>The billing panel (story 44): amounts in integer cents of <see cref="Moeda"/>.</summary>
internal sealed record CobrancaResponse(
    long MrrEmCentavos,
    int AssinaturasAtivas,
    long AReceberEmCentavos,
    long EmAtrasoEmCentavos,
    int Suspensas,
    long SuspensasEmCentavos,
    string Moeda,
    IReadOnlyList<CobrancaLinhaResponse> Atrasadas,
    IReadOnlyList<CobrancaLinhaResponse> Proximos,
    IReadOnlyList<CobrancaPagamentoResponse> Recentes,
    string Provedor,
    int? LimiteDoAjustePercentual,
    DateTimeOffset Agora);

internal sealed record RegistrarPagamentoRequest(long? ValorEmCentavos, DateOnly? PagoEm, string? Referencia, string? Observacao, bool? Reativar);

internal sealed record AjustarCobrancaRequest(long? ValorEmCentavos, string? Motivo);

internal sealed record AjusteDeCobrancaResponse(Guid Id, Guid OrganizacaoId, DateTimeOffset Vencimento, long PrecoEmCentavos, long ValorEmCentavos, string Moeda, int Percentual, string Motivo, DateTimeOffset CriadoEm);

/// <summary>
/// The manual billing of the Control Tower (F4-0287): the panel (<c>cobranca:ver</c>), the payment (<c>assinatura:registrar_pagamento</c>; answers the subscription like the other acts of the Assinatura tab) and the
/// one-off adjustment (<c>cobranca:ajustar</c>; the limit [L] of the profile is decided by the service with the server's parameters). The scope of the administrator applies: outside it, the same 404.
/// </summary>
internal static class ControlCobranca
{
    private const long SmallBody = 4096;

    public static void MapControlCobranca(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet("/control/api/cobranca", async (HttpContext http, CobrancaDaPlataforma cobranca, CancellationToken cancellationToken) =>
            {
                var c = await cobranca.PainelAsync(http.Administrador()!.AdministradorId, cancellationToken);
                http.Response.Headers.CacheControl = "no-store";
                var p = c.Painel;
                return TypedResults.Ok(new CobrancaResponse(
                    p.MrrEmCentavos,
                    p.AssinaturasAtivas,
                    p.AReceberEmCentavos,
                    p.EmAtrasoEmCentavos,
                    p.Suspensas,
                    p.SuspensasEmCentavos,
                    CobrancaDaPlataforma.Moeda,
                    [.. p.Atrasadas.Select(Linha)],
                    [.. p.Proximos.Select(Linha)],
                    [.. c.Recentes.Select(r => new CobrancaPagamentoResponse(
                        r.Pagamento.Id, r.Pagamento.OrganizacaoId, r.Nome, r.Pagamento.Valor.Cents, r.Pagamento.Valor.Currency, r.Pagamento.PagoEm, r.Pagamento.Referencia, r.Pagamento.Observacao,
                        r.Pagamento.PeriodoDepois, r.Por, r.Pagamento.RegistradoEm))],
                    c.Provedor,
                    c.LimiteDoAjustePercentual,
                    c.Agora));
            })
            .WithName("controlCobranca")
            .RequireControlSession(PermissoesDaPlataforma.CobrancaVer)
            .Produces<CobrancaResponse>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapPost("/control/api/organizacoes/{id:guid}/pagamentos", async (Guid id, RegistrarPagamentoRequest body, HttpContext http, CobrancaDaPlataforma cobranca, CancellationToken cancellationToken) =>
            {
                var r = await cobranca.RegistrarPagamentoAsync(Ator(http), id, new ComandoDePagamento(body.ValorEmCentavos, body.PagoEm, body.Referencia, body.Observacao, body.Reativar ?? true), cancellationToken);
                return r.Status switch
                {
                    StatusDaAcao.Feito => Results.Ok(ControlAssinaturas.Mapear(r.Valor!)),
                    _ => Recusa(r.Status, r.Codigo, null),
                };
            })
            .WithName("controlRegistrarPagamento")
            .RequireControlSession(PermissoesDaPlataforma.AssinaturaRegistrarPagamento)
            .WithBodyLimit(SmallBody)
            .Produces<AssinaturaResponse>()
            .Produces<ControlRecusaResponse>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces<ControlRecusaResponse>(StatusCodes.Status409Conflict);

        app.MapPost("/control/api/organizacoes/{id:guid}/ajuste-de-cobranca", async (Guid id, AjustarCobrancaRequest body, HttpContext http, CobrancaDaPlataforma cobranca, CancellationToken cancellationToken) =>
            {
                var r = await cobranca.AjustarAsync(Ator(http), id, body.ValorEmCentavos, body.Motivo, cancellationToken);
                return r.Status switch
                {
                    StatusDaAcao.Feito => Results.Ok(new AjusteDeCobrancaResponse(
                        r.Valor!.Id, r.Valor.OrganizacaoId, r.Valor.Vencimento, r.Valor.PrecoEmCentavos, r.Valor.ValorEmCentavos, CobrancaDaPlataforma.Moeda, r.Valor.Percentual, r.Valor.Motivo, r.Valor.CriadoEm)),
                    _ => Recusa(r.Status, r.Codigo, r.Detalhes?.GetValueOrDefault("limite") as int?),
                };
            })
            .WithName("controlAjustarCobranca")
            .RequireControlSession(PermissoesDaPlataforma.CobrancaAjustar)
            .WithBodyLimit(SmallBody)
            .Produces<AjusteDeCobrancaResponse>()
            .Produces<ControlRecusaResponse>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces<ControlRecusaResponse>(StatusCodes.Status409Conflict);
    }

    private static CobrancaLinhaResponse Linha(LinhaDeCobranca l) =>
        new(l.OrganizacaoId, l.Nome, l.PlanoNome, l.PrecoEmCentavos, l.ValorEmCentavos, l.Vencimento, l.DiasDeAtraso, l.ToleranciaRestanteDias, l.FimDaTolerancia, l.DiasParaVencer);

    private static AtorDaPlataforma Ator(HttpContext http) => new(http.Administrador()!.AdministradorId, http.Connection.RemoteIpAddress?.ToString());

    private static IResult Recusa(StatusDaAcao status, string? codigo, int? limite) => status switch
    {
        StatusDaAcao.Invalida => Results.BadRequest(new ControlRecusaResponse(codigo ?? "invalido")),
        StatusDaAcao.NaoEncontrada => Results.NotFound(),
        StatusDaAcao.Recusada => Results.Json(new ControlRecusaResponse(codigo ?? "recusada", Limite: limite), statusCode: StatusCodes.Status409Conflict),
        _ => throw new InvalidOperationException($"Unmapped status {status}."),
    };
}
