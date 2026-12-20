using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Pagamentos.Application;
using Microsoft.EntityFrameworkCore;

namespace Flow4Tech.Pagamentos.Infrastructure;

internal sealed class RecebimentoDeFiadoRow
{
    public Guid Id { get; set; }

    public string Metodo { get; set; } = "";

    public long ValorCentavos { get; set; }

    public Guid OperadorId { get; set; }

    public DateTimeOffset RegistradoEm { get; set; }
}

/// <summary>The payments, refunds and credit settlements of a unit in an instant window, read from the tables (RLS filters the organization; the unit is a parameter taken from the session).</summary>
public sealed class PostgresLeituraDePagamentosDoPeriodo : ILeituraDePagamentosDoPeriodo
{
    public async Task<MovimentosDoPeriodo> ListarAsync(Guid organizationId, Guid unitId, DateTimeOffset desde, DateTimeOffset ate, int limite, CancellationToken cancellationToken)
    {
        await using var context = new PagamentosDbContext(TenantUnitOfWork.Require(organizationId));
        var pagamentos = await context.Pagamentos.AsNoTracking()
            .Where(p => p.UnidadeId == unitId && p.Estado == "confirmado" && p.RegistradoEm >= desde && p.RegistradoEm < ate)
            .OrderBy(p => p.RegistradoEm).ThenBy(p => p.Id)
            .Take(limite)
            .Select(p => new PagamentoDoPeriodo(p.Id, p.ComandaId, p.Metodo, p.RecebidoCentavos, p.AplicadoCentavos, p.TrocoCentavos, p.GorjetaCentavos, p.OperadorId, p.RegistradoEm))
            .ToListAsync(cancellationToken);

        var estornos = await (
            from e in context.Estornos.AsNoTracking()
            join p in context.Pagamentos.AsNoTracking() on e.PagamentoId equals p.Id
            where e.UnidadeId == unitId && e.RegistradoEm >= desde && e.RegistradoEm < ate
            orderby e.RegistradoEm, e.Id
            select new EstornoDoPeriodo(e.Id, e.PagamentoId, e.ComandaId, p.Metodo, e.ValorCentavos, e.OperadorId, e.RegistradoEm)).Take(limite).ToListAsync(cancellationToken);

        // A built-in method is named by its key (as in a payment), a custom one by the name it carried when the money came in.
        var recebimentos = await context.Database.SqlQuery<RecebimentoDeFiadoRow>(
            $"""
            SELECT l.id AS "Id", COALESCE(m.chave, l.metodo_nome) AS "Metodo", -l.valor_centavos AS "ValorCentavos", l.operador_id AS "OperadorId", l.registrado_em AS "RegistradoEm"
            FROM lancamentos_fiado l
            LEFT JOIN metodos_pagamento m ON m.organizacao_id = l.organizacao_id AND m.id = l.metodo_id
            WHERE l.unidade_id = {unitId} AND l.tipo = 'recebimento' AND l.registrado_em >= {desde} AND l.registrado_em < {ate}
            ORDER BY l.registrado_em, l.id
            LIMIT {limite}
            """).ToListAsync(cancellationToken);

        return new MovimentosDoPeriodo(pagamentos, estornos, [.. recebimentos.Select(r => new RecebimentoDeFiadoDoPeriodo(r.Id, r.Metodo, r.ValorCentavos, r.OperadorId, r.RegistradoEm))]);
    }
}
