using Flow4Tech.Relatorios.Application;
using Flow4Tech.Relatorios.Domain;

namespace Flow4Tech.Api;

/// <summary>Money in integer cents. <c>LiquidoCentavos</c> is what was applied to the bills minus what was refunded; <c>TicketMedioCentavos</c> is the net sale per closed comanda (null with none).</summary>
internal sealed record TotaisDeVendasDto(long AplicadoCentavos, long EstornadoCentavos, long LiquidoCentavos, long GorjetaCentavos, int Pagamentos, int Estornos, int ComandasFechadas, int ComandasCanceladas, long? TicketMedioCentavos);

/// <summary><c>Metodo</c> is the payment method key (<c>dinheiro</c>, <c>pix</c>, ...).</summary>
internal sealed record VendasPorMetodoDto(string Metodo, int Pagamentos, int Estornos, long AplicadoCentavos, long EstornadoCentavos, long LiquidoCentavos, long GorjetaCentavos);

/// <summary>Per operator (the account that registered the payment or the refund); the name is the screen's to resolve from the accounts.</summary>
internal sealed record VendasPorOperadorDto(Guid OperadorId, int Pagamentos, int Estornos, long AplicadoCentavos, long EstornadoCentavos, long LiquidoCentavos, long GorjetaCentavos);

/// <summary>
/// The sales of one operating day of one unit, read from the pre-aggregated read model. <c>Fechado</c> is true once the operating day moved past <c>Dia</c>: a closed day never changes (a refund of its
/// payments appears on the day it happens).
/// </summary>
internal sealed record VendasDoDiaDto(DateOnly Dia, Guid UnidadeId, bool Fechado, TotaisDeVendasDto Totais, List<VendasPorMetodoDto> PorMetodo, List<VendasPorOperadorDto> PorOperador);

/// <summary><c>Estado</c>: aberta, fechada or cancelada. <c>Dia</c> is the operating day it opened on while open, the day it closed or was cancelled on afterwards. <c>Metodos</c> are the payment method keys used.</summary>
internal sealed record ComandaDoHistoricoDto(Guid ComandaId, Guid UnidadeId, int Numero, string Estado, DateOnly Dia, Guid? GarcomId, Guid? EncerradaPor, long? TotalCentavos, DateTimeOffset? AbertaEm, DateTimeOffset? EncerradaEm, List<string> Metodos);

/// <summary>Newest first. <c>Total</c> counts every comanda that matches the filters, not only this page.</summary>
internal sealed record HistoricoDeComandasDto(List<ComandaDoHistoricoDto> Comandas, int Total);

/// <summary><c>Eventos</c> is how many events the rebuild applied; <c>Ignorados</c> how many orphan refunds (no payment event) it skipped and logged.</summary>
internal sealed record ReconstrucaoDto(int Eventos, int Ignorados);

/// <summary>Code: <c>invalido</c> (400: a method, a state, a period of more than 366 days or an offset that is not valid).</summary>
internal sealed record RelatorioErro(string Codigo);

internal static class RelatoriosEndpoints
{
    public static void MapRelatorios(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet("/relatorios/vendas-do-dia", async (DateOnly? dia, Guid? operadorId, string? metodo, RequestContextAccessor request, GestaoDeRelatorios gestao, CancellationToken cancellationToken) =>
            {
                var r = await gestao.VendasDoDiaAsync(request, dia, operadorId, metodo, cancellationToken);
                return r.Resultado switch
                {
                    ResultadoDoRelatorio.Ok => Results.Ok(Dto(r.Vendas!)),
                    _ => Results.Json(new RelatorioErro("invalido"), statusCode: StatusCodes.Status400BadRequest),
                };
            })
            .WithName("getVendasDoDia")
            .RequireSession()
            .RequirePermission(RelatoriosPermissions.VerVendas)
            .Produces<VendasDoDiaDto>()
            .Produces<RelatorioErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapGet("/relatorios/historico-de-comandas", async (DateOnly? de, DateOnly? ate, Guid? operadorId, string? metodo, string? estado, int? limite, int? deslocamento, RequestContextAccessor request, GestaoDeRelatorios gestao, CancellationToken cancellationToken) =>
            {
                var r = await gestao.HistoricoDeComandasAsync(request, de, ate, operadorId, metodo, estado, limite, deslocamento, cancellationToken);
                return r.Resultado switch
                {
                    ResultadoDoRelatorio.Ok => Results.Ok(Dto(r.Pagina!)),
                    _ => Results.Json(new RelatorioErro("invalido"), statusCode: StatusCodes.Status400BadRequest),
                };
            })
            .WithName("getHistoricoDeComandas")
            .RequireSession()
            .RequirePermission(RelatoriosPermissions.VerVendas)
            .Produces<HistoricoDeComandasDto>()
            .Produces<RelatorioErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapPost("/relatorios/reconstruir", async (RequestContextAccessor request, GestaoDeRelatorios gestao, CancellationToken cancellationToken) =>
                Results.Ok(await Reconstrucao(gestao, request, cancellationToken)))
            .WithName("reconstruirRelatorios")
            .RequireSession()
            .WithBodyLimit(1024)
            .RequirePermission(RelatoriosPermissions.Reconstruir, sensitive: true)
            .Produces<ReconstrucaoDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);
    }

    private static async Task<ReconstrucaoDto> Reconstrucao(GestaoDeRelatorios gestao, RequestContextAccessor request, CancellationToken cancellationToken)
    {
        var r = await gestao.ReconstruirAsync(request, cancellationToken);
        return new ReconstrucaoDto(r.Eventos, r.Ignorados);
    }

    private static VendasDoDiaDto Dto(VendasDoDia v) =>
        new(
            v.Dia,
            v.UnidadeId,
            v.Fechado,
            new TotaisDeVendasDto(v.Totais.AplicadoCentavos, v.Totais.EstornadoCentavos, v.Totais.LiquidoCentavos, v.Totais.GorjetaCentavos, v.Totais.Pagamentos, v.Totais.Estornos, v.Totais.ComandasFechadas, v.Totais.ComandasCanceladas, v.Totais.TicketMedioCentavos),
            [.. v.PorMetodo.Select(m => new VendasPorMetodoDto(m.Metodo, m.Pagamentos, m.Estornos, m.AplicadoCentavos, m.EstornadoCentavos, m.LiquidoCentavos, m.GorjetaCentavos))],
            [.. v.PorOperador.Select(o => new VendasPorOperadorDto(o.OperadorId, o.Pagamentos, o.Estornos, o.AplicadoCentavos, o.EstornadoCentavos, o.LiquidoCentavos, o.GorjetaCentavos))]);

    private static HistoricoDeComandasDto Dto(PaginaDoHistorico p) =>
        new([.. p.Comandas.Select(c => new ComandaDoHistoricoDto(c.ComandaId, c.UnidadeId, c.Numero, c.Estado, c.Dia, c.GarcomId, c.EncerradaPor, c.TotalCentavos, c.AbertaEm, c.EncerradaEm, [.. c.Metodos]))], p.Total);
}
