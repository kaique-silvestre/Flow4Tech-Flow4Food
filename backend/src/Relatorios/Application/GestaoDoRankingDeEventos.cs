using System.Globalization;
using System.Text.Json.Nodes;
using Flow4Tech.Calendario.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Relatorios.Domain;

namespace Flow4Tech.Relatorios.Application;

/// <summary>
/// The events of a period of the active unit that have a money side, by act, by kind and one by one. <c>Provisorios</c>: left out because they are going on or have an open comanda. <c>SemVendas</c>: left out because
/// the month was archived before their sales were kept.
/// </summary>
public sealed record RankingDeEventos(DateOnly De, DateOnly Ate, IReadOnlyList<LinhaDoRanking> PorAtracao, IReadOnlyList<LinhaDoRanking> PorTipo, IReadOnlyList<EventoDoRanking> Eventos, int Provisorios, int SemVendas);

public sealed record RespostaDoRanking(ResultadoDoRelatorio Resultado, RankingDeEventos? Ranking = null);

/// <summary>Who to call again (F4-0364): the same result as the tab of each event, side by side. The route asked for <c>evento:ver-resultado</c>; the CSV also needs <c>relatorio:exportar</c>.</summary>
public sealed class GestaoDoRankingDeEventos(IUnitOfWork unitOfWork, EventosParaResultado eventos, JanelasDeVenda janelas, IVendasDaJanelaStore store, IDiaDoRelatorio dias, IPermissaoDeRelatorios permissoes, IAuditLog audit, IClock clock)
{
    /// <summary>The name of the report in the audit and in the file.</summary>
    private const string Nome = "ranking-de-eventos";

