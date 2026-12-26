using Flow4Tech.Cozinha.Application;
using Flow4Tech.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Flow4Tech.Cozinha.Infrastructure;

internal sealed class TempoRow
{
    public Guid PedidoId { get; set; }

    public Guid? PracaId { get; set; }

    public Guid ProdutoId { get; set; }

    public DateTimeOffset EnviadoEm { get; set; }

    public DateTimeOffset? IniciadoEm { get; set; }

    public DateTimeOffset? ProntoEm { get; set; }

    public DateTimeOffset? EntregueEm { get; set; }
}

internal sealed class NomeRow
{
    public Guid Id { get; set; }

    public string Nome { get; set; } = "";
}

/// <summary>The instants of the items on PostgreSQL, read-only and bounded in time like every report. RLS filters the organization.</summary>
public sealed class PostgresTemposDePreparoStore : ITemposDePreparoStore
{
    public async Task<TemposDePreparo> LerAsync(Guid organizationId, Guid unitId, DateTimeOffset desde, DateTimeOffset ate, CancellationToken cancellationToken)
    {
        await using var context = new CozinhaDbContext(TenantUnitOfWork.Require(organizationId));
        _ = await context.Database.ExecuteSqlAsync($"SET LOCAL transaction_read_only = on", cancellationToken);
        _ = await context.Database.ExecuteSqlAsync($"SET LOCAL statement_timeout = '15s'", cancellationToken);
        var itens = await context.Database.SqlQuery<TempoRow>(
            $"""
            SELECT i.pedido_id AS "PedidoId", p.praca_id AS "PracaId", i.produto_id AS "ProdutoId", i.enviado_em AS "EnviadoEm", i.iniciado_em AS "IniciadoEm", i.pronto_em AS "ProntoEm", i.entregue_em AS "EntregueEm"
            FROM itens_de_preparo i JOIN pedidos_de_preparo p ON p.organizacao_id = i.organizacao_id AND p.id = i.pedido_id
            WHERE i.unidade_id = {unitId} AND i.pedido_id IS NOT NULL AND i.enviado_em >= {desde} AND i.enviado_em < {ate} AND i.etapa NOT IN ('cancelado', 'recusado')
            """).ToListAsync(cancellationToken);
        var produtos = await context.Database.SqlQuery<NomeRow>(
            $"""
            SELECT DISTINCT ON (produto_id) produto_id AS "Id", produto_nome AS "Nome" FROM itens_de_preparo
            WHERE unidade_id = {unitId} AND pedido_id IS NOT NULL AND enviado_em >= {desde} AND enviado_em < {ate} ORDER BY produto_id, enviado_em DESC, item_id
            """).ToListAsync(cancellationToken);
        var pracas = await context.Database.SqlQuery<NomeRow>($"""SELECT id AS "Id", nome AS "Nome" FROM pracas""").ToListAsync(cancellationToken);
        return new TemposDePreparo(
            [.. itens.Select(i => new TempoDoItem(i.PedidoId, i.PracaId, i.ProdutoId, i.EnviadoEm, i.IniciadoEm, i.ProntoEm, i.EntregueEm, 0))],
            pracas.ToDictionary(p => p.Id, p => p.Nome),
            produtos.ToDictionary(p => p.Id, p => p.Nome));
    }
}
