using Flow4Tech.Comandas.Application;
using Flow4Tech.Comandas.Domain;
using Flow4Tech.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Flow4Tech.Comandas.Infrastructure;

/// <summary>Reads the comandas of a unit in a window with three set queries (comandas, items with their options, discounts): the number of commands does not grow with the number of comandas.</summary>
public sealed class PostgresLeituraDeComandasDoPeriodo : ILeituraDeComandasDoPeriodo
{
    public async Task<IReadOnlyList<ComandaDoPeriodo>> EncerradasAsync(Guid organizationId, Guid unitId, DateTimeOffset desde, DateTimeOffset ate, int limite, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var comandas = await context.Comandas.AsNoTracking()
            .Where(c => c.UnidadeId == unitId && ((c.Estado != "aberta" && c.FechadaEm >= desde && c.FechadaEm < ate) || (c.Estado == "aberta" && c.AbertaEm >= desde && c.AbertaEm < ate)))
            .OrderBy(c => c.FechadaEm ?? c.AbertaEm).ThenBy(c => c.Id)
            .Take(limite)
            .ToListAsync(cancellationToken);
        var fechadas = comandas.Where(c => c.Estado == "fechada").Select(c => c.Id).ToList();
        var itens = fechadas.Count == 0 ? [] : await context.Itens.AsNoTracking().Where(i => fechadas.Contains(i.ComandaId)).ToListAsync(cancellationToken);
        var escolhas = await PostgresRodadasStore.EscolhasAsync(context, itens, cancellationToken);
        var descontos = fechadas.Count == 0 ? [] : await context.Descontos.AsNoTracking().Where(d => fechadas.Contains(d.ComandaId)).OrderBy(d => d.CriadoEm).ThenBy(d => d.Id).ToListAsync(cancellationToken);
        var itensPorComanda = itens.Select(i => PostgresRodadasStore.ParaItem(i, escolhas)).ToLookup(i => i.ComandaId);
        var descontosPorComanda = descontos
            .Select(d => new Desconto(d.Id, d.ComandaId, d.ItemId, RegrasDeDesconto.Forma(d.Forma), d.Percentual, d.ValorCentavos, d.AplicadoCentavos, d.Motivo, d.CriadoPor, d.CriadoEm, d.PromocaoId))
            .ToLookup(d => d.ComandaId);

        return [.. comandas.Select(c =>
        {
            var conta = c.Estado == "fechada"
                ? RegrasDeComanda.Conta(RegrasDeRodada.Consumo(itensPorComanda[c.Id]), c.TaxaServicoPercentual, c.TaxaServicoRemovida, 0, RegrasDeDesconto.Calcular(itensPorComanda[c.Id], descontosPorComanda[c.Id]).TotalCentavos)
                : null;
            return new ComandaDoPeriodo(c.Id, c.Numero, c.Estado, c.AbertaEm, c.FechadaEm, c.GarcomId, conta?.ConsumoCentavos ?? 0, conta?.DescontoCentavos ?? 0, conta?.TaxaServicoCentavos ?? 0, conta?.TotalCentavos ?? 0);
        })];
    }

    public async Task<IReadOnlyDictionary<Guid, NumeroDaComanda>> NumerosAsync(Guid organizationId, Guid unitId, IReadOnlyCollection<Guid> comandaIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(comandaIds);
        if (comandaIds.Count == 0)
        {
            return new Dictionary<Guid, NumeroDaComanda>();
        }

        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var ids = comandaIds.ToList();
        var rows = await context.Comandas.AsNoTracking().Where(c => c.UnidadeId == unitId && ids.Contains(c.Id)).Select(c => new { c.Id, c.Numero, c.DiaOperacional }).ToListAsync(cancellationToken);
        return rows.ToDictionary(r => r.Id, r => new NumeroDaComanda(r.Numero, r.DiaOperacional));
    }
}
