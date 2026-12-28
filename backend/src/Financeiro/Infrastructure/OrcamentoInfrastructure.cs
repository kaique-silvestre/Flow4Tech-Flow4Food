using Flow4Tech.Financeiro.Application;
using Flow4Tech.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Flow4Tech.Financeiro.Infrastructure;

internal sealed class OrcamentoRow
{
    public Guid OrganizacaoId { get; set; }

    public Guid UnidadeId { get; set; }

    public DateOnly Mes { get; set; }

    public Guid CategoriaId { get; set; }

    public long ValorCentavos { get; set; }

    public Guid AtualizadoPor { get; set; }

    public DateTimeOffset AtualizadoEm { get; set; }
}

/// <summary>The budgets over PostgreSQL, inside the unit of work in progress (F4-0370).</summary>
public sealed class PostgresOrcamentoStore : IOrcamentoStore
{
    public async Task TravarAsync(Guid organizationId, Guid unitId, DateOnly mes, CancellationToken cancellationToken)
    {
        await using var context = new FinanceiroDbContext(TenantUnitOfWork.Require(organizationId));
        var chave = $"orcamento:{organizationId:N}:{unitId:N}:{mes.DayNumber}";
        await context.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({chave}, 0))", cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, long>> ListarAsync(Guid organizationId, Guid unitId, DateOnly mes, CancellationToken cancellationToken)
    {
        await using var context = new FinanceiroDbContext(TenantUnitOfWork.Require(organizationId));
        return await context.Orcamentos.AsNoTracking().Where(o => o.UnidadeId == unitId && o.Mes == mes).ToDictionaryAsync(o => o.CategoriaId, o => o.ValorCentavos, cancellationToken);
    }

    public async Task GravarAsync(Guid organizationId, Guid unitId, DateOnly mes, Guid categoriaId, long valorCentavos, Guid usuarioId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var context = new FinanceiroDbContext(TenantUnitOfWork.Require(organizationId));
        await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO orcamentos (organizacao_id, unidade_id, mes, categoria_id, valor_centavos, atualizado_por, atualizado_em)
            VALUES ({organizationId}, {unitId}, {mes}, {categoriaId}, {valorCentavos}, {usuarioId}, {now})
            ON CONFLICT (organizacao_id, unidade_id, mes, categoria_id)
            DO UPDATE SET valor_centavos = EXCLUDED.valor_centavos, atualizado_por = EXCLUDED.atualizado_por, atualizado_em = EXCLUDED.atualizado_em
            """,
            cancellationToken);
    }

    public async Task RemoverAsync(Guid organizationId, Guid unitId, DateOnly mes, Guid categoriaId, CancellationToken cancellationToken)
    {
        await using var context = new FinanceiroDbContext(TenantUnitOfWork.Require(organizationId));
        _ = await context.Orcamentos.Where(o => o.UnidadeId == unitId && o.Mes == mes && o.CategoriaId == categoriaId).ExecuteDeleteAsync(cancellationToken);
    }
}
