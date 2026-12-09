using Flow4Tech.Estoque.Application;
using Flow4Tech.Estoque.Domain;
using Flow4Tech.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Flow4Tech.Estoque.Infrastructure;

internal sealed class FichaRow
{
    public Guid OrganizacaoId { get; set; }

    public Guid Id { get; set; }

    public string Tipo { get; set; } = "";

    public string? Nome { get; set; }

    public string? Unidade { get; set; }

    public decimal Rendimento { get; set; }

    public int Versao { get; set; }

    public DateTimeOffset AtualizadoEm { get; set; }

    public static void Mapear(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<FichaRow>(e =>
        {
            e.ToTable("fichas");
            e.HasKey(x => new { x.OrganizacaoId, x.Id });
            e.Property(x => x.OrganizacaoId).HasColumnName("organizacao_id");
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.Tipo).HasColumnName("tipo");
            e.Property(x => x.Nome).HasColumnName("nome");
            e.Property(x => x.Unidade).HasColumnName("unidade");
            e.Property(x => x.Rendimento).HasColumnName("rendimento").HasColumnType("numeric(18,6)");
            e.Property(x => x.Versao).HasColumnName("versao");
            e.Property(x => x.AtualizadoEm).HasColumnName("atualizado_em");
        });
        modelBuilder.Entity<FichaItemRow>(e =>
        {
            e.ToTable("ficha_itens");
            e.HasKey(x => new { x.OrganizacaoId, x.FichaId, x.Posicao });
            e.Property(x => x.OrganizacaoId).HasColumnName("organizacao_id");
            e.Property(x => x.FichaId).HasColumnName("ficha_id");
            e.Property(x => x.Posicao).HasColumnName("posicao");
            e.Property(x => x.InsumoId).HasColumnName("insumo_id");
            e.Property(x => x.ReceitaId).HasColumnName("receita_id");
            e.Property(x => x.Quantidade).HasColumnName("quantidade").HasColumnType("numeric(18,6)");
            e.Property(x => x.PerdaPercentual).HasColumnName("perda_percentual").HasColumnType("numeric(5,2)");
        });
    }
}

internal sealed class FichaItemRow
{
    public Guid OrganizacaoId { get; set; }

    public Guid FichaId { get; set; }

    public int Posicao { get; set; }

    public Guid? InsumoId { get; set; }

    public Guid? ReceitaId { get; set; }

    public decimal Quantidade { get; set; }

    public decimal PerdaPercentual { get; set; }
}

/// <summary>The recipes on PostgreSQL. Joins the caller's unit of work.</summary>
public sealed class PostgresFichaStore : IFichaStore
{
    public async Task TravarAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        await using var context = new EstoqueDbContext(TenantUnitOfWork.Require(organizationId));
        var chave = $"fichas:{organizationId:D}";
        await context.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({chave}, 0))", cancellationToken);
    }

    public async Task<IReadOnlyList<Ficha>> ListarAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        await using var context = new EstoqueDbContext(TenantUnitOfWork.Require(organizationId));
        var fichas = await context.Set<FichaRow>().AsNoTracking().OrderBy(f => f.Nome).ThenBy(f => f.Id).ToListAsync(cancellationToken);
        var itens = (await context.Set<FichaItemRow>().AsNoTracking().OrderBy(i => i.Posicao).ToListAsync(cancellationToken)).ToLookup(i => i.FichaId);
        return [.. fichas.Select(f => new Ficha(f.Id, f.Tipo, f.Nome, f.Unidade, f.Rendimento, f.Versao, [.. itens[f.Id].Select(i => new Componente(i.InsumoId, i.ReceitaId, i.Quantidade, i.PerdaPercentual))]))];
    }

    public async Task<bool> NomeEmUsoAsync(Guid organizationId, string nome, Guid exceto, CancellationToken cancellationToken)
    {
        await using var context = new EstoqueDbContext(TenantUnitOfWork.Require(organizationId));
        return await context.Database.SqlQuery<bool>($"SELECT EXISTS (SELECT 1 FROM fichas WHERE tipo = 'receita' AND normaliza_busca(nome) = normaliza_busca({nome}) AND id <> {exceto}) AS \"Value\"").SingleAsync(cancellationToken);
    }

    public async Task GravarAsync(Guid organizationId, Ficha ficha, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ficha);
        await using var context = new EstoqueDbContext(TenantUnitOfWork.Require(organizationId));
        await context.Set<FichaItemRow>().Where(i => i.FichaId == ficha.Id).ExecuteDeleteAsync(cancellationToken);
        var existe = await context.Set<FichaRow>().AnyAsync(f => f.Id == ficha.Id, cancellationToken);
        var row = new FichaRow { OrganizacaoId = organizationId, Id = ficha.Id, Tipo = ficha.Tipo, Nome = ficha.Nome, Unidade = ficha.Unidade, Rendimento = ficha.Rendimento, Versao = ficha.Versao, AtualizadoEm = now };
        context.Entry(row).State = existe ? EntityState.Modified : EntityState.Added;
        await context.SaveChangesAsync(cancellationToken);
        context.AddRange(ficha.Itens.Select((i, posicao) => new FichaItemRow
        {
            OrganizacaoId = organizationId,
            FichaId = ficha.Id,
            Posicao = posicao,
            InsumoId = i.InsumoId,
            ReceitaId = i.ReceitaId,
            Quantidade = i.Quantidade,
            PerdaPercentual = i.PerdaPercentual,
        }));
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task RemoverAsync(Guid organizationId, Guid id, CancellationToken cancellationToken)
    {
        await using var context = new EstoqueDbContext(TenantUnitOfWork.Require(organizationId));
        await context.Set<FichaItemRow>().Where(i => i.FichaId == id).ExecuteDeleteAsync(cancellationToken);
        await context.Set<FichaRow>().Where(f => f.Id == id).ExecuteDeleteAsync(cancellationToken);
    }
}
