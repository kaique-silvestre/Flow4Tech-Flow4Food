using System.Globalization;
using System.Text.Json;
using Flow4Tech.Comandas.Application;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Infrastructure.Outbox;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Pagamentos.Application;
using Flow4Tech.Relatorios.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Flow4Tech.Relatorios.Infrastructure;

/// <summary>EF context of the read model (schema owned by <c>0227_relatorios_base_de_leitura.sql</c>). It maps no entity: every statement is SQL kept visible, from a tenant transaction.</summary>
internal sealed class RelatoriosDbContext(TenantTransaction transaction) : TenantDbContext(transaction);

internal sealed class LinhaDeMetodo
{
    public string Metodo { get; set; } = "";

    public int Pagamentos { get; set; }

    public int Estornos { get; set; }

    public long Aplicado { get; set; }

    public long Estornado { get; set; }

    public long Gorjeta { get; set; }
}

internal sealed class LinhaDeOperador
{
    public Guid OperadorId { get; set; }

    public int Pagamentos { get; set; }

    public int Estornos { get; set; }

    public long Aplicado { get; set; }

    public long Estornado { get; set; }

    public long Gorjeta { get; set; }
}

internal sealed class ContagemDeComandas
{
    public int Fechadas { get; set; }

    public int Canceladas { get; set; }
}

internal sealed class LinhaDoHistorico
{
    public Guid ComandaId { get; set; }

    public Guid UnidadeId { get; set; }

    public int Numero { get; set; }

    public string Estado { get; set; } = "";

    public DateOnly Dia { get; set; }

    public Guid? GarcomId { get; set; }

    public Guid? EncerradaPor { get; set; }

    public long? Total { get; set; }

    public DateTimeOffset? AbertaEm { get; set; }

    public DateTimeOffset? EncerradaEm { get; set; }

    public string Metodos { get; set; } = "";
}

internal sealed class Contagem
{
    public int Total { get; set; }
}

/// <summary>
/// The read model on PostgreSQL. Reads touch ONLY the three <c>relatorio_*</c> tables (never <c>comandas</c> or <c>pagamentos</c>), so a heavy report cannot contend with the salão, and run in a read-only
/// transaction with a timeout. RLS filters by organization; no query names it.
/// </summary>
public sealed class PostgresRelatoriosStore : IRelatoriosStore
{
    public async Task<IReadOnlyList<VendasPorMetodo>> VendasPorMetodoAsync(Guid organizationId, FiltroDeVendas filtro, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        await using var context = await SomenteLeituraAsync(organizationId, cancellationToken);
        var (unidade, dia, operador, metodo) = (filtro.UnidadeId, filtro.Dia, filtro.OperadorId, filtro.Metodo);
        var linhas = await context.Database.SqlQuery<LinhaDeMetodo>(
            $"""
            SELECT metodo AS "Metodo", SUM(pagamentos)::int AS "Pagamentos", SUM(estornos)::int AS "Estornos", SUM(aplicado_centavos)::bigint AS "Aplicado", SUM(estornado_centavos)::bigint AS "Estornado", SUM(gorjeta_centavos)::bigint AS "Gorjeta"
            FROM relatorio_vendas_dia
            WHERE unidade_id = {unidade} AND dia = {dia} AND ({operador}::uuid IS NULL OR operador_id = {operador}::uuid) AND ({metodo}::text IS NULL OR metodo = {metodo}::text)
            GROUP BY metodo ORDER BY metodo
            """).ToListAsync(cancellationToken);
        return [.. linhas.Select(l => new VendasPorMetodo(l.Metodo, l.Pagamentos, l.Estornos, l.Aplicado, l.Estornado, l.Gorjeta))];
    }

