using System.Globalization;
using System.Text.Json.Nodes;
using Flow4Tech.Comandas.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Pagamentos.Application;
using Flow4Tech.Relatorios.Domain;

namespace Flow4Tech.Relatorios.Application;

/// <summary>Which file of the export: the comandas of the period or the payments and refunds of the period.</summary>
public static class PartesDaExportacaoDeVendas
{
    public const string Comandas = "comandas";

    public const string Pagamentos = "pagamentos";
}

public enum ResultadoDaExportacaoDeVendas
{
    Ok,

    /// <summary>Unknown file, or a period that is backwards or longer than the limit.</summary>
    Invalido,

    /// <summary>The caller may not see the sales (the export permission alone is not enough).</summary>
    Negado,

    /// <summary>The period holds more rows than one file may carry: narrow it. Nothing is cut.</summary>
    ExcedeOLimite,
}

/// <summary>Thrown inside the unit of work when the period holds more rows than one file may carry, so the audit record rolls back with it.</summary>
public sealed class ExportacaoGrandeDemaisException : InvalidOperationException
{
    public ExportacaoGrandeDemaisException()
        : base("The period holds more rows than one export file may carry.")
    {
    }

    public ExportacaoGrandeDemaisException(string message)
        : base(message)
    {
    }

    public ExportacaoGrandeDemaisException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

public sealed record RespostaDaExportacaoDeVendas(ResultadoDaExportacaoDeVendas Resultado, ArquivoCsv? Arquivo = null);

/// <summary>
/// The sales of a period as two CSV files (F4-0256), for typing them again into the old system if the house has to go back: the comandas (with the bill: consumption, discount, service charge, total) and the
/// payments, refunds and credit settlements (method, applied, tip). Read from the records themselves (comandas, items, discounts, payments, refunds, credit history) through the public contracts of the
/// Comandas and Pagamentos modules, never from the outbox or the read model, so a late or parked event, or a pruned outbox, changes nothing. The unit is the session's ACTIVE one. Only what is needed to type a
/// sale again: comanda number, operating day, UTC instants, method, cents and the staff names; never a customer (a credit settlement says how much came in, not whose debt it paid) and never the free-text
/// reason of a refund. Each file ends with totals that are the sums of its own lines; the payments file totals equal the sales report of the same days.
/// </summary>
public sealed class ExportacaoDeVendasDoPeriodo(IUnitOfWork unitOfWork, ILeituraDeComandasDoPeriodo leituraDeComandas, ILeituraDePagamentosDoPeriodo leituraDePagamentos, IDiaDoRelatorio dias, IPermissaoDeRelatorios permissoes, INomesDeContas nomes, IAuditLog audit, IClock clock)
{
    /// <summary>The events of an operating day lie within a day and a half of its calendar date for any time zone and rollover, so two days either side is safe.</summary>
    private const int FolgaEmDias = 2;

    private const string Pagamento = "pagamento";

    private const string Estorno = "estorno";

    private const string RecebimentoDeFiado = "recebimento-fiado";

    /// <summary>
    /// Needs <c>relatorio:exportar</c> (the route) AND <c>relatorio:ver-vendas</c> (here). The audit record is written FIRST in the same unit of work; if a read fails or the period is too big the record rolls
    /// back, so only a delivered export is on the trail.
    /// </summary>
    public Task<RespostaDaExportacaoDeVendas> ExportarAsync(IRequestContext request, string? parte, DateOnly? de, DateOnly? ate, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ExecutarAsync(request, parte, de, ate, cancellationToken);
    }

