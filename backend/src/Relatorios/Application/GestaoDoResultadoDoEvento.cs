using System.Globalization;
using System.Text.Json.Nodes;
using Flow4Tech.Calendario.Application;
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

    /// <summary>Every frozen window that starts in [<paramref name="desde"/>, <paramref name="ate"/>), in one read.</summary>
    Task<IReadOnlyDictionary<JanelaDoEvento, VendasCongeladas>> ListarAsync(Guid organizationId, Guid unitId, DateTimeOffset desde, DateTimeOffset ate, CancellationToken cancellationToken);

    /// <summary>Which of these operating days closed at least one comanda. Answers for archived months too.</summary>
    Task<IReadOnlySet<DateOnly>> DiasComMovimentoAsync(Guid organizationId, Guid unitId, IReadOnlyCollection<DateOnly> dias, CancellationToken cancellationToken);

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
/// <see cref="EstadoDoResultado.MesArquivado"/>). The costs are always the ones of the event now: only what was sold is frozen. <paramref name="Comparacao"/> is null without enough ordinary dates to compare with.
/// </summary>
public sealed record ResultadoDeUmEvento(
    EstadoDoResultado Estado,
    VendasDoResultado? Vendas,
    CustosDoResultado Custos,
    long? ResultadoCentavos,
    int Comandas,
    int ComandasAbertas,
    IReadOnlyList<string> NaMesmaHora,
    bool PodeRecalcular,
    ComparacaoDoEvento? Comparacao,
    PontoDeEquilibrio Empate);

/// <summary><paramref name="MesArquivado"/>: a recalculation was refused because the comandas are no longer there.</summary>
public sealed record RespostaDoResultado(ResultadoDoFinanceiro Resultado, string? Motivo = null, ResultadoDeUmEvento? Evento = null, bool MesArquivado = false);