    public async Task<IReadOnlyList<VendasPorOperador>> VendasPorOperadorAsync(Guid organizationId, FiltroDeVendas filtro, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        await using var context = await SomenteLeituraAsync(organizationId, cancellationToken);
        var (unidade, dia, operador, metodo) = (filtro.UnidadeId, filtro.Dia, filtro.OperadorId, filtro.Metodo);
        var linhas = await context.Database.SqlQuery<LinhaDeOperador>(
            $"""
            SELECT operador_id AS "OperadorId", SUM(pagamentos)::int AS "Pagamentos", SUM(estornos)::int AS "Estornos", SUM(aplicado_centavos)::bigint AS "Aplicado", SUM(estornado_centavos)::bigint AS "Estornado", SUM(gorjeta_centavos)::bigint AS "Gorjeta"
            FROM relatorio_vendas_dia
            WHERE unidade_id = {unidade} AND dia = {dia} AND ({operador}::uuid IS NULL OR operador_id = {operador}::uuid) AND ({metodo}::text IS NULL OR metodo = {metodo}::text)
            GROUP BY operador_id ORDER BY operador_id
            """).ToListAsync(cancellationToken);
        return [.. linhas.Select(l => new VendasPorOperador(l.OperadorId, l.Pagamentos, l.Estornos, l.Aplicado, l.Estornado, l.Gorjeta))];
    }

    public async Task<(int Fechadas, int Canceladas)> ContarComandasAsync(Guid organizationId, FiltroDeVendas filtro, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        await using var context = await SomenteLeituraAsync(organizationId, cancellationToken);
        var (unidade, dia, operador, metodo) = (filtro.UnidadeId, filtro.Dia, filtro.OperadorId, filtro.Metodo);
        var linhas = await context.Database.SqlQuery<ContagemDeComandas>(
            $"""
            SELECT (COUNT(*) FILTER (WHERE c.estado = 'fechada'))::int AS "Fechadas", (COUNT(*) FILTER (WHERE c.estado = 'cancelada'))::int AS "Canceladas"
            FROM relatorio_comandas c
            WHERE c.unidade_id = {unidade} AND c.dia = {dia}
              AND ({operador}::uuid IS NULL OR c.garcom_id = {operador}::uuid OR c.encerrada_por = {operador}::uuid)
              AND ({metodo}::text IS NULL OR EXISTS (SELECT 1 FROM relatorio_pagamentos p WHERE p.comanda_id = c.comanda_id AND p.metodo = {metodo}::text))
            """).ToListAsync(cancellationToken);
        var linha = linhas.Single();
        return (linha.Fechadas, linha.Canceladas);
    }

    public async Task<PaginaDoHistorico> HistoricoAsync(Guid organizationId, FiltroDeHistorico filtro, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        await using var context = await SomenteLeituraAsync(organizationId, cancellationToken);
        var (unidade, de, ate, operador, metodo, estado, limite, deslocamento) = (filtro.UnidadeId, filtro.De, filtro.Ate, filtro.OperadorId, filtro.Metodo, filtro.Estado, filtro.Limite, filtro.Deslocamento);
        var total = (await context.Database.SqlQuery<Contagem>(
            $"""
            SELECT COUNT(*)::int AS "Total" FROM relatorio_comandas c
            WHERE c.unidade_id = {unidade} AND c.dia BETWEEN {de} AND {ate} AND ({estado}::text IS NULL OR c.estado = {estado}::text)
              AND ({operador}::uuid IS NULL OR c.garcom_id = {operador}::uuid OR c.encerrada_por = {operador}::uuid)
              AND ({metodo}::text IS NULL OR EXISTS (SELECT 1 FROM relatorio_pagamentos p WHERE p.comanda_id = c.comanda_id AND p.metodo = {metodo}::text))
            """).ToListAsync(cancellationToken)).Single().Total;
        var linhas = await context.Database.SqlQuery<LinhaDoHistorico>(
            $"""
            SELECT c.comanda_id AS "ComandaId", c.unidade_id AS "UnidadeId", c.numero AS "Numero", c.estado AS "Estado", c.dia AS "Dia", c.garcom_id AS "GarcomId", c.encerrada_por AS "EncerradaPor",
                   c.total_centavos AS "Total", c.aberta_em AS "AbertaEm", c.encerrada_em AS "EncerradaEm",
                   COALESCE((SELECT string_agg(DISTINCT p.metodo, ',' ORDER BY p.metodo) FROM relatorio_pagamentos p WHERE p.comanda_id = c.comanda_id), '') AS "Metodos"
            FROM relatorio_comandas c
            WHERE c.unidade_id = {unidade} AND c.dia BETWEEN {de} AND {ate} AND ({estado}::text IS NULL OR c.estado = {estado}::text)
              AND ({operador}::uuid IS NULL OR c.garcom_id = {operador}::uuid OR c.encerrada_por = {operador}::uuid)
              AND ({metodo}::text IS NULL OR EXISTS (SELECT 1 FROM relatorio_pagamentos p WHERE p.comanda_id = c.comanda_id AND p.metodo = {metodo}::text))
            ORDER BY c.dia DESC, COALESCE(c.encerrada_em, c.aberta_em) DESC, c.comanda_id
            LIMIT {limite} OFFSET {deslocamento}
            """).ToListAsync(cancellationToken);
        return new PaginaDoHistorico(
            [.. linhas.Select(l => new ComandaDoHistorico(l.ComandaId, l.UnidadeId, l.Numero, l.Estado, l.Dia, l.GarcomId, l.EncerradaPor, l.Total, l.AbertaEm, l.EncerradaEm, l.Metodos.Length == 0 ? [] : l.Metodos.Split(',')))],
            total);
    }

