using System.Globalization;
using System.Text.Json.Nodes;
using Flow4Tech.Calendario.Application;
using Flow4Tech.Comandas.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Relatorios.Domain;

namespace Flow4Tech.Relatorios.Application;

[AuditCatalog]
public static class ResultadoDoEventoAuditActions
{
    /// <summary>What was sold in the window of an event became final.</summary>
    public const string Congelar = "evento:congelar-resultado";

    public const string Recalcular = "evento:recalcular-resultado";
}

/// <summary>What was sold in a window, final since <paramref name="CongeladoEm"/>.</summary>
public sealed record VendasCongeladas(int Comandas, IReadOnlyList<ProdutoDaJanela> Produtos, DateTimeOffset CongeladoEm);

/// <summary>Port: the frozen sales of the windows. Runs inside a unit of work; RLS filters the organization.</summary>
public interface IVendasDaJanelaStore
{
    Task<VendasCongeladas?> AcharAsync(Guid organizationId, Guid unitId, JanelaDoEvento janela, CancellationToken cancellationToken);

    /// <summary>False when the window was already frozen: the first one stands.</summary>
    Task<bool> CongelarAsync(Guid organizationId, Guid unitId, JanelaDoEvento janela, VendasCongeladas vendas, CancellationToken cancellationToken);

    Task RemoverAsync(Guid organizationId, Guid unitId, JanelaDoEvento janela, CancellationToken cancellationToken);

    /// <summary>Did (or may) the comandas of any of these months leave the database?</summary>
    Task<bool> ArquivadoAsync(Guid organizationId, IReadOnlyCollection<DateOnly> meses, CancellationToken cancellationToken);
}

public enum EstadoDoResultado
{
    /// <summary>The event did not start: there is nothing sold to show.</summary>
    NaoComecou,

    /// <summary>The event is going on, or a comanda that launched in it is still open.</summary>
    Provisorio,

    Fechado,

    /// <summary>The sales of the month left the database before this window was ever frozen.</summary>
    MesArquivado,
}

/// <summary>
/// Was the event worth it. <paramref name="Vendas"/> and <paramref name="ResultadoCentavos"/> are null when there is no sale to read (<see cref="EstadoDoResultado.NaoComecou"/>,
/// <see cref="EstadoDoResultado.MesArquivado"/>). The costs are always the ones of the event now: only what was sold is frozen.
/// </summary>
public sealed record ResultadoDeUmEvento(
    EstadoDoResultado Estado,
    VendasDoResultado? Vendas,
    CustosDoResultado Custos,
    long? ResultadoCentavos,
    int Comandas,
    int ComandasAbertas,
    IReadOnlyList<string> NaMesmaHora,
    bool PodeRecalcular);

/// <summary><paramref name="MesArquivado"/>: a recalculation was refused because the comandas are no longer there.</summary>
public sealed record RespostaDoResultado(ResultadoDoFinanceiro Resultado, string? Motivo = null, ResultadoDeUmEvento? Evento = null, bool MesArquivado = false);