/// <summary>
/// The result of an event (F4-0363, ADR-041): what was launched in its window, the cover charge apart, minus the cost of what was sold and the costs of the event. Reads the comandas through their contract while
/// some of them are open, and freezes the window as soon as none is.
/// </summary>
public sealed class GestaoDoResultadoDoEvento(IUnitOfWork unitOfWork, EventosParaResultado eventos, JanelasDeVenda janelas, IVendasDaJanelaStore store, IDiaDoRelatorio dias, IAuditLog audit, IClock clock)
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
                if (await janelas.ArquivadaAsync(request.Organization, janela, await dias.ClassificadorAsync(request.Organization, janela.Desde, janela.Ate, ct), ct))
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

        // An event around midnight may belong to the operating day of the month before. The events of the weeks after are compared with ordinary dates of this month.
        var (de, ate) = (mes.AddDays(-1), mes.AddMonths(1));
        var (fuso, horarios) = await eventos.HorariosAsync(unidade, de, ate.AddDays(7 * RegrasDaComparacao.SemanasParaTras), cancellationToken);
        var comparaveis = await eventos.SemEventoAsync(unidade, [.. horarios.SelectMany(h => Candidatas(h, fuso)).Where(h => h.Dia >= de && h.Dia <= ate).Distinct()], cancellationToken);
        foreach (var janela in horarios.Where(h => h.Dia <= ate).Concat(comparaveis).Select(h => Janela(h, fuso)).Where(j => j.Ate <= clock.UtcNow).Distinct())
        {
            _ = await unitOfWork.ExecuteAsync(
                unidade,
                async ct =>
                {
                    await janelas.CongelarSeFaltaAsync(unidade, janela, await dias.ClassificadorAsync(unidade, janela.Desde, janela.Ate, ct), ct);
                    return true;
                },
                cancellationToken);
        }
    }

    internal static JanelaDoEvento Janela(HorarioDoEvento h, TimeZoneInfo fuso) => JanelaDoEvento.De(h.Dia, h.Inicio, h.Fim, fuso);

    private async Task<ResultadoDeUmEvento> MontarAsync(IRequestContext request, EventoParaResultado evento, CancellationToken ct)
    {
        var unidade = request.Organization;
        var janela = Janela(evento.Horario, evento.Fuso);
        var custos = RegrasDoResultadoDoEvento.Custos([.. evento.Custos.Select(c => (c.PrevistoCentavos, c.RealCentavos))]);
        if (clock.UtcNow < janela.Desde)
        {
            var antes = await ComparaveisAsync(unidade, evento.Horario, evento.Fuso, ct);
            return new ResultadoDeUmEvento(EstadoDoResultado.NaoComecou, null, custos, null, 0, 0, evento.NaMesmaHora, false, RegrasDaComparacao.Comparar(antes, evento.CouvertProdutoId), Empate(custos, null, antes));
        }

        var dia = await dias.ClassificadorAsync(unidade, janela.Desde, janela.Ate, ct);
        var lida = await janelas.LerAsync(unidade, request, janela, dia, true, ct);
        if (lida.Produtos is not { } produtos)
        {
            return new ResultadoDeUmEvento(EstadoDoResultado.MesArquivado, null, custos, null, 0, 0, evento.NaMesmaHora, false, null, new PontoDeEquilibrio(null, false));
        }

        var vendido = RegrasDoResultadoDoEvento.Vendas(produtos, evento.CouvertProdutoId);
        var resultado = RegrasDoResultadoDoEvento.Resultado(vendido, custos);
        var comuns = await ComparaveisAsync(unidade, evento.Horario, evento.Fuso, ct);
        var comparacao = RegrasDaComparacao.Comparar(comuns, evento.CouvertProdutoId);
        return new ResultadoDeUmEvento(
            lida.Final ? EstadoDoResultado.Fechado : EstadoDoResultado.Provisorio,
            vendido,
            custos,
            resultado,
            lida.Comandas,
            lida.ComandasAbertas,
            evento.NaMesmaHora,
            lida.Final && !await janelas.ArquivadaAsync(unidade, janela, dia, ct),
            lida.Final ? comparacao?.Com(vendido, resultado) : comparacao,
            Empate(custos, vendido, comuns));

        // What was sold in the event says the margin once something was; until then, the ordinary dates do, when there are enough of them.
        PontoDeEquilibrio Empate(CustosDoResultado c, VendasDoResultado? proprias, IReadOnlyList<DataComparavel> comparaveis) =>
            RegrasDaComparacao.Empate(c, proprias is { TotalCentavos: > 0 } ? proprias : RegrasDoResultadoDoEvento.Vendas([.. comparaveis.Count < RegrasDaComparacao.Minimo ? [] : comparaveis.SelectMany(d => d.Produtos)], evento.CouvertProdutoId));
    }

    /// <summary>
    /// The last dates of the same weekday, at the same hours, when the house opened and there was no event, the most recent first. The house opened when it closed some comanda on that operating day: a day off or
    /// a holiday says nothing about an ordinary night, but an open house that sold nothing in those hours does. Read live, never frozen here: only the archiving freezes them.
    /// </summary>
    private async Task<IReadOnlyList<DataComparavel>> ComparaveisAsync(OrganizationContext unidade, HorarioDoEvento horario, TimeZoneInfo fuso, CancellationToken ct)
    {
        var livres = await eventos.SemEventoAsync(unidade, Candidatas(horario, fuso), ct);
        if (livres.Count == 0)
        {
            return [];
        }

        var datas = livres.Select(h => (h.Dia, Janela: Janela(h, fuso))).OrderByDescending(d => d.Dia).ToList();
        var classificador = await dias.ClassificadorAsync(unidade, datas[^1].Janela.Desde, datas[0].Janela.Ate, ct);
        var abertos = await store.DiasComMovimentoAsync(unidade.OrganizationId, unidade.UnitId, [.. datas.Select(d => classificador.DoInstante(d.Janela.Desde))], ct);
        List<DataComparavel> comparaveis = [];
        foreach (var (dia, janela) in datas.Where(d => abertos.Contains(classificador.DoInstante(d.Janela.Desde))))
        {
            if ((await janelas.LerAsync(unidade, null, janela, classificador, false, ct)).Produtos is { } produtos)
            {
                comparaveis.Add(new DataComparavel(dia, produtos));
                if (comparaveis.Count == RegrasDaComparacao.Maximo)
                {
                    break;
                }
            }
        }

        return comparaveis;
    }

    private List<HorarioDoEvento> Candidatas(HorarioDoEvento h, TimeZoneInfo fuso) =>
        [.. RegrasDaComparacao.Candidatas(h.Dia, h.Inicio, h.Fim, fuso, clock.UtcNow).Select(d => h with { Dia = d })];
}