    private static async Task<RelatoriosDbContext> SomenteLeituraAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        var context = new RelatoriosDbContext(TenantUnitOfWork.Require(organizationId));
        _ = await context.Database.ExecuteSqlAsync($"SET LOCAL transaction_read_only = on", cancellationToken);
        _ = await context.Database.ExecuteSqlAsync($"SET LOCAL statement_timeout = '15s'", cancellationToken);
        return context;
    }
}

internal sealed class EventoLido
{
    public Guid Id { get; set; }

    public string Tipo { get; set; } = "";

    public string Payload { get; set; } = "";

    public DateTimeOffset OcorridoEm { get; set; }
}

internal sealed class PagamentoConhecido
{
    public Guid ComandaId { get; set; }

    public string Metodo { get; set; } = "";
}

/// <summary>
/// Turns an event into rows of the read model, in the transaction it is given. Every event lands on the operating day (of its unit) in which it OCCURRED, so a refund of yesterday's payment is today's
/// figure and a past day never moves. Used by the live consumers and by the rebuild, so both produce the same rows.
/// </summary>
internal sealed class ProjetorDeRelatorios(IDiaDoRelatorio dias)
{
    public static readonly string[] Tipos = [ComandaAberta.Type, ComandaFechada.Type, ComandaCancelada.Type, PagamentoRegistrado.Type, PagamentoEstornado.Type];

    /// <summary>Lock key of the organization's read model: consumers take it shared, the rebuild takes it exclusive, so a rebuild never interleaves with an event being applied.</summary>
    public static string Chave(Guid organizationId) => string.Create(CultureInfo.InvariantCulture, $"relatorios:{organizationId:N}");

