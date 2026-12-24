using Flow4Tech.Estoque.Application;
using Flow4Tech.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Flow4Tech.Estoque.Infrastructure;

/// <summary>The ledger read of the real CMV (F4-0309). Joins the caller's unit of work; never filters on <c>organizacao_id</c> (RLS does).</summary>
public sealed class PostgresLeituraDeCmvReal : ILeituraDeCmvReal
{
    private static readonly string[] Entradas = [TiposDeMovimento.EntradaManual, TiposDeMovimento.EntradaCompra, TiposDeMovimento.TransferenciaEntrada, TiposDeMovimento.TransferenciaSaida, TiposDeMovimento.SaldoInicial];

    private static readonly string[] Teoricos = [TiposDeMovimento.SaidaVenda, TiposDeMovimento.SaidaCortesia, TiposDeMovimento.SaidaBrinde];

    private static readonly string[] Perdas = [TiposDeMovimento.SaidaPerda, TiposDeMovimento.SaidaConsumo];

    public async Task<LeituraDeCmvReal?> LerAsync(Guid organizationId, Guid unitId, Guid contagemInicialId, Guid? contagemFinalId, CancellationToken cancellationToken)
    {
        await using var context = new EstoqueDbContext(TenantUnitOfWork.Require(organizationId));
        var inicio = await DecididaEmAsync(context, unitId, contagemInicialId, cancellationToken);
        DateTimeOffset? fim = null;
        if (inicio is null)
        {
            return null;
        }

        if (contagemFinalId is { } finalId)
        {
            fim = await DecididaEmAsync(context, unitId, finalId, cancellationToken);
            if (fim is null || fim <= inicio)
            {
                return null;
            }
        }

        var de = inicio.Value;
        var linhas = await context.Database.SqlQuery<LinhaLida>($"""
            WITH mov AS (
              SELECT m.insumo_id, m.sequencia, m.criado_em, m.quantidade, m.valor_centavos, m.saldo_quantidade, m.saldo_valor_centavos,
                     CASE WHEN m.tipo = 'estorno' THEN o.tipo ELSE m.tipo END AS tipo
              FROM estoque_movimentos m LEFT JOIN estoque_movimentos o ON o.organizacao_id = m.organizacao_id AND o.id = m.estorna_id
              WHERE m.unidade_id = {unitId}
            ),
            ini AS (SELECT DISTINCT ON (insumo_id) insumo_id, saldo_quantidade, saldo_valor_centavos FROM mov WHERE criado_em <= {de} ORDER BY insumo_id, sequencia DESC),
            fin AS (SELECT DISTINCT ON (insumo_id) insumo_id, saldo_quantidade, saldo_valor_centavos FROM mov WHERE criado_em <= COALESCE({fim}::timestamptz, 'infinity'::timestamptz) ORDER BY insumo_id, sequencia DESC),
            fluxo AS (
              SELECT insumo_id,
                COALESCE(SUM(quantidade) FILTER (WHERE tipo = ANY({Entradas})), 0) AS ent_q,
                COALESCE(SUM(valor_centavos) FILTER (WHERE tipo = ANY({Entradas})), 0)::bigint AS ent_v,
                COALESCE(-SUM(quantidade) FILTER (WHERE tipo = ANY({Teoricos})), 0) AS teo_q,
                COALESCE(-SUM(valor_centavos) FILTER (WHERE tipo = ANY({Teoricos})), 0)::bigint AS teo_v,
                COALESCE(-SUM(quantidade) FILTER (WHERE tipo = ANY({Perdas})), 0) AS per_q,
                COALESCE(-SUM(valor_centavos) FILTER (WHERE tipo = ANY({Perdas})), 0)::bigint AS per_v
              FROM mov WHERE criado_em > {de} AND criado_em <= COALESCE({fim}::timestamptz, 'infinity'::timestamptz) GROUP BY insumo_id
            ),
            alvo AS (
              SELECT insumo_id FROM estoque_contagem_itens WHERE contagem_id = {contagemInicialId}
              UNION SELECT insumo_id FROM estoque_contagem_itens WHERE contagem_id = {contagemFinalId}::uuid
              UNION SELECT insumo_id FROM fluxo
            )
            SELECT a.insumo_id AS "InsumoId",
              EXISTS (SELECT 1 FROM estoque_contagem_itens c WHERE c.contagem_id = {contagemInicialId} AND c.insumo_id = a.insumo_id) AS "ComContagemInicial",
              ({contagemFinalId}::uuid IS NULL OR EXISTS (SELECT 1 FROM estoque_contagem_itens c WHERE c.contagem_id = {contagemFinalId}::uuid AND c.insumo_id = a.insumo_id)) AS "ComContagemFinal",
              COALESCE(i.saldo_quantidade, 0) AS "SaldoInicialQuantidade", COALESCE(i.saldo_valor_centavos, 0)::bigint AS "SaldoInicialCentavos",
              COALESCE(f.ent_q, 0) AS "EntradasQuantidade", COALESCE(f.ent_v, 0)::bigint AS "EntradasCentavos",
              COALESCE(z.saldo_quantidade, 0) AS "SaldoFinalQuantidade", COALESCE(z.saldo_valor_centavos, 0)::bigint AS "SaldoFinalCentavos",
              COALESCE(f.teo_q, 0) AS "TeoricoQuantidade", COALESCE(f.teo_v, 0)::bigint AS "TeoricoCentavos",
              COALESCE(f.per_q, 0) AS "PerdasQuantidade", COALESCE(f.per_v, 0)::bigint AS "PerdasCentavos"
            FROM alvo a LEFT JOIN ini i ON i.insumo_id = a.insumo_id LEFT JOIN fin z ON z.insumo_id = a.insumo_id LEFT JOIN fluxo f ON f.insumo_id = a.insumo_id
            ORDER BY a.insumo_id
            """).ToListAsync(cancellationToken);
        return new LeituraDeCmvReal(de, fim, [.. linhas.Select(l => new LinhaDeCmvReal(l.InsumoId, l.ComContagemInicial, l.ComContagemFinal, l.SaldoInicialQuantidade, l.SaldoInicialCentavos, l.EntradasQuantidade, l.EntradasCentavos, l.SaldoFinalQuantidade, l.SaldoFinalCentavos, l.TeoricoQuantidade, l.TeoricoCentavos, l.PerdasQuantidade, l.PerdasCentavos))]);
    }

    private static async Task<DateTimeOffset?> DecididaEmAsync(EstoqueDbContext context, Guid unitId, Guid contagemId, CancellationToken cancellationToken) =>
        (await context.Database.SqlQuery<DateTimeOffset>($"SELECT decidida_em AS \"Value\" FROM estoque_contagens WHERE id = {contagemId} AND unidade_id = {unitId} AND situacao = 'aprovada' AND decidida_em IS NOT NULL").ToListAsync(cancellationToken))
            .Select(d => (DateTimeOffset?)d).SingleOrDefault();

    private sealed record LinhaLida(
        Guid InsumoId,
        bool ComContagemInicial,
        bool ComContagemFinal,
        decimal SaldoInicialQuantidade,
        long SaldoInicialCentavos,
        decimal EntradasQuantidade,
        long EntradasCentavos,
        decimal SaldoFinalQuantidade,
        long SaldoFinalCentavos,
        decimal TeoricoQuantidade,
        long TeoricoCentavos,
        decimal PerdasQuantidade,
        long PerdasCentavos);
}
