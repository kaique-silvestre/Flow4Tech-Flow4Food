using Flow4Tech.Comandas.Application;
using Flow4Tech.Comandas.Domain;
using Flow4Tech.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Flow4Tech.Comandas.Infrastructure;

/// <summary>Set queries only: the comandas with a line launched in the window, then ALL their lines and discounts (a discount of the comanda is shared among every line, not only the ones of the window).</summary>
public sealed class PostgresLeituraDeVendasDaJanela(IConsumosStore consumos) : ILeituraDeVendasDaJanela
{
    public async Task<VendasDaJanela> LerAsync(Guid organizationId, Guid unitId, DateTimeOffset desde, DateTimeOffset ate, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var daJanela = await (
            from r in context.Rodadas.AsNoTracking()
            join i in context.Itens.AsNoTracking() on r.Id equals i.RodadaId
            join c in context.Comandas.AsNoTracking() on i.ComandaId equals c.Id
            where r.UnidadeId == unitId && r.EnviadaEm >= desde && r.EnviadaEm < ate && r.DesfeitaEm == null && i.Estado == "lancado" && (c.Estado == "aberta" || c.Estado == "fechada")
            select new { ItemId = i.Id, ComandaId = c.Id, Fechada = c.Estado == "fechada" }).ToListAsync(cancellationToken);
        var abertas = daJanela.Where(x => !x.Fechada).Select(x => x.ComandaId).Distinct().Count();
        var naJanela = daJanela.Where(x => x.Fechada).Select(x => x.ItemId).ToHashSet();
        var fechadas = daJanela.Where(x => x.Fechada).Select(x => x.ComandaId).Distinct().ToList();
        if (fechadas.Count == 0)
        {
            return new VendasDaJanela(0, abertas, []);
        }

        var linhas = await context.Itens.AsNoTracking().Where(i => fechadas.Contains(i.ComandaId)).ToListAsync(cancellationToken);
        var escolhas = await PostgresRodadasStore.EscolhasAsync(context, linhas, cancellationToken);
        var itens = linhas.Select(i => PostgresRodadasStore.ParaItem(i, escolhas)).ToList();
        var descontos = (await context.Descontos.AsNoTracking().Where(d => fechadas.Contains(d.ComandaId)).OrderBy(d => d.CriadoEm).ThenBy(d => d.Id).ToListAsync(cancellationToken))
            .Select(d => new Desconto(d.Id, d.ComandaId, d.ItemId, RegrasDeDesconto.Forma(d.Forma), d.Percentual, d.ValorCentavos, d.AplicadoCentavos, d.Motivo, d.CriadoPor, d.CriadoEm, d.PromocaoId))
            .ToLookup(d => d.ComandaId);
        var liquidos = itens.GroupBy(i => i.ComandaId).SelectMany(g => RegrasDeDesconto.LiquidoPorItem(g.OrderBy(i => i.Id), descontos[g.Key])).ToDictionary();
        var vendidos = itens.Where(i => naJanela.Contains(i.Id) && i.Tipo == TipoDoItem.Normal).ToList();
        var fichas = (await consumos.ListarAsync(organizationId, [.. vendidos.Select(i => i.Id)], cancellationToken)).ToDictionary(f => f.ItemId);
        return new VendasDaJanela(
            fechadas.Count,
            abertas,
            [.. vendidos
                .GroupBy(i => i.ProdutoId)
                .Select(g => new ProdutoVendidoNaJanela(
                    g.Key,
                    g.Max(i => i.ProdutoNome)!,
                    g.Sum(i => (long)i.Quantidade),
                    g.Sum(i => liquidos[i.Id]),
                    g.Sum(i => fichas.GetValueOrDefault(i.Id)?.CustoPara(i.Quantidade) ?? 0),
                    g.All(i => fichas.GetValueOrDefault(i.Id)?.CustoCompleto ?? false)))
                .OrderByDescending(p => p.LiquidoCentavos).ThenBy(p => p.ProdutoId)]);
    }
}
