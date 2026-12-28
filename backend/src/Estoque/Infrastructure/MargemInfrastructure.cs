using Flow4Tech.Estoque.Application;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Kernel;
using Microsoft.EntityFrameworkCore;

namespace Flow4Tech.Estoque.Infrastructure;

internal sealed class AlvoDeMargemRow
{
    public Guid? ProdutoId { get; set; }

    public Guid? CategoriaId { get; set; }

    public int Percentual { get; set; }
}

/// <summary>The target margins on PostgreSQL. Joins the caller's unit of work; never filters on <c>organizacao_id</c> (RLS does).</summary>
public sealed class PostgresMargemStore : IMargemStore
{
    public async Task TravarAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        await using var context = new EstoqueDbContext(TenantUnitOfWork.Require(organizationId));
        var chave = $"margens-alvo:{organizationId:D}";
        await context.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({chave}, 0))", cancellationToken);
    }

    public async Task<AlvosDefinidos> ListarAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        await using var context = new EstoqueDbContext(TenantUnitOfWork.Require(organizationId));
        var rows = await context.Database.SqlQuery<AlvoDeMargemRow>($"""SELECT produto_id AS "ProdutoId", categoria_id AS "CategoriaId", percentual AS "Percentual" FROM margens_alvo""").ToListAsync(cancellationToken);
        return new AlvosDefinidos(
            rows.Where(r => r.ProdutoId is not null).ToDictionary(r => r.ProdutoId!.Value, r => r.Percentual),
            rows.Where(r => r.CategoriaId is not null).ToDictionary(r => r.CategoriaId!.Value, r => r.Percentual));
    }

    public async Task DefinirAsync(Guid organizationId, AlvoConfigurado alvo, int? percentual, Guid por, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(alvo);
        await using var context = new EstoqueDbContext(TenantUnitOfWork.Require(organizationId));
        Guid? produto = alvo.EhCategoria ? null : alvo.Id;
        Guid? categoria = alvo.EhCategoria ? alvo.Id : null;
        await context.Database.ExecuteSqlAsync($"DELETE FROM margens_alvo WHERE produto_id = {produto}::uuid OR categoria_id = {categoria}::uuid", cancellationToken);
        if (percentual is { } p)
        {
            await context.Database.ExecuteSqlAsync(
                $"INSERT INTO margens_alvo (id, organizacao_id, produto_id, categoria_id, percentual, definido_por, definido_em) VALUES ({EntityId.New().Value}, {organizationId}, {produto}, {categoria}, {p}, {por}, {now})",
                cancellationToken);
        }
    }
}
