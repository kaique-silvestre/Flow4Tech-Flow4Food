using System.Globalization;
using System.Text.Json.Nodes;
using Flow4Tech.Cozinha.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Relatorios.Domain;

namespace Flow4Tech.Relatorios.Application;

/// <summary>The times of one station. <c>PracaId</c> and <c>Nome</c> are null for what was sent while the unit had no station.</summary>
public sealed record TemposDaPraca(Guid? PracaId, string? Nome, ResumoDeTempos Tempos);

public sealed record TemposDoProduto(Guid ProdutoId, string Nome, ResumoDeTempos Tempos);

/// <summary>The orders sent within one hour (0-23) of the unit's wall clock.</summary>
public sealed record TemposDaHora(int Hora, ResumoDeTempos Tempos);

/// <summary>
/// How long the kitchen and the bar took in a period of operating days of the active unit. <c>AlvosMinutos</c>: the target times in force along it (more than one when it was changed). In <c>Total</c>, <c>Pracas</c> and <c>Horas</c>
/// the share within the target counts orders; in <c>Produtos</c>, items. <c>Horas</c> follow the operating day (after midnight comes last), <c>Pracas</c> and <c>Produtos</c> go from the slowest to the fastest.
/// </summary>
public sealed record TemposDaCozinha(DateOnly De, DateOnly Ate, Guid UnidadeId, IReadOnlyList<int> AlvosMinutos, ResumoDeTempos Total, IReadOnlyList<TemposDaPraca> Pracas, IReadOnlyList<TemposDoProduto> Produtos, IReadOnlyList<TemposDaHora> Horas);

public sealed record RespostaDosTempos(ResultadoDoRelatorio Resultado, TemposDaCozinha? Relatorio = null);

/// <summary>The report of kitchen times (F4-0333), over the contract of the kitchen. The route asked for <c>relatorio:ver-cozinha</c>; the CSV also needs <c>relatorio:exportar</c>.</summary>
public sealed class GestaoDosTemposDaCozinha(IUnitOfWork unitOfWork, IConsultaDeTemposDePreparo cozinha, IDiaDoRelatorio dias, IPermissaoDeRelatorios permissoes, IAuditLog audit, IClock clock)
{
    /// <summary>An operating day lies within a day and a half of its calendar date for any time zone and rollover, so two days either side is safe.</summary>
    private const int FolgaEmDias = 2;