/// <summary>
/// The result of an event (F4-0363, ADR-041): what was launched in its window, the cover charge apart, minus the cost of what was sold and the costs of the event. Reads the comandas through their contract while
/// some of them are open, and freezes the window as soon as none is.
/// </summary>
public sealed class GestaoDoResultadoDoEvento(IUnitOfWork unitOfWork, EventosParaResultado eventos, ILeituraDeVendasDaJanela vendas, IVendasDaJanelaStore store, IDiaDoRelatorio dias, IAuditLog audit, IClock clock)
{
    public Task<RespostaDoResultado> LerAsync(IRequestContext request, Guid itemId, DateOnly? data, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var lido = await eventos.LerAsync(request, itemId, data, ct);
                return lido.Evento is { } evento
                    ? new RespostaDoResultado(ResultadoDoFinanceiro.Ok, null, await MontarAsync(request, evento, ct))
                    : new RespostaDoResultado(lido.Resultado, lido.Motivo);
            },
            cancellationToken);
    }

    /// <summary>Reads the comandas again (a launch that arrived late, from a device that was offline). Refused once the month is archived: the frozen figures are all that is left.</summary>
    public Task<RespostaDoResultado> RecalcularAsync(IRequestContext request, Guid itemId, DateOnly? data, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (org, unidade) = (request.Organization.OrganizationId, request.Organization.UnitId);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var lido = await eventos.LerAsync(request, itemId, data, ct);
                if (lido.Evento is not { } evento)
                {
                    return new RespostaDoResultado(lido.Resultado, lido.Motivo);
                }

                var janela = Janela(evento.Horario, evento.Fuso);
                if (await ArquivadoAsync(request.Organization, janela, ct))
                {
                    return new RespostaDoResultado(ResultadoDoFinanceiro.Ok, MesArquivado: true);
                }

                var antes = await store.AcharAsync(org, unidade, janela, ct);
                if (antes is not null)
                {
                    await store.RemoverAsync(org, unidade, janela, ct);
                }

                var depois = await MontarAsync(request, evento, ct);
                await audit.RecordAsync(
                    request,
                    new AuditEntry
                    {
                        Action = ResultadoDoEventoAuditActions.Recalcular,
                        ObjectType = "calendario_item",
                        ObjectId = itemId.ToString("D"),
                        Before = antes is null ? null : new JsonObject { ["vendasCentavos"] = antes.Produtos.Sum(p => p.LiquidoCentavos) },
                        After = new JsonObject { ["dataOcorrencia"] = data?.ToString("O", CultureInfo.InvariantCulture), ["vendasCentavos"] = depois.Vendas?.TotalCentavos },
                    },
                    ct);
                return new RespostaDoResultado(ResultadoDoFinanceiro.Ok, null, depois);
            },
            cancellationToken);
    }

    /// <summary>Before the comandas of a month leave the database, freezes the window of every event of the unit that ended, opened by anyone or not. A comanda still open so long after no longer holds it.</summary>
    public async Task CongelarDoMesAsync(OrganizationContext unidade, DateOnly mes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(unidade);

        // An event around midnight may belong to the operating day of the month before.
        var (fuso, horarios) = await eventos.HorariosAsync(unidade, mes.AddDays(-1), mes.AddMonths(1), cancellationToken);
        foreach (var janela in horarios.Select(h => Janela(h, fuso)).Where(j => j.Ate <= clock.UtcNow))
        {
            _ = await unitOfWork.ExecuteAsync(
                unidade,
                async ct =>
                {
                    if (await store.AcharAsync(unidade.OrganizationId, unidade.UnitId, janela, ct) is null)
                    {
                        var lidas = await vendas.LerAsync(unidade.OrganizationId, unidade.UnitId, janela.Desde, janela.Ate, ct);
                        if (!await ArquivadoAsync(unidade, janela, ct))
                        {
                            await CongelarAsync(unidade, null, janela, lidas, ct);
                        }
                    }

                    return true;
                },
                cancellationToken);
        }
    }

    private static JanelaDoEvento Janela(HorarioDoEvento h, TimeZoneInfo fuso) => JanelaDoEvento.De(h.Dia, h.Inicio, h.Fim, fuso);

    private static List<ProdutoDaJanela> Produtos(VendasDaJanela v) => [.. v.Produtos.Select(p => new ProdutoDaJanela(p.ProdutoId, p.ProdutoNome, p.Quantidade, p.LiquidoCentavos, p.CustoCentavos, p.CustoCompleto))];

    private async Task<ResultadoDeUmEvento> MontarAsync(IRequestContext request, EventoParaResultado evento, CancellationToken ct)
    {
        var (org, unidade) = (request.Organization.OrganizationId, request.Organization.UnitId);
        var janela = Janela(evento.Horario, evento.Fuso);
        var custos = RegrasDoResultadoDoEvento.Custos([.. evento.Custos.Select(c => (c.PrevistoCentavos, c.RealCentavos))]);
        var agora = clock.UtcNow;
        if (agora < janela.Desde)
        {
            return new ResultadoDeUmEvento(EstadoDoResultado.NaoComecou, null, custos, null, 0, 0, evento.NaMesmaHora, false);
        }

        if (await store.AcharAsync(org, unidade, janela, ct) is { } congeladas)
        {
            return Com(EstadoDoResultado.Fechado, congeladas.Produtos, congeladas.Comandas, 0, !await ArquivadoAsync(request.Organization, janela, ct));
        }

        // The archive is asked AFTER the comandas were read: it marks the month before the first row leaves, so a "no" here means the read was whole.
        var lidas = await vendas.LerAsync(org, unidade, janela.Desde, janela.Ate, ct);
        if (await ArquivadoAsync(request.Organization, janela, ct))
        {
            return new ResultadoDeUmEvento(EstadoDoResultado.MesArquivado, null, custos, null, 0, 0, evento.NaMesmaHora, false);
        }

        var fechado = agora >= janela.Ate && lidas.ComandasAbertas == 0;
        if (fechado)
        {
            await CongelarAsync(request.Organization, request, janela, lidas, ct);
        }

        return Com(fechado ? EstadoDoResultado.Fechado : EstadoDoResultado.Provisorio, Produtos(lidas), lidas.Comandas, lidas.ComandasAbertas, fechado);

        ResultadoDeUmEvento Com(EstadoDoResultado estado, IReadOnlyCollection<ProdutoDaJanela> produtos, int comandas, int abertas, bool podeRecalcular)
        {
            var vendido = RegrasDoResultadoDoEvento.Vendas(produtos, evento.CouvertProdutoId);
            return new ResultadoDeUmEvento(estado, vendido, custos, RegrasDoResultadoDoEvento.Resultado(vendido, custos), comandas, abertas, evento.NaMesmaHora, podeRecalcular);
        }
    }

    private async Task CongelarAsync(OrganizationContext unidade, IRequestContext? request, JanelaDoEvento janela, VendasDaJanela lidas, CancellationToken ct)
    {
        if (!await store.CongelarAsync(unidade.OrganizationId, unidade.UnitId, janela, new VendasCongeladas(lidas.Comandas, Produtos(lidas), clock.UtcNow), ct))
        {
            return;
        }

        var entrada = new AuditEntry
        {
            Action = ResultadoDoEventoAuditActions.Congelar,
            ObjectType = "vendas_janela",
            ObjectId = unidade.UnitId.ToString("D"),
            After = new JsonObject
            {
                ["desde"] = janela.Desde.ToString("O", CultureInfo.InvariantCulture),
                ["ate"] = janela.Ate.ToString("O", CultureInfo.InvariantCulture),
                ["comandas"] = lidas.Comandas,
                ["vendasCentavos"] = lidas.Produtos.Sum(p => p.LiquidoCentavos),
            },
        };
        await (request is null ? audit.RecordAsync(unidade, entrada, ct) : audit.RecordAsync(request, entrada, ct));
    }

    /// <summary>The comandas are archived by the month of their operating day.</summary>
    private async Task<bool> ArquivadoAsync(OrganizationContext unidade, JanelaDoEvento janela, CancellationToken ct)
    {
        var classificador = await dias.ClassificadorAsync(unidade, janela.Desde, janela.Ate, ct);
        return await store.ArquivadoAsync(unidade.OrganizationId, [.. new[] { janela.Desde, janela.Ate }.Select(i => RegrasDeAgregados.MesDe(classificador.DoInstante(i))).Distinct()], ct);
    }
}
