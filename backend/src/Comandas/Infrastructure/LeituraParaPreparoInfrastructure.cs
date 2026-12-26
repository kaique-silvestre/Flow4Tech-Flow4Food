using Flow4Tech.Comandas.Application;
using Flow4Tech.Comandas.Domain;
using Flow4Tech.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Flow4Tech.Comandas.Infrastructure;

/// <summary>Reads what the kitchen prepares with a fixed number of queries, however many items there are.</summary>
public sealed class PostgresLeituraParaPreparo : ILeituraParaPreparo
{
    public async Task<ComandaParaPreparo?> DaRodadaAsync(Guid organizationId, Guid unitId, Guid rodadaId, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var rodada = await context.Rodadas.AsNoTracking().Where(r => r.Id == rodadaId && r.UnidadeId == unitId).FirstOrDefaultAsync(cancellationToken);
        return rodada is null ? null : await MontarAsync(context, unitId, rodada.ComandaId, rodadaId, cancellationToken);
    }

    public async Task<ComandaParaPreparo?> DaComandaAsync(Guid organizationId, Guid unitId, Guid comandaId, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        return await MontarAsync(context, unitId, comandaId, null, cancellationToken);
    }

    private static async Task<ComandaParaPreparo?> MontarAsync(MesasDbContext context, Guid unitId, Guid comandaId, Guid? soDaRodada, CancellationToken cancellationToken)
    {
        var comanda = await context.Comandas.AsNoTracking().Where(c => c.Id == comandaId && c.UnidadeId == unitId).FirstOrDefaultAsync(cancellationToken);
        if (comanda is null)
        {
            return null;
        }

        var mesa = comanda.MesaId is { } mesaId ? await context.Mesas.AsNoTracking().Where(m => m.Id == mesaId).Select(m => m.Identificacao).FirstOrDefaultAsync(cancellationToken) : null;
        var garcom = await context.Database.SqlQuery<GarcomRow>($"""SELECT c.id AS "Id", c.nome AS "Nome" FROM contas c WHERE c.id = {comanda.GarcomId}""").ToListAsync(cancellationToken);
        var linhas = await context.Itens.AsNoTracking().Where(i => i.ComandaId == comandaId && (soDaRodada == null || i.RodadaId == soDaRodada)).ToListAsync(cancellationToken);
        var escolhas = await PostgresRodadasStore.EscolhasAsync(context, linhas, cancellationToken);
        var rodadaIds = linhas.Select(i => i.RodadaId).Distinct().ToList();
        var enviadas = await context.Rodadas.AsNoTracking().Where(r => rodadaIds.Contains(r.Id)).ToDictionaryAsync(r => r.Id, r => r.EnviadaEm, cancellationToken);
        var itens = linhas
            .Select(i => new ItemParaPreparo(i.Id, i.RodadaId, enviadas[i.RodadaId], i.Posicao, i.ProdutoId, i.ProdutoNome, i.Quantidade, [.. escolhas[i.Id].Select(o => o.Nome)], i.Observacao, i.Assento, i.Tipo, RegrasDeRodada.EstadoDe(i.Estado) == EstadoDoItem.Cancelado))
            .OrderBy(i => i.EnviadaEm).ThenBy(i => i.RodadaId).ThenBy(i => i.Posicao)
            .ToList();
        return new ComandaParaPreparo(comanda.Id, comanda.Numero, comanda.Identificacao, comanda.MesaId, mesa, comanda.GarcomId, garcom.SingleOrDefault()?.Nome ?? string.Empty, itens);
    }
}
