using System.Text.Json.Serialization;
using Flow4Tech.Assistente.Application;
using Flow4Tech.Assistente.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Settings;
using Flow4Tech.Organizacao.Application;

namespace Flow4Tech.Api;

/// <summary><c>Quantidade</c> zero: the line is not a product, like a discount. <c>ValorCentavos</c> below zero: it leaves the bill.</summary>
internal sealed record ItemDaPropostaDto(int Quantidade, string Nome, string? Detalhe, long ValorCentavos);

/// <summary>
/// A card that waits for the person, written by the server. <c>Acao</c>: what it does (<c>abrir_comanda</c>, <c>lancar_itens</c>, <c>dar_desconto</c>, <c>cancelar_item</c>). <c>Motivo</c>: the reason that will be recorded. <c>Estado</c>: <c>pendente</c>, <c>confirmada</c>, <c>descartada</c> or <c>vencida</c>. <c>DependeDe</c>: the card to confirm first. <c>ComandaId</c>: the comanda it
/// opens or launches on, which exists once it is confirmed. <c>AntesCentavos</c>/<c>DepoisCentavos</c>: the bill with the service fee.
/// </summary>
internal sealed record PropostaDoAssistenteDto(
    Guid Id,
    string Acao,
    string Titulo,
    string Comanda,
    List<ItemDaPropostaDto> Itens,
    long? TotalCentavos,
    long? AntesCentavos,
    long? DepoisCentavos,
    List<string> Avisos,
    string? Motivo,
    string Estado,
    DateTimeOffset VenceEm,
    Guid? DependeDe,
    Guid ComandaId)
{
    public static PropostaDoAssistenteDto De(Proposta p) => new(
        p.Id,
        p.Acao,
        p.Cartao.Titulo,
        p.Cartao.Comanda,
        [.. p.Cartao.Itens.Select(i => new ItemDaPropostaDto(i.Quantidade ?? 0, i.Nome, i.Detalhe, i.ValorCentavos))],
        p.Cartao.TotalCentavos,
        p.Cartao.AntesCentavos,
        p.Cartao.DepoisCentavos,
        [.. p.Cartao.Avisos],
        p.Cartao.Motivo,
        p.Estado switch
        {
            EstadoDaProposta.Pendente => "pendente",
            EstadoDaProposta.Confirmada => "confirmada",
            EstadoDaProposta.Descartada => "descartada",
            _ => "vencida",
        },
        p.VenceEm,
        p.DependeDe,
        p.ComandaId);
}

/// <summary><c>DaUnidade</c>: the active unit has a choice of its own; without one it follows the organization.</summary>
internal sealed record AcoesDoAssistenteDto(bool Ligada, bool DaUnidade);

/// <summary><c>Camada</c>: <c>organizacao</c> or <c>unidade</c> (the active one).</summary>
internal sealed record LigarAcoesDoAssistenteRequest([property: JsonRequired] bool Ligada, string? Camada);

/// <summary>
/// The cards of the assistant (F4-0376): the person's own, in the unit and session they were made in; anybody else's answers 404. Confirming is the ONLY way an action of the assistant is ever done, and nothing the model can
/// call leads here. The permission of the action itself is decided inside, by the engine, with what is true now.
/// </summary>
internal static class PropostasDoAssistenteEndpoints
{
    public static void MapPropostasDoAssistente(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapPost("/assistente/propostas/{propostaId:guid}/confirmar", async (Guid propostaId, RequestContextAccessor request, PropostasDoAssistente propostas, CancellationToken cancellationToken) =>
            {
                var r = await propostas.ConfirmarAsync(request, propostaId, cancellationToken);
                return r switch
                {
                    { Proposta: null } => Results.NotFound(),
                    { Recusa: { } recusa } => Results.Json(new AssistenteErro(recusa), statusCode: StatusCodes.Status409Conflict),
                    _ => Results.Ok(PropostaDoAssistenteDto.De(r.Proposta)),
                };
            })
            .WithName("confirmarPropostaDoAssistente")
            .RequireSession()
            .DenyDuringImpersonation()
            .RequirePermission(AssistentePermissions.Usar, sensitive: true)
            .Produces<PropostaDoAssistenteDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces<AssistenteErro>(StatusCodes.Status409Conflict);

        app.MapPost("/assistente/propostas/{propostaId:guid}/descartar", async (Guid propostaId, RequestContextAccessor request, PropostasDoAssistente propostas, CancellationToken cancellationToken) =>
                await propostas.DescartarAsync(request, propostaId, cancellationToken) is { } proposta ? Results.Ok(PropostaDoAssistenteDto.De(proposta)) : Results.NotFound())
            .WithName("descartarPropostaDoAssistente")
            .RequireSession()
            .DenyDuringImpersonation()
            .RequirePermission(AssistentePermissions.Usar)
            .Produces<PropostaDoAssistenteDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        app.MapGet("/assistente/acoes", async (RequestContextAccessor request, ISettings settings, IClock clock, CancellationToken cancellationToken) =>
            {
                var organizacao = request.Organization;
                var opcao = await settings.ResolveAsync(AssistenteSettings.Acoes, organizacao.OrganizationId, organizacao.UnitId, clock.UtcNow, cancellationToken);
                return Results.Ok(new AcoesDoAssistenteDto(opcao.AsBoolean(), opcao.Source == SettingLayer.Unidade));
            })
            .WithName("getAcoesDoAssistente")
            .RequireSession()
            .DenyDuringImpersonation()
            .RequirePermission(AssistentePermissions.ConfigurarDados)
            .Produces<AcoesDoAssistenteDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapPut("/assistente/acoes", async (LigarAcoesDoAssistenteRequest body, RequestContextAccessor request, Configuracoes configuracoes, CancellationToken cancellationToken) =>
            {
                if (body.Camada is not ("organizacao" or "unidade"))
                {
                    return Results.Json(new AssistenteErro("invalido"), statusCode: StatusCodes.Status400BadRequest);
                }

                var camada = body.Camada == "unidade" ? CamadaDeEscrita.Unidade : CamadaDeEscrita.Organizacao;
                var comando = new AlterarConfiguracao(AssistenteSettings.Acoes.Key, camada, body.Ligada ? "true" : "false", null, null, null);
                return await configuracoes.AlterarComPermissaoAsync(request, comando, AssistentePermissions.ConfigurarDados, cancellationToken) switch
                {
                    ResultadoConfiguracao.Ok => Results.NoContent(),
                    ResultadoConfiguracao.Negado => Results.StatusCode(StatusCodes.Status403Forbidden),
                    _ => Results.Json(new AssistenteErro("invalido"), statusCode: StatusCodes.Status400BadRequest),
                };
            })
            .WithName("alterarAcoesDoAssistente")
            .RequireSession()
            .WithBodyLimit(1024)
            .DenyDuringImpersonation()
            .RequirePermission(AssistentePermissions.ConfigurarDados, sensitive: true)
            .Produces(StatusCodes.Status204NoContent)
            .Produces<AssistenteErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);
    }
}
