using System.Text.Json;
using Flow4Tech.Financeiro.Application;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Infrastructure.Outbox;
using Flow4Tech.Kernel;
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
public sealed class PostgresOrcamentoStore(OutboxWriter outbox) : IOrcamentoStore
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

    public Task AnunciarAsync(Guid organizationId, Guid unitId, DateOnly mes, IReadOnlyList<Guid> retiradas, CancellationToken cancellationToken) =>
        outbox.AddAsync(TenantUnitOfWork.Require(organizationId), new OrganizationContext(organizationId, unitId), new DespesasMudaram(EntityId.New().Value, [new MesDaUnidade(unitId, mes)], retiradas), cancellationToken);
}

/// <summary>
/// Announces <see cref="DespesasMudaram"/> for the bills a write touches. It lives in the stores, so no path that writes a bill can forget it: read the months before the write (a bill may leave one), then publish them with
/// the months after it.
/// </summary>
internal static class DespesasMudadas
{
    /// <summary>The unit and month where the bills count, as the DRE by accrual places them: the units of the split, or the owner of the bill without one.</summary>
    public static async Task<IReadOnlyList<MesDaUnidade>> LerAsync(FinanceiroDbContext context, IReadOnlyCollection<Guid> contaIds, CancellationToken cancellationToken)
    {
        var ids = contaIds.ToArray();
        return await context.Database.SqlQuery<MesDaUnidade>(
            $"""
            SELECT DISTINCT COALESCE(r.unidade_id, c.unidade_id) AS "UnidadeId", date_trunc('month', COALESCE(c.competencia, c.vence_em))::date AS "Mes"
              FROM contas_pagar c
              LEFT JOIN contas_pagar_rateios r ON r.organizacao_id = c.organizacao_id AND r.conta_id = c.id
             WHERE c.id = ANY({ids})
            """).ToListAsync(cancellationToken);
    }

    public static async Task AnunciarAsync(OutboxWriter outbox, FinanceiroDbContext context, Guid organizationId, IReadOnlyCollection<Guid> contaIds, IReadOnlyList<MesDaUnidade> antes, CancellationToken cancellationToken)
    {
        MesDaUnidade[] meses = [.. antes.Union(await LerAsync(context, contaIds, cancellationToken))];
        if (meses.Length > 0)
        {
            await outbox.AddAsync(TenantUnitOfWork.Require(organizationId), new OrganizationContext(organizationId, meses[0].UnidadeId), new DespesasMudaram(EntityId.New().Value, meses), cancellationToken);
        }
    }
}

/// <summary>Turns <c>financeiro.despesas-mudaram</c> into the budget notices. Redelivery is harmless (it reads the numbers as they are).</summary>
internal sealed class AvisoDoOrcamento(AvisosDeOrcamento avisos) : IOutboxConsumer
{
    public string Name => "financeiro.aviso-do-orcamento";

    public string EventType => DespesasMudaram.Type;

    public async Task HandleAsync(OutboxMessage message, TenantTransaction transaction, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var evento = JsonSerializer.Deserialize<DespesasMudaram>(message.Payload)!;

        // A split bill counts in units other than the one it was written in: each is judged on its own, always in the same order.
        foreach (var unidade in evento.Meses.GroupBy(m => m.UnidadeId).OrderBy(g => g.Key))
        {
            await avisos.AvaliarAsync(new OrganizationContext(message.Organization.OrganizationId, unidade.Key), [.. unidade.Select(m => m.Mes)], evento.SemOrcamento ?? [], cancellationToken);
        }
    }
}
