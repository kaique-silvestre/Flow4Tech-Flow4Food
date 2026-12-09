using Flow4Tech.Estoque.Application;
using Flow4Tech.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Flow4Tech.Estoque.Infrastructure;

internal sealed class ContagemRow
{
    public Guid Id { get; set; }

    public Guid OrganizacaoId { get; set; }

    public Guid UnidadeId { get; set; }

    public string Situacao { get; set; } = "";

    public Guid AbertaPor { get; set; }

    public DateTimeOffset AbertaEm { get; set; }

    public Guid? EnviadaPor { get; set; }

    public DateTimeOffset? EnviadaEm { get; set; }

    public Guid? DecididaPor { get; set; }

    public DateTimeOffset? DecididaEm { get; set; }

    public string? Motivo { get; set; }

    public static void Mapear(ModelBuilder modelBuilder) => modelBuilder.Entity<ContagemRow>(e =>
    {
        e.ToTable("estoque_contagens");
        e.HasKey(x => x.Id);
        e.Property(x => x.Id).HasColumnName("id");
        e.Property(x => x.OrganizacaoId).HasColumnName("organizacao_id");
        e.Property(x => x.UnidadeId).HasColumnName("unidade_id");
        e.Property(x => x.Situacao).HasColumnName("situacao");
        e.Property(x => x.AbertaPor).HasColumnName("aberta_por");
        e.Property(x => x.AbertaEm).HasColumnName("aberta_em");
        e.Property(x => x.EnviadaPor).HasColumnName("enviada_por");
        e.Property(x => x.EnviadaEm).HasColumnName("enviada_em");
        e.Property(x => x.DecididaPor).HasColumnName("decidida_por");
        e.Property(x => x.DecididaEm).HasColumnName("decidida_em");
        e.Property(x => x.Motivo).HasColumnName("motivo");
    });

    public Contagem Mapa() => new(Id, UnidadeId, Situacao, AbertaPor, AbertaEm, EnviadaPor, EnviadaEm, DecididaPor, DecididaEm, Motivo);
}

internal sealed class LinhaDaContagemRow
{
    public Guid OrganizacaoId { get; set; }

    public Guid ContagemId { get; set; }

    public Guid InsumoId { get; set; }

    public decimal Contado { get; set; }

    public decimal SaldoNoMomento { get; set; }

    public decimal ReservadoNoMomento { get; set; }

    public long SequenciaNoMomento { get; set; }

    public Guid ContadoPor { get; set; }

    public DateTimeOffset ContadoEm { get; set; }

    public long? ValorDoAjusteCentavos { get; set; }

    public static void Mapear(ModelBuilder modelBuilder) => modelBuilder.Entity<LinhaDaContagemRow>(e =>
    {
        e.ToTable("estoque_contagem_itens");
        e.HasKey(x => new { x.OrganizacaoId, x.ContagemId, x.InsumoId });
        e.Property(x => x.OrganizacaoId).HasColumnName("organizacao_id");
        e.Property(x => x.ContagemId).HasColumnName("contagem_id");
        e.Property(x => x.InsumoId).HasColumnName("insumo_id");
        e.Property(x => x.Contado).HasColumnName("contado").HasColumnType("numeric(18,6)");
        e.Property(x => x.SaldoNoMomento).HasColumnName("saldo_no_momento").HasColumnType("numeric(18,6)");
        e.Property(x => x.ReservadoNoMomento).HasColumnName("reservado_no_momento").HasColumnType("numeric(18,6)");
        e.Property(x => x.SequenciaNoMomento).HasColumnName("sequencia_no_momento");
        e.Property(x => x.ContadoPor).HasColumnName("contado_por");
        e.Property(x => x.ContadoEm).HasColumnName("contado_em");
        e.Property(x => x.ValorDoAjusteCentavos).HasColumnName("valor_do_ajuste_centavos");
    });
}

/// <summary>The counts on PostgreSQL. Joins the caller's unit of work; never filters on <c>organizacao_id</c> (RLS does).</summary>
public sealed class PostgresContagemStore : IContagemStore
{
    public async Task<IReadOnlyList<Contagem>> ListarAsync(Guid organizationId, Guid unitId, int limite, CancellationToken cancellationToken)
    {
        await using var context = new EstoqueDbContext(TenantUnitOfWork.Require(organizationId));
        var rows = await context.Set<ContagemRow>().AsNoTracking().Where(c => c.UnidadeId == unitId).OrderByDescending(c => c.AbertaEm).ThenByDescending(c => c.Id).Take(limite).ToListAsync(cancellationToken);
        return [.. rows.Select(r => r.Mapa())];
    }

