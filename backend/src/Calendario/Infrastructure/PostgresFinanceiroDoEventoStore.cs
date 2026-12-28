using Flow4Tech.Calendario.Application;
using Flow4Tech.Calendario.Domain;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Kernel;
using Microsoft.EntityFrameworkCore;

namespace Flow4Tech.Calendario.Infrastructure;

internal sealed class FinanceiroRow
{
    public Guid Id { get; set; }

    public Guid OrganizacaoId { get; set; }

    public Guid ItemId { get; set; }

    public DateOnly? DataOriginal { get; set; }

    public string? Tipo { get; set; }

    public string? Atracao { get; set; }

    public long? CouvertCentavos { get; set; }

    public Guid? CouvertProdutoId { get; set; }

    public long? ConsumacaoMinimaCentavos { get; set; }

    public int Versao { get; set; }

    public Guid AtualizadoPor { get; set; }

    public DateTimeOffset AtualizadoEm { get; set; }
}

internal sealed class CustoRow
{
    public Guid OrganizacaoId { get; set; }

    public Guid FinanceiroId { get; set; }

    public Guid Id { get; set; }

    public int Ordem { get; set; }

    public string Descricao { get; set; } = "";

    public long? PrevistoCentavos { get; set; }

    public long? RealCentavos { get; set; }
}

internal sealed class ContaDoCustoRow
{
    public Guid Id { get; set; }

    public Guid OrganizacaoId { get; set; }

    public Guid ItemId { get; set; }

    public DateOnly? DataOriginal { get; set; }

    public Guid CustoId { get; set; }

    public Guid ContaId { get; set; }

    public Guid GeradaPor { get; set; }

    public DateTimeOffset GeradaEm { get; set; }
}

/// <summary>The money side of the events on PostgreSQL. Joins the caller's unit of work; never filters on <c>organizacao_id</c> (RLS does).</summary>
internal sealed class PostgresFinanceiroDoEventoStore : IFinanceiroDoEventoStore
{
    private const int LimiteDeSugestoes = 50;

    public async Task<bool> TravarItemAsync(Guid organizationId, Guid itemId, CancellationToken cancellationToken)
    {
        await using var context = new CalendarioDbContext(TenantUnitOfWork.Require(organizationId));
        return (await context.Database.SqlQuery<Guid>($"SELECT id AS \"Value\" FROM calendario_itens WHERE id = {itemId} AND excluido_em IS NULL FOR UPDATE").ToListAsync(cancellationToken)).Count == 1;
    }

    public Task<IReadOnlyList<FinanceiroDoEvento>> ListarAsync(Guid organizationId, Guid itemId, CancellationToken cancellationToken) => ListarDosItensAsync(organizationId, [itemId], cancellationToken);

    public async Task<IReadOnlyList<FinanceiroDoEvento>> ListarDosItensAsync(Guid organizationId, IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken)
    {
        await using var context = new CalendarioDbContext(TenantUnitOfWork.Require(organizationId));
        var rows = await context.Financeiros.AsNoTracking().Where(f => itemIds.Contains(f.ItemId)).ToListAsync(cancellationToken);
        var ids = rows.Select(r => r.Id).ToArray();
        var custos = (await context.Custos.AsNoTracking().Where(c => ids.Contains(c.FinanceiroId)).OrderBy(c => c.Ordem).ToListAsync(cancellationToken)).ToLookup(c => c.FinanceiroId);
        return
        [
            .. rows.Select(r => new FinanceiroDoEvento(
                r.Id,
                r.ItemId,
                r.DataOriginal,
                r.Tipo,
                r.Atracao,
                r.CouvertCentavos,
                r.CouvertProdutoId,
                r.ConsumacaoMinimaCentavos,
                [.. custos[r.Id].Select(c => new CustoDoEvento(c.Id, c.Descricao, c.PrevistoCentavos, c.RealCentavos))],
                r.Versao)),
        ];
    }