    /// <summary>
    /// Applies one event. A refund whose payment is not in the read model is a retry in live delivery (the payment event may still be on its way: it throws) but, on a <paramref name="reconstrucao"/>,
    /// where every event is already there, it is an orphan: it is skipped and false is returned, so one bad event never aborts the rebuild.
    /// </summary>
    public async Task<bool> AplicarAsync(TenantTransaction transaction, OutboxMessage message, Dictionary<(Guid Unidade, DateTimeOffset Minuto), DateOnly>? memoria, bool reconstrucao, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        await using var context = new RelatoriosDbContext(transaction);
        var org = message.Organization.OrganizationId;
        var quando = message.OccurredAt;
        switch (message.EventType)
        {
            case ComandaAberta.Type:
                {
                    var e = JsonSerializer.Deserialize<ComandaAberta>(message.Payload)!;
                    var dia = await DiaAsync(org, e.UnidadeId, quando, memoria, cancellationToken);
                    _ = await context.Database.ExecuteSqlAsync(
                        $"""
                        INSERT INTO relatorio_comandas (organizacao_id, comanda_id, unidade_id, numero, estado, dia, garcom_id, aberta_em)
                        VALUES ({org}, {e.ComandaId}, {e.UnidadeId}, {e.Numero}, 'aberta', {dia}, {e.GarcomId}, {quando})
                        ON CONFLICT (organizacao_id, comanda_id) DO UPDATE SET numero = EXCLUDED.numero, garcom_id = EXCLUDED.garcom_id, aberta_em = EXCLUDED.aberta_em
                        """,
                        cancellationToken);
                    break;
                }

            case ComandaFechada.Type:
                {
                    var e = JsonSerializer.Deserialize<ComandaFechada>(message.Payload)!;
                    var dia = await DiaAsync(org, e.UnidadeId, quando, memoria, cancellationToken);
                    _ = await context.Database.ExecuteSqlAsync(
                        $"""
                        INSERT INTO relatorio_comandas (organizacao_id, comanda_id, unidade_id, numero, estado, dia, encerrada_por, total_centavos, encerrada_em)
                        VALUES ({org}, {e.ComandaId}, {e.UnidadeId}, {e.Numero}, 'fechada', {dia}, {e.FechadaPor}, {e.TotalCentavos}, {quando})
                        ON CONFLICT (organizacao_id, comanda_id) DO UPDATE SET estado = 'fechada', dia = EXCLUDED.dia, encerrada_por = EXCLUDED.encerrada_por, total_centavos = EXCLUDED.total_centavos, encerrada_em = EXCLUDED.encerrada_em
                        """,
                        cancellationToken);
                    break;
                }

            case ComandaCancelada.Type:
                {
                    var e = JsonSerializer.Deserialize<ComandaCancelada>(message.Payload)!;
                    var dia = await DiaAsync(org, e.UnidadeId, quando, memoria, cancellationToken);
                    _ = await context.Database.ExecuteSqlAsync(
                        $"""
                        INSERT INTO relatorio_comandas (organizacao_id, comanda_id, unidade_id, numero, estado, dia, encerrada_por, encerrada_em)
                        VALUES ({org}, {e.ComandaId}, {e.UnidadeId}, {e.Numero}, 'cancelada', {dia}, {e.CanceladaPor}, {quando})
                        ON CONFLICT (organizacao_id, comanda_id) DO UPDATE SET estado = 'cancelada', dia = EXCLUDED.dia, encerrada_por = EXCLUDED.encerrada_por, encerrada_em = EXCLUDED.encerrada_em
                        """,
                        cancellationToken);
                    break;
                }

            case PagamentoRegistrado.Type:
                {
                    var e = JsonSerializer.Deserialize<PagamentoRegistrado>(message.Payload)!;
                    var dia = await DiaAsync(org, e.UnidadeId, quando, memoria, cancellationToken);
                    _ = await context.Database.ExecuteSqlAsync(
                        $"INSERT INTO relatorio_pagamentos (organizacao_id, pagamento_id, comanda_id, unidade_id, metodo) VALUES ({org}, {e.PagamentoId}, {e.ComandaId}, {e.UnidadeId}, {e.Metodo}) ON CONFLICT DO NOTHING",
                        cancellationToken);
                    _ = await context.Database.ExecuteSqlAsync(
                        $"""
                        INSERT INTO relatorio_vendas_dia (organizacao_id, unidade_id, dia, operador_id, metodo, pagamentos, aplicado_centavos, gorjeta_centavos)
                        VALUES ({org}, {e.UnidadeId}, {dia}, {e.OperadorId}, {e.Metodo}, 1, {e.AplicadoCentavos}, {e.GorjetaCentavos})
                        ON CONFLICT (organizacao_id, unidade_id, dia, operador_id, metodo)
                        DO UPDATE SET pagamentos = relatorio_vendas_dia.pagamentos + 1, aplicado_centavos = relatorio_vendas_dia.aplicado_centavos + EXCLUDED.aplicado_centavos, gorjeta_centavos = relatorio_vendas_dia.gorjeta_centavos + EXCLUDED.gorjeta_centavos
                        """,
                        cancellationToken);
                    break;
                }

            case PagamentoEstornado.Type:
                {
                    var e = JsonSerializer.Deserialize<PagamentoEstornado>(message.Payload)!;
                    var pagamento = e.PagamentoId;
                    var conhecido = (await context.Database.SqlQuery<PagamentoConhecido>($"SELECT comanda_id AS \"ComandaId\", metodo AS \"Metodo\" FROM relatorio_pagamentos WHERE pagamento_id = {pagamento}").ToListAsync(cancellationToken)).SingleOrDefault();
                    if (conhecido is null)
                    {
                        return reconstrucao ? false : throw new InvalidOperationException("The refund arrived before the payment it refunds; the delivery is retried.");
                    }

                    var dia = await DiaAsync(org, e.UnidadeId, quando, memoria, cancellationToken);
                    var devolvido = -e.ValorCentavos;
                    _ = await context.Database.ExecuteSqlAsync(
                        $"""
                        INSERT INTO relatorio_vendas_dia (organizacao_id, unidade_id, dia, operador_id, metodo, estornos, estornado_centavos)
                        VALUES ({org}, {e.UnidadeId}, {dia}, {e.OperadorId}, {conhecido.Metodo}, 1, {devolvido})
                        ON CONFLICT (organizacao_id, unidade_id, dia, operador_id, metodo)
                        DO UPDATE SET estornos = relatorio_vendas_dia.estornos + 1, estornado_centavos = relatorio_vendas_dia.estornado_centavos + EXCLUDED.estornado_centavos
                        """,
                        cancellationToken);
                    break;
                }

            default:
                throw new InvalidOperationException($"The read model does not consume '{message.EventType}'.");
        }

        return true;
    }