    private async Task<RespostaDaExportacaoDeVendas> ExecutarAsync(IRequestContext request, string? parte, DateOnly? de, DateOnly? ate, CancellationToken cancellationToken)
    {
        try
        {
            return await unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (parte is not (PartesDaExportacaoDeVendas.Comandas or PartesDaExportacaoDeVendas.Pagamentos))
                {
                    return new RespostaDaExportacaoDeVendas(ResultadoDaExportacaoDeVendas.Invalido);
                }

                if (!await permissoes.PodeAsync(request, RelatoriosPermissions.VerVendas, ct))
                {
                    return new RespostaDaExportacaoDeVendas(ResultadoDaExportacaoDeVendas.Negado);
                }

                var hoje = await dias.DoInstanteAsync(request.Organization, clock.UtcNow, ct);
                var inicio = de ?? ate ?? hoje;
                var fim = ate ?? inicio;
                if (!RegrasDeRelatorio.PeriodoDeExportacaoValido(inicio, fim))
                {
                    return new RespostaDaExportacaoDeVendas(ResultadoDaExportacaoDeVendas.Invalido);
                }

                var unidade = request.Organization.UnitId;
                var depois = new JsonObject { ["relatorio"] = "vendas-do-periodo-" + parte, ["de"] = inicio.ToString("O", CultureInfo.InvariantCulture), ["ate"] = fim.ToString("O", CultureInfo.InvariantCulture), ["unidadeId"] = unidade.ToString("D") };
                await audit.RecordAsync(request, new AuditEntry { Action = RelatoriosAuditActions.Exportar, ObjectType = "relatorio", ObjectId = request.Organization.OrganizationId.ToString("D"), After = depois }, ct);
                var contas = await nomes.ListarAsync(request.Organization, ct);
                var desde = new DateTimeOffset(inicio.AddDays(-FolgaEmDias).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
                var ateInstante = new DateTimeOffset(fim.AddDays(FolgaEmDias + 1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
                var classificador = await dias.ClassificadorAsync(request.Organization, desde, ateInstante, ct);
                var csv = parte == PartesDaExportacaoDeVendas.Comandas
                    ? await CsvDeComandasAsync(request.Organization, (inicio, fim, desde, ateInstante), classificador, contas, ct)
                    : await CsvDePagamentosAsync(request.Organization, (inicio, fim, desde, ateInstante), classificador, contas, ct);
                return new RespostaDaExportacaoDeVendas(ResultadoDaExportacaoDeVendas.Ok, new ArquivoCsv(string.Create(CultureInfo.InvariantCulture, $"{parte}_{inicio:yyyy-MM-dd}_{fim:yyyy-MM-dd}.csv"), csv));
            },
            cancellationToken);
        }
        catch (ExportacaoGrandeDemaisException)
        {
            // The unit of work rolled back with the exception, and the audit record with it: nothing was delivered.
            return new RespostaDaExportacaoDeVendas(ResultadoDaExportacaoDeVendas.ExcedeOLimite);
        }
    }

    private async Task<string> CsvDeComandasAsync(OrganizationContext org, (DateOnly De, DateOnly Ate, DateTimeOffset Desde, DateTimeOffset AteInstante) janela, IClassificadorDeDia classificador, IReadOnlyDictionary<Guid, string> contas, CancellationToken ct)
    {
        var todas = await leituraDeComandas.EncerradasAsync(org.OrganizationId, org.UnitId, janela.Desde, janela.AteInstante, RegrasDeRelatorio.MaximoDeLinhasDaExportacao + 1, ct);
        if (todas.Count > RegrasDeRelatorio.MaximoDeLinhasDaExportacao)
        {
            throw new ExportacaoGrandeDemaisException();
        }

        // A comanda lands on the operating day it CLOSED, as the sales report puts it (an open one, on the day it opened).
        var doPeriodo = todas.Select(c => (Dia: classificador.DoInstante(c.EncerradaEm ?? c.AbertaEm), Comanda: c)).Where(x => x.Dia >= janela.De && x.Dia <= janela.Ate).OrderBy(x => x.Dia).ThenBy(x => x.Comanda.EncerradaEm ?? x.Comanda.AbertaEm).ThenBy(x => x.Comanda.Numero).ToList();
        List<IReadOnlyList<string>> linhas = [["Comanda", "Estado", "Dia operacional", "Aberta em (UTC)", "Encerrada em (UTC)", "Garcom", "Consumo", "Desconto", "Taxa de servico", "Total"]];
        foreach (var (dia, c) in doPeriodo)
        {
            var fechada = c.Estado == "fechada";
            linhas.Add(
            [
                CsvDeRelatorio.Numero(c.Numero),
                CsvDeRelatorio.Texto(c.Estado),
                Dia(dia),
                Instante(c.AbertaEm),
                Instante(c.EncerradaEm),
                Nome(contas, c.GarcomId),
                fechada ? CsvDeRelatorio.Dinheiro(c.ConsumoCentavos) : "",
                fechada ? CsvDeRelatorio.Dinheiro(c.DescontoCentavos) : "",
                fechada ? CsvDeRelatorio.Dinheiro(c.TaxaServicoCentavos) : "",
                fechada ? CsvDeRelatorio.Dinheiro(c.TotalCentavos) : "",
            ]);
        }

        // The total is the sum of the closed lines above; cancelled and merged comandas carry no money.
        var fechadas = doPeriodo.Where(x => x.Comanda.Estado == "fechada").Select(x => x.Comanda).ToList();
        linhas.Add(["Total", $"{CsvDeRelatorio.Numero(fechadas.Count)} fechadas", "", "", "", "", CsvDeRelatorio.Dinheiro(fechadas.Sum(c => c.ConsumoCentavos)), CsvDeRelatorio.Dinheiro(fechadas.Sum(c => c.DescontoCentavos)), CsvDeRelatorio.Dinheiro(fechadas.Sum(c => c.TaxaServicoCentavos)), CsvDeRelatorio.Dinheiro(fechadas.Sum(c => c.TotalCentavos))]);
        return CsvDeRelatorio.Documento(linhas);
    }

    private sealed record Movimento(string Tipo, DateOnly Dia, DateTimeOffset Quando, Guid Id, Guid? ComandaId, string Metodo, long Recebido, long Aplicado, long Troco, long Gorjeta, Guid Operador);

    private async Task<string> CsvDePagamentosAsync(OrganizationContext org, (DateOnly De, DateOnly Ate, DateTimeOffset Desde, DateTimeOffset AteInstante) janela, IClassificadorDeDia classificador, IReadOnlyDictionary<Guid, string> contas, CancellationToken ct)
    {
        var lidos = await leituraDePagamentos.ListarAsync(org.OrganizationId, org.UnitId, janela.Desde, janela.AteInstante, RegrasDeRelatorio.MaximoDeLinhasDaExportacao + 1, ct);
        if (lidos.Total > RegrasDeRelatorio.MaximoDeLinhasDaExportacao)
        {
            throw new ExportacaoGrandeDemaisException();
        }

        // Each movement lands on the operating day it HAPPENED (a refund of yesterday's payment is today's), exactly as the sales report puts it.
        var movimentos = lidos.Pagamentos.Select(p => new Movimento(Pagamento, classificador.DoInstante(p.RegistradoEm), p.RegistradoEm, p.Id, p.ComandaId, p.Metodo, p.RecebidoCentavos, p.AplicadoCentavos, p.TrocoCentavos, p.GorjetaCentavos, p.OperadorId))
            .Concat(lidos.Estornos.Select(e => new Movimento(Estorno, classificador.DoInstante(e.RegistradoEm), e.RegistradoEm, e.Id, e.ComandaId, e.Metodo, 0, e.ValorCentavos, 0, 0, e.OperadorId)))
            .Concat(lidos.Recebimentos.Select(r => new Movimento(RecebimentoDeFiado, classificador.DoInstante(r.RegistradoEm), r.RegistradoEm, r.Id, null, r.Metodo, r.ValorCentavos, 0, 0, 0, r.OperadorId)))
            .Where(m => m.Dia >= janela.De && m.Dia <= janela.Ate)
            .OrderBy(m => m.Quando).ThenBy(m => m.Tipo, StringComparer.Ordinal).ThenBy(m => m.Id)
            .ToList();
        var comandas = await leituraDeComandas.NumerosAsync(org.OrganizationId, org.UnitId, [.. movimentos.Where(m => m.ComandaId is not null).Select(m => m.ComandaId!.Value).Distinct()], ct);

        List<IReadOnlyList<string>> linhas = [["Tipo", "Dia operacional", "Quando (UTC)", "Comanda", "Comanda aberta no dia", "Metodo", "Recebido", "Aplicado", "Troco", "Gorjeta", "Operador"]];
        foreach (var m in movimentos)
        {
            var comanda = m.ComandaId is { } id && comandas.TryGetValue(id, out var n) ? n : null;
            var devolucao = m.Tipo == Estorno;
            var fiado = m.Tipo == RecebimentoDeFiado;
            linhas.Add(
            [
                m.Tipo,
                Dia(m.Dia),
                Instante(m.Quando),
                comanda is null ? "" : CsvDeRelatorio.Numero(comanda.Numero),
                comanda is null ? "" : Dia(comanda.DiaDeAbertura),
                CsvDeRelatorio.Texto(m.Metodo),
                devolucao ? "" : CsvDeRelatorio.Dinheiro(m.Recebido),
                fiado ? "" : CsvDeRelatorio.Dinheiro(m.Aplicado),
                devolucao || fiado ? "" : CsvDeRelatorio.Dinheiro(m.Troco),
                devolucao || fiado ? "" : CsvDeRelatorio.Dinheiro(m.Gorjeta),
                Nome(contas, m.Operador),
            ]);
        }

        // Totals are sums of the lines above. "Liquido" (applied minus refunded) and its tip are what the sales report of the same days shows; the per-method lines are the same figures split by method.
        // Credit settlements are money that came in against old sales: they are NOT in "Liquido" and have their own lines.
        var pagamentos = movimentos.Where(m => m.Tipo == Pagamento).ToList();
        var estornos = movimentos.Where(m => m.Tipo == Estorno).ToList();
        var recebimentos = movimentos.Where(m => m.Tipo == RecebimentoDeFiado).ToList();
        var vendas = movimentos.Where(m => m.Tipo != RecebimentoDeFiado).ToList();
        linhas.Add(["Total pagamentos", "", "", "", "", "", CsvDeRelatorio.Dinheiro(pagamentos.Sum(p => p.Recebido)), CsvDeRelatorio.Dinheiro(pagamentos.Sum(p => p.Aplicado)), CsvDeRelatorio.Dinheiro(pagamentos.Sum(p => p.Troco)), CsvDeRelatorio.Dinheiro(pagamentos.Sum(p => p.Gorjeta)), ""]);
        linhas.Add(["Total estornos", "", "", "", "", "", "", CsvDeRelatorio.Dinheiro(estornos.Sum(p => p.Aplicado)), "", "", ""]);
        linhas.Add(["Liquido", "", "", "", "", "", "", CsvDeRelatorio.Dinheiro(vendas.Sum(x => x.Aplicado)), "", CsvDeRelatorio.Dinheiro(pagamentos.Sum(p => p.Gorjeta)), ""]);
        foreach (var grupo in vendas.GroupBy(x => x.Metodo, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            linhas.Add(["Liquido por metodo", "", "", "", "", CsvDeRelatorio.Texto(grupo.Key), "", CsvDeRelatorio.Dinheiro(grupo.Sum(x => x.Aplicado)), "", CsvDeRelatorio.Dinheiro(grupo.Where(x => x.Tipo == Pagamento).Sum(x => x.Gorjeta)), ""]);
        }

        linhas.Add(["Total recebimentos de fiado", "", "", "", "", "", CsvDeRelatorio.Dinheiro(recebimentos.Sum(r => r.Recebido)), "", "", "", ""]);
        foreach (var grupo in recebimentos.GroupBy(x => x.Metodo, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            linhas.Add(["Recebimentos de fiado por metodo", "", "", "", "", CsvDeRelatorio.Texto(grupo.Key), CsvDeRelatorio.Dinheiro(grupo.Sum(x => x.Recebido)), "", "", "", ""]);
        }

        return CsvDeRelatorio.Documento(linhas);
    }

    private static string Dia(DateOnly dia) => dia.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Instante(DateTimeOffset? instante) => instante is { } i ? i.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture) : "";

    private static string Nome(IReadOnlyDictionary<Guid, string> contas, Guid? id) => id is { } g && contas.TryGetValue(g, out var nome) ? CsvDeRelatorio.Texto(nome) : "";
}