    public async Task<bool> GravarAsync(Guid organizationId, FinanceiroDoEvento financeiro, int versaoEsperada, Guid autor, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(financeiro);
        var f = financeiro;
        await using var context = new CalendarioDbContext(TenantUnitOfWork.Require(organizationId));
        var gravou = versaoEsperada == 0
            ? await context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO eventos_financeiro (id, organizacao_id, item_id, data_original, tipo, atracao, couvert_centavos, couvert_produto_id, consumacao_minima_centavos, versao, atualizado_por, atualizado_em)
                VALUES ({f.Id}, {organizationId}, {f.ItemId}, {f.DataOriginal}, {f.Tipo}, {f.Atracao}, {f.CouvertCentavos}, {f.CouvertProdutoId}, {f.ConsumacaoMinimaCentavos}, {f.Versao}, {autor}, {now})
                ON CONFLICT DO NOTHING
                """,
                cancellationToken)
            : await context.Financeiros.Where(x => x.Id == f.Id && x.Versao == versaoEsperada).ExecuteUpdateAsync(
                s => s.SetProperty(x => x.Tipo, f.Tipo)
                    .SetProperty(x => x.Atracao, f.Atracao)
                    .SetProperty(x => x.CouvertCentavos, f.CouvertCentavos)
                    .SetProperty(x => x.CouvertProdutoId, f.CouvertProdutoId)
                    .SetProperty(x => x.ConsumacaoMinimaCentavos, f.ConsumacaoMinimaCentavos)
                    .SetProperty(x => x.Versao, f.Versao)
                    .SetProperty(x => x.AtualizadoPor, autor)
                    .SetProperty(x => x.AtualizadoEm, now),
                cancellationToken);
        if (gravou != 1)
        {
            return false;
        }

        await context.Custos.Where(c => c.FinanceiroId == f.Id).ExecuteDeleteAsync(cancellationToken);
        context.Custos.AddRange(f.Custos.Select((c, ordem) => new CustoRow { OrganizacaoId = organizationId, FinanceiroId = f.Id, Id = c.Id, Ordem = ordem, Descricao = c.Descricao, PrevistoCentavos = c.PrevistoCentavos, RealCentavos = c.RealCentavos }));
        await context.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task MoverAsync(Guid organizationId, Guid id, Guid itemId, DateOnly? dataOriginal, CancellationToken cancellationToken)
    {
        await using var context = new CalendarioDbContext(TenantUnitOfWork.Require(organizationId));
        await context.Financeiros.Where(f => f.Id == id).ExecuteUpdateAsync(s => s.SetProperty(f => f.ItemId, itemId).SetProperty(f => f.DataOriginal, dataOriginal), cancellationToken);
    }

    public async Task RemoverAsync(Guid organizationId, Guid id, CancellationToken cancellationToken)
    {
        await using var context = new CalendarioDbContext(TenantUnitOfWork.Require(organizationId));
        await context.Financeiros.Where(f => f.Id == id).ExecuteDeleteAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ContaDoCusto>> ContasAsync(Guid organizationId, Guid itemId, CancellationToken cancellationToken)
    {
        await using var context = new CalendarioDbContext(TenantUnitOfWork.Require(organizationId));
        return [.. (await context.ContasDosCustos.AsNoTracking().Where(c => c.ItemId == itemId).ToListAsync(cancellationToken)).Select(c => new ContaDoCusto(c.CustoId, c.DataOriginal, c.ContaId))];
    }

    public async Task VincularContaAsync(Guid organizationId, Guid itemId, ContaDoCusto conta, Guid autor, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(conta);
        await using var context = new CalendarioDbContext(TenantUnitOfWork.Require(organizationId));
        _ = await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO eventos_financeiro_contas (id, organizacao_id, item_id, data_original, custo_id, conta_id, gerada_por, gerada_em)
            VALUES ({EntityId.New().Value}, {organizationId}, {itemId}, {conta.DataOriginal}, {conta.CustoId}, {conta.ContaId}, {autor}, {now})
            ON CONFLICT (organizacao_id, item_id, custo_id, data_original) DO UPDATE SET conta_id = EXCLUDED.conta_id, gerada_por = EXCLUDED.gerada_por, gerada_em = EXCLUDED.gerada_em
            """,
            cancellationToken);
    }

    public async Task MoverContasAsync(Guid organizationId, Guid itemId, DateOnly? dataOriginal, Guid paraItem, DateOnly? paraData, CancellationToken cancellationToken)
    {
        await using var context = new CalendarioDbContext(TenantUnitOfWork.Require(organizationId));
        await context.ContasDosCustos
            .Where(c => c.ItemId == itemId && c.DataOriginal == dataOriginal && !context.ContasDosCustos.Any(d => d.ItemId == paraItem && d.DataOriginal == paraData && d.CustoId == c.CustoId))
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.ItemId, paraItem).SetProperty(c => c.DataOriginal, paraData), cancellationToken);
    }

    public async Task<SugestoesDoEvento> SugestoesAsync(Guid organizationId, Guid unidadeId, CancellationToken cancellationToken)
    {
        await using var context = new CalendarioDbContext(TenantUnitOfWork.Require(organizationId));
        var daUnidade = context.Financeiros.AsNoTracking().Where(f => context.Itens.Any(i => i.Id == f.ItemId && i.UnidadeId == unidadeId && i.Visibilidade != RegrasDoCalendario.VisibilidadePessoal));
        var tipos = await daUnidade.Where(f => f.Tipo != null).Select(f => f.Tipo!).Distinct().OrderBy(t => t).Take(LimiteDeSugestoes).ToListAsync(cancellationToken);
        var atracoes = await daUnidade.Where(f => f.Atracao != null).Select(f => f.Atracao!).Distinct().OrderBy(a => a).Take(LimiteDeSugestoes).ToListAsync(cancellationToken);
        return new SugestoesDoEvento(tipos, atracoes);
    }
}