    /// <summary>Without dates, the last <see cref="RegrasDoRanking.DiasPadrao"/> days.</summary>
    public Task<RespostaDoRanking> LerAsync(IRequestContext request, DateOnly? de, DateOnly? ate, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct => await PeriodoAsync(request, de, ate, ct) is { } p
                ? new RespostaDoRanking(ResultadoDoRelatorio.Ok, await MontarAsync(request, p.De, p.Ate, ct))
                : new RespostaDoRanking(ResultadoDoRelatorio.Invalido),
            cancellationToken);
    }

    public Task<RespostaDeExportacao> ExportarAsync(IRequestContext request, DateOnly? de, DateOnly? ate, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (!await permissoes.PodeAsync(request, EventoPermissions.VerResultado, ct))
                {
                    return new RespostaDeExportacao(ResultadoDoRelatorio.Negado);
                }

                if (await PeriodoAsync(request, de, ate, ct) is not { } p)
                {
                    return new RespostaDeExportacao(ResultadoDoRelatorio.Invalido);
                }

                await audit.RecordAsync(
                    request,
                    new AuditEntry
                    {
                        Action = RelatoriosAuditActions.Exportar,
                        ObjectType = "relatorio",
                        ObjectId = request.Organization.OrganizationId.ToString("D"),
                        After = new JsonObject { ["relatorio"] = Nome, ["de"] = p.De.ToString("O", CultureInfo.InvariantCulture), ["ate"] = p.Ate.ToString("O", CultureInfo.InvariantCulture), ["unidadeId"] = request.Organization.UnitId.ToString("D") },
                    },
                    ct);
                var csv = Csv(await MontarAsync(request, p.De, p.Ate, ct));
                return new RespostaDeExportacao(ResultadoDoRelatorio.Ok, new ArquivoCsv(string.Create(CultureInfo.InvariantCulture, $"{Nome}_{p.De:yyyy-MM-dd}_{p.Ate:yyyy-MM-dd}.csv"), csv));
            },
            cancellationToken);
    }

    private async Task<(DateOnly De, DateOnly Ate)?> PeriodoAsync(IRequestContext request, DateOnly? de, DateOnly? ate, CancellationToken ct)
    {
        var fim = ate ?? await dias.DoInstanteAsync(request.Organization, clock.UtcNow, ct);
        var inicio = de ?? DateOnly.FromDayNumber(Math.Max(0, fim.DayNumber - RegrasDoRanking.DiasPadrao + 1));
        return RegrasDoRanking.PeriodoValido(inicio, fim) ? (inicio, fim) : null;
    }

    private async Task<RankingDeEventos> MontarAsync(IRequestContext request, DateOnly de, DateOnly ate, CancellationToken ct)
    {
        var unidade = request.Organization;
        var (fuso, lidos) = await eventos.ListarAsync(request, de, ate, ct);
        var comecados = lidos.Select(e => (Evento: e, Janela: GestaoDoResultadoDoEvento.Janela(e.Horario, fuso))).Where(x => x.Janela.Desde <= clock.UtcNow).ToList();
        List<EventoDoRanking> finais = [];
        var (provisorios, semVendas) = (0, 0);
        if (comecados.Count > 0)
        {
            var (primeiro, ultimo) = (comecados.Min(x => x.Janela.Desde), comecados.Max(x => x.Janela.Ate));
            var classificador = await dias.ClassificadorAsync(unidade, primeiro, ultimo, ct);
            var congeladas = await store.ListarAsync(unidade.OrganizationId, unidade.UnitId, primeiro, ultimo, ct);
            foreach (var (evento, janela) in comecados)
            {
                var lida = congeladas.TryGetValue(janela, out var c)
                    ? new LeituraDaJanela(c.Produtos, true, c.Comandas, 0)
                    : await janelas.LerAsync(unidade, request, janela, classificador, true, ct);
                if (lida is { Final: true, Produtos: { } produtos })
                {
                    finais.Add(Montar(evento, produtos));
                }
                else if (lida.Produtos is null)
                {
                    semVendas++;
                }
                else
                {
                    provisorios++;
                }
            }
        }

        return new RankingDeEventos(
            de,
            ate,
            RegrasDoRanking.Agrupar(finais, e => e.Atracao),
            RegrasDoRanking.Agrupar(finais, e => e.Tipo),
            [.. finais.OrderByDescending(e => e.ResultadoCentavos).ThenByDescending(e => e.Dia).ThenBy(e => e.ItemId)],
            provisorios,
            semVendas);
    }

    private static EventoDoRanking Montar(EventoDoPeriodo e, IReadOnlyList<ProdutoDaJanela> produtos)
    {
        var vendas = RegrasDoResultadoDoEvento.Vendas(produtos, e.CouvertProdutoId);
        var custos = RegrasDoResultadoDoEvento.Custos([.. e.Custos.Select(c => (c.PrevistoCentavos, c.RealCentavos))]);
        return new EventoDoRanking(
            e.ItemId,
            e.Horario.Dia,
            e.Titulo,
            e.Tipo,
            e.Atracao,
            e.NaMesmaHora,
            vendas.TotalCentavos,
            vendas.CustoDoVendidoCentavos,
            custos.ValorCentavos,
            RegrasDoResultadoDoEvento.Resultado(vendas, custos),
            vendas.ProdutosSemCusto > 0);
    }

    /// <summary>One table for the three views, told apart by the first column.</summary>
    private static string Csv(RankingDeEventos r) => CsvDeRelatorio.Documento(
    [
        ["Visao", "Nome", "Data", "Eventos", "Na mesma hora de outro", "Vendas", "Custo do vendido", "Custos do evento", "Resultado", "Vendas por evento", "Resultado por evento"],
        .. r.PorAtracao.Select(l => Linha("Atracao", l.Nome ?? "Sem atracao", l)),
        .. r.PorTipo.Select(l => Linha("Tipo", l.Nome ?? "Sem tipo", l)),
        .. r.Eventos.Select(e => Linha("Evento", e.Titulo, new LinhaDoRanking(null, 1, e.NaMesmaHora ? 1 : 0, e.VendasCentavos, e.CustoDoVendidoCentavos, e.CustosCentavos, e.ResultadoCentavos, e.VendasCentavos, e.ResultadoCentavos), e.Dia)),
    ]);

    private static string[] Linha(string visao, string nome, LinhaDoRanking l, DateOnly? dia = null) =>
    [
        visao, CsvDeRelatorio.Texto(nome), dia?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "", CsvDeRelatorio.Numero(l.Eventos), CsvDeRelatorio.Numero(l.NaMesmaHora),
        CsvDeRelatorio.Dinheiro(l.VendasCentavos), CsvDeRelatorio.Dinheiro(l.CustoDoVendidoCentavos), CsvDeRelatorio.Dinheiro(l.CustosCentavos), CsvDeRelatorio.Dinheiro(l.ResultadoCentavos),
        CsvDeRelatorio.Dinheiro(l.VendasMediaCentavos), CsvDeRelatorio.Dinheiro(l.ResultadoMedioCentavos),
    ];
}
