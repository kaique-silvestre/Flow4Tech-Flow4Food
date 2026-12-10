using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Relatorios.Application;
using Microsoft.EntityFrameworkCore;

namespace Flow4Tech.Relatorios.Infrastructure;

internal sealed class LinhaDeFaturamento
{
    public int FechadasHoje { get; set; }

    public long Hora { get; set; }

    public int ComandasDaHora { get; set; }
}

internal sealed class LinhaDeContagemDeAbertas
{
    public int Abertas { get; set; }

    public int Paradas { get; set; }
}

internal sealed class LinhaDoCaixaDoPainel
{
    public int Abertos { get; set; }

    public DateTimeOffset? Desde { get; set; }

    public int Divergencias { get; set; }
}

internal sealed class LinhaDeCustoDoDia
{
    public long Receita { get; set; }

    public long Custo { get; set; }

    public bool Completo { get; set; }
}

/// <summary>Reads of the live panel: pre-aggregated read model tables only, each read one short read-only statement set inside the caller's unit of work.</summary>
public sealed class PostgresPainelAoVivoStore : IPainelAoVivoStore
{
    public async Task<FaturamentoLido> FaturamentoAsync(Guid organizationId, Guid? unitId, DateOnly hoje, DateTimeOffset inicioDaHora, CancellationToken cancellationToken)
    {
        await using var context = await SomenteLeituraAsync(organizationId, cancellationToken);
        var liquido = (await context.Database.SqlQuery<LinhaDeLiquido>(
            $"""
            SELECT {hoje} AS "Dia", COALESCE(SUM(aplicado_centavos) - SUM(estornado_centavos), 0)::bigint AS "Liquido"
            FROM relatorio_vendas_dia
            WHERE ({unitId}::uuid IS NULL OR unidade_id = {unitId}) AND dia = {hoje}
            """).ToListAsync(cancellationToken)).Single().Liquido;
        var fechadas = (await context.Database.SqlQuery<LinhaDeFaturamento>(
            $"""
            SELECT COUNT(*)::int AS "FechadasHoje",
                   COALESCE(SUM(total_centavos) FILTER (WHERE encerrada_em >= {inicioDaHora}), 0)::bigint AS "Hora",
                   (COUNT(*) FILTER (WHERE encerrada_em >= {inicioDaHora}))::int AS "ComandasDaHora"
            FROM relatorio_comandas
            WHERE ({unitId}::uuid IS NULL OR unidade_id = {unitId}) AND estado = 'fechada' AND dia = {hoje}
            """).ToListAsync(cancellationToken)).Single();
        return new FaturamentoLido(liquido, fechadas.FechadasHoje, fechadas.Hora, fechadas.ComandasDaHora);
    }

    public async Task<ComandasLidas> ComandasAsync(Guid organizationId, Guid? unitId, DateTimeOffset paradasAntesDe, int limite, CancellationToken cancellationToken)
    {
        await using var context = await SomenteLeituraAsync(organizationId, cancellationToken);
        var contagem = (await context.Database.SqlQuery<LinhaDeContagemDeAbertas>(
            $"""
            SELECT COUNT(*)::int AS "Abertas", (COUNT(*) FILTER (WHERE aberta_em <= {paradasAntesDe}))::int AS "Paradas"
            FROM relatorio_comandas
            WHERE ({unitId}::uuid IS NULL OR unidade_id = {unitId}) AND estado = 'aberta' AND aberta_em IS NOT NULL
            """).ToListAsync(cancellationToken)).Single();
        var linhas = await context.Database.SqlQuery<LinhaDeAberta>(
            $"""
            SELECT comanda_id AS "ComandaId", numero AS "Numero", garcom_id AS "GarcomId", aberta_em AS "AbertaEm"
            FROM relatorio_comandas
            WHERE ({unitId}::uuid IS NULL OR unidade_id = {unitId}) AND estado = 'aberta' AND aberta_em IS NOT NULL
            ORDER BY aberta_em, comanda_id LIMIT {limite}
            """).ToListAsync(cancellationToken);
        return new ComandasLidas(contagem.Abertas, contagem.Paradas, [.. linhas.Select(l => new LinhaDeComandaAberta(l.ComandaId, l.Numero, l.GarcomId, l.AbertaEm))]);
    }

    public async Task<CaixaLido> CaixaAsync(Guid organizationId, Guid? unitId, CancellationToken cancellationToken)
    {
        await using var context = await SomenteLeituraAsync(organizationId, cancellationToken);
        var linha = (await context.Database.SqlQuery<LinhaDoCaixaDoPainel>(
            $"""
            SELECT (COUNT(*) FILTER (WHERE fechado_em IS NULL AND aberto_em IS NOT NULL))::int AS "Abertos",
                   MIN(aberto_em) FILTER (WHERE fechado_em IS NULL) AS "Desde",
                   (COUNT(*) FILTER (WHERE fechado_em IS NOT NULL AND situacao = 'pendente'))::int AS "Divergencias"
            FROM relatorio_turnos_caixa
            WHERE ({unitId}::uuid IS NULL OR unidade_id = {unitId}) AND (fechado_em IS NULL OR situacao = 'pendente')
            """).ToListAsync(cancellationToken)).Single();
        return new CaixaLido(linha.Abertos, linha.Divergencias, linha.Desde);
    }

    public async Task<(long Receita, long Custo, bool Completo)> CustoDoDiaAsync(Guid organizationId, Guid? unitId, DateOnly hoje, CancellationToken cancellationToken)
    {
        await using var context = await SomenteLeituraAsync(organizationId, cancellationToken);
        var linha = (await context.Database.SqlQuery<LinhaDeCustoDoDia>(
            $"""
            SELECT COALESCE(SUM(receita_centavos), 0)::bigint AS "Receita", COALESCE(SUM(custo_centavos), 0)::bigint AS "Custo",
                   COALESCE(BOOL_AND(custo_centavos IS NOT NULL AND custo_completo), true) AS "Completo"
            FROM relatorio_itens_vendidos
            WHERE ({unitId}::uuid IS NULL OR unidade_id = {unitId}) AND dia = {hoje} AND tipo = 'normal'
            """).ToListAsync(cancellationToken)).Single();
        return (linha.Receita, linha.Custo, linha.Completo);
    }

    private static async Task<RelatoriosDbContext> SomenteLeituraAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        var context = new RelatoriosDbContext(TenantUnitOfWork.Require(organizationId));
        _ = await context.Database.ExecuteSqlAsync($"SET LOCAL transaction_read_only = on; SET LOCAL statement_timeout = '15s'", cancellationToken);
        return context;
    }
}