    private async Task<DateOnly> DiaAsync(Guid organizationId, Guid unidadeId, DateTimeOffset quando, Dictionary<(Guid Unidade, DateTimeOffset Minuto), DateOnly>? memoria, CancellationToken cancellationToken)
    {
        // The rollover is a time of day with minute resolution, so every instant of one minute is on the same operating day.
        var minuto = new DateTimeOffset(quando.Year, quando.Month, quando.Day, quando.Hour, quando.Minute, 0, quando.Offset);
        if (memoria is not null && memoria.TryGetValue((unidadeId, minuto), out var guardado))
        {
            return guardado;
        }

        var dia = await dias.DoInstanteAsync(new OrganizationContext(organizationId, unidadeId), quando, cancellationToken);
        memoria?.Add((unidadeId, minuto), dia);
        return dia;
    }
}

/// <summary>One consumer per event type. Order matters inside the delivery transaction: the shared lock of the organization first (a rebuild holds it exclusively), then the inbox mark, then the effect.</summary>
internal sealed class ConsumidorDeRelatorio(string eventType, ProjetorDeRelatorios projetor, IProcessedEventStore inbox) : IOutboxConsumer
{
    public string Name => NomeDoConsumidor(eventType);

    public string EventType => eventType;

    public static string NomeDoConsumidor(string tipo) => "relatorios." + tipo;

    public async Task HandleAsync(OutboxMessage message, TenantTransaction transaction, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        await using (var context = new RelatoriosDbContext(transaction))
        {
            var chave = ProjetorDeRelatorios.Chave(message.Organization.OrganizationId);
            _ = await context.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock_shared(hashtextextended({chave}, 0))", cancellationToken);
        }

        if (await inbox.TryMarkAsync(Name, message, transaction, cancellationToken))
        {
            _ = await projetor.AplicarAsync(transaction, message, null, false, cancellationToken);
        }
    }
}

/// <summary>
/// Rebuilds the read model of the organization: under the exclusive lock, empties the three tables and replays every relevant event of <c>outbox_eventos</c> in the order it happened. The replayed events are
/// marked as consumed in the inbox, so the live consumers never apply them a second time. Runs in the unit of work in progress.
/// </summary>
internal sealed class ReconstrutorDeRelatorios(ProjetorDeRelatorios projetor, IProcessedEventStore inbox, ITechnicalLog log) : IReconstrutorDeRelatorios
{
    private const int Lote = 500;

