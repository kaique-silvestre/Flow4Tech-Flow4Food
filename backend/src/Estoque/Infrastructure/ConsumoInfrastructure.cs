using Flow4Tech.Estoque.Application;
using Flow4Tech.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Flow4Tech.Estoque.Infrastructure;

/// <summary>The recent consumption on PostgreSQL (F4-0367). Joins the caller's unit of work; never filters on <c>organizacao_id</c> (RLS does).</summary>
public sealed class PostgresLeituraDeConsumo : ILeituraDeConsumo
{
    public async Task<IReadOnlyList<SaidasDoInsumo>> SaidasAsync(Guid organizationId, Guid unitId, IReadOnlyCollection<Guid> insumoIds, DateTimeOffset desde, CancellationToken cancellationToken)
    {
        await using var context = new EstoqueDbContext(TenantUnitOfWork.Require(organizationId));
        var ids = insumoIds.ToArray();

        // The kinds are written out, not sent as a parameter: that is what lets the partial index of migration 0940 answer.
        return await context.Database.SqlQuery<SaidasDoInsumo>($"""
            SELECT i.id AS "InsumoId",
              COALESCE((
                SELECT -SUM(m.quantidade) FROM estoque_movimentos m
                WHERE m.unidade_id = {unitId} AND m.insumo_id = i.id AND m.criado_em >= {desde}
                  AND m.tipo IN ('saida-venda', 'saida-cortesia', 'saida-brinde', 'saida-consumo')
                  AND NOT EXISTS (SELECT 1 FROM estoque_movimentos e WHERE e.estorna_id = m.id)), 0) AS "Quantidade",
              (SELECT p.criado_em FROM estoque_movimentos p WHERE p.unidade_id = {unitId} AND p.insumo_id = i.id ORDER BY p.sequencia LIMIT 1) AS "PrimeiroMovimento"
            FROM unnest({ids}::uuid[]) AS i (id)
            """).ToListAsync(cancellationToken);
    }
}