    public Task<RespostaDosTempos> LerAsync(IRequestContext request, DateOnly? de, DateOnly? ate, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct => await PeriodoAsync(request, de, ate, ct) is { } p
                ? new RespostaDosTempos(ResultadoDoRelatorio.Ok, await MontarAsync(request.Organization, p.De, p.Ate, ct))
                : new RespostaDosTempos(ResultadoDoRelatorio.Invalido),
            cancellationToken);
    }

    /// <summary>The report as CSV. The audit record is written first, because the read leaves the transaction read-only; if the read fails it rolls back with it.</summary>
    public Task<RespostaDeExportacao> ExportarAsync(IRequestContext request, DateOnly? de, DateOnly? ate, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (!await permissoes.PodeAsync(request, RelatoriosPermissions.VerCozinha, ct))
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
                        After = new JsonObject { ["relatorio"] = RelatoriosExportaveis.TemposDaCozinha, ["de"] = p.De.ToString("O", CultureInfo.InvariantCulture), ["ate"] = p.Ate.ToString("O", CultureInfo.InvariantCulture), ["unidadeId"] = request.Organization.UnitId.ToString("D") },
                    },
                    ct);
                var csv = Csv(await MontarAsync(request.Organization, p.De, p.Ate, ct));
                return new RespostaDeExportacao(ResultadoDoRelatorio.Ok, new ArquivoCsv(string.Create(CultureInfo.InvariantCulture, $"{RelatoriosExportaveis.TemposDaCozinha}_{p.De:yyyy-MM-dd}_{p.Ate:yyyy-MM-dd}.csv"), csv));
            },
            cancellationToken);
    }

    private async Task<(DateOnly De, DateOnly Ate)?> PeriodoAsync(IRequestContext request, DateOnly? de, DateOnly? ate, CancellationToken ct)
    {
        var inicio = de ?? ate ?? await dias.DoInstanteAsync(request.Organization, clock.UtcNow, ct);
        var fim = ate ?? inicio;
        return RegrasDeTemposDaCozinha.PeriodoValido(inicio, fim) ? (inicio, fim) : null;
    }

    private async Task<TemposDaCozinha> MontarAsync(OrganizationContext organization, DateOnly de, DateOnly ate, CancellationToken ct)
    {
        var desde = Meianoite(de.AddDays(-FolgaEmDias));
        var antesDe = Meianoite(ate.AddDays(FolgaEmDias + 1));
        var classificador = await dias.ClassificadorAsync(organization, desde, antesDe, ct);
        var lidos = await cozinha.LerAsync(organization, desde, antesDe, ct);
        var itens = lidos.Itens
            .Select(i => (Item: i, Dia: classificador.DoInstante(i.EnviadoEm)))
            .Where(x => x.Dia >= de && x.Dia <= ate)
            .Select(x => (x.Item, x.Dia, Local: classificador.HoraLocal(x.Item.EnviadoEm), Medida: Medir(x.Item)))
            .ToList();

        return new TemposDaCozinha(
            de,
            ate,
            organization.UnitId,
            [.. itens.Select(x => x.Item.AlvoMinutos).Distinct().Order()],
            RegrasDeTemposDaCozinha.Resumir([.. itens.Select(x => x.Medida)], porPedido: true),
            [.. itens.GroupBy(x => x.Item.PracaId, x => x.Medida)
                .Select(g => new TemposDaPraca(g.Key, g.Key is { } praca ? lidos.Pracas[praca] : null, RegrasDeTemposDaCozinha.Resumir([.. g], porPedido: true)))
                .OrderByDescending(p => p.Tempos.Preparo?.MediaSegundos ?? -1).ThenBy(p => p.Nome, StringComparer.Ordinal).ThenBy(p => p.PracaId)],
            [.. itens.GroupBy(x => x.Item.ProdutoId, x => x.Medida)
                .Select(g => new TemposDoProduto(g.Key, lidos.Produtos[g.Key], RegrasDeTemposDaCozinha.Resumir([.. g], porPedido: false)))
                .OrderByDescending(p => p.Tempos.Preparo?.MediaSegundos ?? -1).ThenBy(p => p.Nome, StringComparer.Ordinal).ThenBy(p => p.ProdutoId)],
            [.. itens.GroupBy(x => x.Local.Hour)
                .OrderBy(g => g.Min(x => ((DateOnly.FromDateTime(x.Local).DayNumber - x.Dia.DayNumber) * 24) + x.Local.Hour))
                .Select(g => new TemposDaHora(g.Key, RegrasDeTemposDaCozinha.Resumir([.. g.Select(x => x.Medida)], porPedido: true)))]);
    }

    private static DateTimeOffset Meianoite(DateOnly dia) => new(dia.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

    private static MedidaDePreparo Medir(TempoDoItem i) => new(
        i.PedidoId,
        RegrasDeTemposDaCozinha.Segundos(i.EnviadoEm, i.IniciadoEm),
        RegrasDeTemposDaCozinha.Segundos(i.EnviadoEm, i.ProntoEm),
        RegrasDeTemposDaCozinha.Segundos(i.ProntoEm, i.EntregueEm),
        i.AlvoMinutos * 60L);

    /// <summary>One table for the three views, told apart by the first column; the times are in minutes.</summary>
    private static string Csv(TemposDaCozinha r)
    {
        List<IReadOnlyList<string>> linhas =
        [
            ["Visao", "Nome", "Pedidos", "Itens", "Espera media (min)", "Espera p90 (min)", "Ate ficar pronto media (min)", "Ate ficar pronto p90 (min)", "Pronto ate entregue media (min)", "Pronto ate entregue p90 (min)", "No tempo-alvo (%)", "Itens sem marcar pronto"],
            Linha("Total", "", r.Total),
            .. r.Pracas.Select(p => Linha("Praca", p.Nome ?? "Sem praca", p.Tempos)),
            .. r.Horas.Select(h => Linha("Horario", string.Create(CultureInfo.InvariantCulture, $"{h.Hora:00}h"), h.Tempos)),
            .. r.Produtos.Select(p => Linha("Produto", p.Nome, p.Tempos)),
        ];
        return CsvDeRelatorio.Documento(linhas);
    }

    private static string[] Linha(string visao, string nome, ResumoDeTempos t) =>
    [
        visao, CsvDeRelatorio.Texto(nome), CsvDeRelatorio.Numero(t.Pedidos), CsvDeRelatorio.Numero(t.Itens),
        Minutos(t.Espera?.MediaSegundos), Minutos(t.Espera?.P90Segundos), Minutos(t.Preparo?.MediaSegundos), Minutos(t.Preparo?.P90Segundos), Minutos(t.Entrega?.MediaSegundos), Minutos(t.Entrega?.P90Segundos),
        t.NoAlvoPontosBase is { } parte ? CsvDeRelatorio.Percentual(parte) : "", CsvDeRelatorio.Numero(t.SemPronto),
    ];

    private static string Minutos(long? segundos) => segundos is { } s ? CsvDeRelatorio.Minutos(s) : "";
}
