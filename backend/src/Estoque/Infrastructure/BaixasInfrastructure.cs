using System.Data.Common;
using Flow4Tech.Estoque.Application;
using Flow4Tech.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Flow4Tech.Estoque.Infrastructure;

/// <summary>Write-offs on PostgreSQL, SQL in sight. Joins the caller's unit of work; never filters on <c>organizacao_id</c> (RLS does). Rows are only inserted.</summary>
public sealed class PostgresBaixaStore : IBaixaStore
{
    public async Task<Baixa?> AcharAsync(Guid organizationId, Guid id, CancellationToken cancellationToken)
    {
        await using var context = new EstoqueDbContext(TenantUnitOfWork.Require(organizationId));
        return await UmaAsync(context, context.Database.SqlQuery<Baixa>($"""
            SELECT b.id AS "Id", b.unidade_id AS "UnidadeId", b.tipo AS "Tipo", b.insumo_id AS "InsumoId", b.produto_id AS "ProdutoId", b.quantidade AS "Quantidade", b.motivo AS "Motivo",
                   b.consumidor AS "Consumidor", b.custo_centavos AS "CustoCentavos", b.custo_completo AS "CustoCompleto", b.usuario_id AS "UsuarioId", b.criada_em AS "CriadaEm", b.chave AS "Chave", e.chave AS "ChaveDoEstorno"
            FROM estoque_baixas b LEFT JOIN estoque_baixa_estornos e ON e.organizacao_id = b.organizacao_id AND e.baixa_id = b.id
            WHERE b.id = {id}
            """), cancellationToken);
    }

    public async Task<Baixa?> PorChaveAsync(Guid organizationId, Guid chave, CancellationToken cancellationToken)
    {
        await using var context = new EstoqueDbContext(TenantUnitOfWork.Require(organizationId));
        return await UmaAsync(context, context.Database.SqlQuery<Baixa>($"""
            SELECT b.id AS "Id", b.unidade_id AS "UnidadeId", b.tipo AS "Tipo", b.insumo_id AS "InsumoId", b.produto_id AS "ProdutoId", b.quantidade AS "Quantidade", b.motivo AS "Motivo",
                   b.consumidor AS "Consumidor", b.custo_centavos AS "CustoCentavos", b.custo_completo AS "CustoCompleto", b.usuario_id AS "UsuarioId", b.criada_em AS "CriadaEm", b.chave AS "Chave", e.chave AS "ChaveDoEstorno"
            FROM estoque_baixas b LEFT JOIN estoque_baixa_estornos e ON e.organizacao_id = b.organizacao_id AND e.baixa_id = b.id
            WHERE b.chave = {chave}
            """), cancellationToken);
    }

    public async Task<IReadOnlyList<(Guid MovimentoId, Guid InsumoId)>> MovimentosAsync(Guid organizationId, Guid baixaId, CancellationToken cancellationToken)
    {
        await using var context = new EstoqueDbContext(TenantUnitOfWork.Require(organizationId));
        var rows = await context.Movimentos.AsNoTracking()
            .Where(m => m.OrigemId == baixaId && m.OrigemTipo == "baixa")
            .Select(m => new { m.Id, m.InsumoId })
            .ToListAsync(cancellationToken);
        return [.. rows.Select(m => (m.Id, m.InsumoId))];
    }

    public async Task GravarAsync(Guid organizationId, Baixa baixa, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(baixa);
        await using var context = new EstoqueDbContext(TenantUnitOfWork.Require(organizationId));
        await InserirAsync(context.Database.ExecuteSqlAsync(
            $"INSERT INTO estoque_baixas (id, organizacao_id, unidade_id, tipo, insumo_id, produto_id, quantidade, motivo, consumidor, custo_centavos, custo_completo, usuario_id, criada_em, chave) VALUES ({baixa.Id}, {organizationId}, {baixa.UnidadeId}, {baixa.Tipo}, {baixa.InsumoId}, {baixa.ProdutoId}, {baixa.Quantidade}, {baixa.Motivo}, {baixa.Consumidor}, {baixa.CustoCentavos}, {baixa.CustoCompleto}, {baixa.UsuarioId}, {baixa.CriadaEm}, {baixa.Chave})",
            cancellationToken));
    }

    public async Task GravarEstornoAsync(Guid organizationId, Guid baixaId, string motivo, Guid usuarioId, DateTimeOffset criadoEm, Guid chave, CancellationToken cancellationToken)
    {
        await using var context = new EstoqueDbContext(TenantUnitOfWork.Require(organizationId));
        await InserirAsync(context.Database.ExecuteSqlAsync(
            $"INSERT INTO estoque_baixa_estornos (organizacao_id, baixa_id, motivo, usuario_id, criado_em, chave) VALUES ({organizationId}, {baixaId}, {motivo}, {usuarioId}, {criadoEm}, {chave})",
            cancellationToken));
    }

    private static async Task InserirAsync(Task<int> insert)
    {
        try
        {
            _ = await insert;
        }
        catch (DbException ex) when (ex.SqlState == "23505")
        {
            throw new BaixaEmConflitoException("Taken meanwhile.", ex);
        }
    }

    private static async Task<Baixa?> UmaAsync(EstoqueDbContext context, IQueryable<Baixa> consulta, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        return (await consulta.ToListAsync(cancellationToken)).SingleOrDefault();
    }
}