    public async Task<Contagem?> AcharAsync(Guid organizationId, Guid id, bool travar, CancellationToken cancellationToken)
    {
        await using var context = new EstoqueDbContext(TenantUnitOfWork.Require(organizationId));
        var consulta = travar
            ? context.Set<ContagemRow>().FromSql($"SELECT * FROM estoque_contagens WHERE id = {id} FOR UPDATE")
            : context.Set<ContagemRow>().Where(c => c.Id == id);
        return (await consulta.AsNoTracking().ToListAsync(cancellationToken)).SingleOrDefault()?.Mapa();
    }

    public async Task<bool> AbrirAsync(Guid organizationId, Contagem contagem, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(contagem);
        await using var context = new EstoqueDbContext(TenantUnitOfWork.Require(organizationId));

        // The partial unique index is what refuses a second one; DO NOTHING keeps the transaction usable.
        return await context.Database.ExecuteSqlAsync(
            $"INSERT INTO estoque_contagens (id, organizacao_id, unidade_id, situacao, aberta_por, aberta_em) VALUES ({contagem.Id}, {organizationId}, {contagem.UnidadeId}, {contagem.Situacao}, {contagem.AbertaPor}, {contagem.AbertaEm}) ON CONFLICT DO NOTHING",
            cancellationToken) == 1;
    }

    public async Task GravarAsync(Guid organizationId, Contagem contagem, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(contagem);
        await using var context = new EstoqueDbContext(TenantUnitOfWork.Require(organizationId));
        _ = await context.Set<ContagemRow>().Where(c => c.Id == contagem.Id).ExecuteUpdateAsync(
            s => s.SetProperty(c => c.Situacao, contagem.Situacao)
                .SetProperty(c => c.EnviadaPor, contagem.EnviadaPor)
                .SetProperty(c => c.EnviadaEm, contagem.EnviadaEm)
                .SetProperty(c => c.DecididaPor, contagem.DecididaPor)
                .SetProperty(c => c.DecididaEm, contagem.DecididaEm)
                .SetProperty(c => c.Motivo, contagem.Motivo),
            cancellationToken);
    }

    public async Task<long> UltimaSequenciaAsync(Guid organizationId, Guid unitId, Guid insumoId, CancellationToken cancellationToken)
    {
        await using var context = new EstoqueDbContext(TenantUnitOfWork.Require(organizationId));
        return await context.Saldos.AsNoTracking().Where(s => s.UnidadeId == unitId && s.InsumoId == insumoId).Select(s => s.UltimaSequencia).SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<LinhaDaContagem>> LinhasAsync(Guid organizationId, Guid contagemId, CancellationToken cancellationToken)
    {
        await using var context = new EstoqueDbContext(TenantUnitOfWork.Require(organizationId));
        var rows = await context.Set<LinhaDaContagemRow>().AsNoTracking().Where(l => l.ContagemId == contagemId).OrderBy(l => l.InsumoId).ToListAsync(cancellationToken);
        return [.. rows.Select(r => new LinhaDaContagem(r.InsumoId, r.Contado, r.SaldoNoMomento, r.ReservadoNoMomento, r.SequenciaNoMomento, r.ContadoPor, r.ContadoEm, r.ValorDoAjusteCentavos))];
    }

    public async Task GravarLinhaAsync(Guid organizationId, Guid contagemId, LinhaDaContagem linha, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(linha);
        await using var context = new EstoqueDbContext(TenantUnitOfWork.Require(organizationId));
        _ = await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO estoque_contagem_itens (organizacao_id, contagem_id, insumo_id, contado, saldo_no_momento, reservado_no_momento, sequencia_no_momento, contado_por, contado_em, valor_do_ajuste_centavos)
            VALUES ({organizationId}, {contagemId}, {linha.InsumoId}, {linha.Contado}, {linha.SaldoNoMomento}, {linha.ReservadoNoMomento}, {linha.SequenciaNoMomento}, {linha.ContadoPor}, {linha.ContadoEm}, {linha.ValorDoAjusteCentavos}::bigint)
            ON CONFLICT (organizacao_id, contagem_id, insumo_id) DO UPDATE SET contado = excluded.contado, saldo_no_momento = excluded.saldo_no_momento, reservado_no_momento = excluded.reservado_no_momento,
              sequencia_no_momento = excluded.sequencia_no_momento, contado_por = excluded.contado_por, contado_em = excluded.contado_em, valor_do_ajuste_centavos = excluded.valor_do_ajuste_centavos
            """,
            cancellationToken);
    }
}