    public async Task<ResultadoDaReconstrucao> ReconstruirAsync(OrganizationContext organization, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        var transaction = TenantUnitOfWork.Require(organization.OrganizationId);
        await using (var context = new RelatoriosDbContext(transaction))
        {
            var chave = ProjetorDeRelatorios.Chave(organization.OrganizationId);
            _ = await context.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({chave}, 0))", cancellationToken);
            _ = await context.Database.ExecuteSqlAsync($"DELETE FROM relatorio_vendas_dia", cancellationToken);
            _ = await context.Database.ExecuteSqlAsync($"DELETE FROM relatorio_pagamentos", cancellationToken);
            _ = await context.Database.ExecuteSqlAsync($"DELETE FROM relatorio_comandas", cancellationToken);
        }

        var memoria = new Dictionary<(Guid Unidade, DateTimeOffset Minuto), DateOnly>();
        var tipos = ProjetorDeRelatorios.Tipos;
        var (ultimoEm, ultimoId) = (DateTimeOffset.UnixEpoch, Guid.Empty);
        var (total, ignorados) = (0, 0);
        while (true)
        {
            List<EventoLido> lote;
            await using (var context = new RelatoriosDbContext(transaction))
            {
                lote = await context.Database.SqlQuery<EventoLido>(
                    $"""
                    SELECT id AS "Id", tipo AS "Tipo", payload::text AS "Payload", ocorrido_em AS "OcorridoEm" FROM outbox_eventos
                    WHERE tipo = ANY({tipos}) AND (ocorrido_em, id) > ({ultimoEm}, {ultimoId})
                    ORDER BY ocorrido_em, id LIMIT {Lote}
                    """).ToListAsync(cancellationToken);
            }

            foreach (var evento in lote)
            {
                var mensagem = new OutboxMessage(evento.Id, organization, evento.Tipo, evento.Payload, evento.OcorridoEm, 0);
                _ = await inbox.TryMarkAsync(ConsumidorDeRelatorio.NomeDoConsumidor(evento.Tipo), mensagem, transaction, cancellationToken);
                if (await projetor.AplicarAsync(transaction, mensagem, memoria, true, cancellationToken))
                {
                    total++;
                }
                else
                {
                    ignorados++;
                    log.Write(LogSeverity.Warning, "relatorios.evento-orfao-ignorado", new Dictionary<string, object?>(StringComparer.Ordinal) { ["EventoId"] = evento.Id, ["OrganizacaoId"] = organization.OrganizationId, ["Tipo"] = evento.Tipo });
                }
            }

            if (lote.Count < Lote)
            {
                return new ResultadoDaReconstrucao(total, ignorados);
            }

            (ultimoEm, ultimoId) = (lote[^1].OcorridoEm, lote[^1].Id);
        }
    }
}

public static class RelatoriosServiceCollectionExtensions
{
    /// <summary>
    /// Registers the reports module (read model, consumers, service). Needs <c>AddTenantData</c>, <c>AddAuditoria</c>, <c>AddOutboxWorker</c>, <c>IClock</c>, and an
    /// <see cref="IDiaDoRelatorio"/> (adapted in the host).
    /// </summary>
    public static IServiceCollection AddRelatorios(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton<IProcessedEventStore, DatabaseProcessedEventStore>();
        services.AddSingleton<IRelatoriosStore, PostgresRelatoriosStore>();
        services.AddSingleton<ProjetorDeRelatorios>();
        services.AddSingleton<IReconstrutorDeRelatorios, ReconstrutorDeRelatorios>();
        services.AddSingleton<GestaoDeRelatorios>();
        foreach (var tipo in ProjetorDeRelatorios.Tipos)
        {
            services.AddSingleton<IOutboxConsumer>(provider => new ConsumidorDeRelatorio(tipo, provider.GetRequiredService<ProjetorDeRelatorios>(), provider.GetRequiredService<IProcessedEventStore>()));
        }

        return services;
    }
}
