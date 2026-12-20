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

internal sealed record VersaoRemovida(Guid Id, int Ultima);

/// <summary>The recipes on PostgreSQL. Joins the caller's unit of work.</summary>
public sealed class PostgresFichaStore : IFichaStore
{
    private const int Tentativas = 20;

    private static readonly TimeSpan Passo = TimeSpan.FromMilliseconds(50);

    /// <summary>A try-lock polled for about a second: no waiting request is ever queued, and no statement or connection setting (<c>lock_timeout</c>) is changed.</summary>
    public async Task<bool> TravarAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        await using var context = new EstoqueDbContext(TenantUnitOfWork.Require(organizationId));
        var chave = $"fichas:{organizationId:D}";
        for (var tentativa = 0; ; tentativa++)
        {
            if (await context.Database.SqlQuery<bool>($"SELECT pg_try_advisory_xact_lock(hashtextextended({chave}, 0)) AS \"Value\"").SingleAsync(cancellationToken))
            {
                return true;
            }

            if (tentativa >= Tentativas)
            {
                return false;
            }

            await Task.Delay(Passo, cancellationToken);
        }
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

    public async Task GravarVariasAsync(Guid organizationId, IReadOnlyList<Ficha> fichas, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(fichas);
        await using var context = new EstoqueDbContext(TenantUnitOfWork.Require(organizationId));
        var ids = fichas.Select(f => f.Id).ToArray();
        var (tipos, nomes, unidades) = (fichas.Select(f => f.Tipo).ToArray(), fichas.Select(f => f.Nome).ToArray(), fichas.Select(f => f.Unidade).ToArray());
        var (rendimentos, versoes) = (fichas.Select(f => f.Rendimento).ToArray(), fichas.Select(f => f.Versao).ToArray());
        var linhas = fichas.SelectMany(f => f.Itens.Select((i, posicao) => (FichaId: f.Id, Posicao: posicao, i.InsumoId, i.ReceitaId, i.Quantidade, i.PerdaPercentual))).ToList();
        var (dasFichas, posicoes, insumos, receitas) = (linhas.Select(l => l.FichaId).ToArray(), linhas.Select(l => l.Posicao).ToArray(), linhas.Select(l => l.InsumoId).ToArray(), linhas.Select(l => l.ReceitaId).ToArray());
        var (quantidades, perdas) = (linhas.Select(l => l.Quantidade).ToArray(), linhas.Select(l => l.PerdaPercentual).ToArray());
        _ = await context.Database.ExecuteSqlAsync($"DELETE FROM ficha_itens WHERE ficha_id = ANY({ids})", cancellationToken);
        _ = await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO fichas (organizacao_id, id, tipo, nome, unidade, rendimento, versao, atualizado_em)
            SELECT {organizationId}, f.id, f.tipo, f.nome, f.unidade, f.rendimento, f.versao, {now}
            FROM unnest({ids}, {tipos}, {nomes}, {unidades}, {rendimentos}, {versoes}) AS f(id, tipo, nome, unidade, rendimento, versao)
            ON CONFLICT (organizacao_id, id) DO UPDATE SET tipo = EXCLUDED.tipo, nome = EXCLUDED.nome, unidade = EXCLUDED.unidade, rendimento = EXCLUDED.rendimento, versao = EXCLUDED.versao, atualizado_em = EXCLUDED.atualizado_em
            """,
            cancellationToken);
        _ = await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO ficha_itens (organizacao_id, ficha_id, posicao, insumo_id, receita_id, quantidade, perda_percentual)
            SELECT {organizationId}, i.ficha_id, i.posicao, i.insumo_id, i.receita_id, i.quantidade, i.perda
            FROM unnest({dasFichas}, {posicoes}, {insumos}, {receitas}, {quantidades}, {perdas}) AS i(ficha_id, posicao, insumo_id, receita_id, quantidade, perda)
            """,
            cancellationToken);
    }

    public async Task RemoverVariasAsync(Guid organizationId, IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        await using var context = new EstoqueDbContext(TenantUnitOfWork.Require(organizationId));
        var lista = ids.ToArray();
        _ = await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO fichas_versoes_removidas (organizacao_id, id, ultima_versao)
            SELECT organizacao_id, id, versao FROM fichas WHERE id = ANY({lista})
            ON CONFLICT (organizacao_id, id) DO UPDATE SET ultima_versao = GREATEST(fichas_versoes_removidas.ultima_versao, EXCLUDED.ultima_versao), removida_em = now()
            """,
            cancellationToken);
        _ = await context.Database.ExecuteSqlAsync($"DELETE FROM ficha_itens WHERE ficha_id = ANY({lista})", cancellationToken);
        _ = await context.Database.ExecuteSqlAsync($"DELETE FROM fichas WHERE id = ANY({lista})", cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, int>> VersoesRemovidasAsync(Guid organizationId, IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        await using var context = new EstoqueDbContext(TenantUnitOfWork.Require(organizationId));
        var lista = ids.ToArray();
        var linhas = await context.Database.SqlQuery<VersaoRemovida>($"SELECT id AS \"Id\", ultima_versao AS \"Ultima\" FROM fichas_versoes_removidas WHERE id = ANY({lista})").ToListAsync(cancellationToken);
        return linhas.ToDictionary(l => l.Id, l => l.Ultima);
    }

    public async Task TravarParaVendaAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        await using var context = new EstoqueDbContext(TenantUnitOfWork.Require(organizationId));
        var chave = $"fichas:{organizationId:D}";
        await context.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock_shared(hashtextextended({chave}, 0))", cancellationToken);
    }
}
