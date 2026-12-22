using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Settings;
using Flow4Tech.Organizacao.Application;
using Flow4Tech.Organizacao.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Organizacao.Infrastructure;

internal sealed class UnidadeRow
{
    public Guid Id { get; set; }

    public Guid OrganizacaoId { get; set; }

    public string Nome { get; set; } = "";
}

internal sealed class UsuarioUnidadeRow
{
    public Guid OrganizacaoId { get; set; }

    public Guid UsuarioId { get; set; }

    public Guid UnidadeId { get; set; }
}

internal sealed class ConfiguracaoVersaoRow
{
    public Guid Id { get; set; }

    public Guid OrganizacaoId { get; set; }

    public Guid? UnidadeId { get; set; }

    public string Chave { get; set; } = "";

    public int Versao { get; set; }

    public string? Valor { get; set; }

    public bool Travado { get; set; }

    public DateTimeOffset VigenteAPartirDe { get; set; }

    public DateTimeOffset CriadoEm { get; set; }

    public Guid? CriadoPor { get; set; }

    public string? Motivo { get; set; }

    public int? RestauraVersao { get; set; }
}

/// <summary>EF mapping of units, user-unit links and setting versions (schema owned by <c>0001</c>, <c>0004_usuario_unidades.sql</c> and <c>0014_configuracoes.sql</c>). One instance per unit of work, from a tenant transaction.</summary>
internal sealed class OrganizacaoDbContext(TenantTransaction transaction) : TenantDbContext(transaction)
{
    public DbSet<UnidadeRow> Unidades => Set<UnidadeRow>();

    public DbSet<UsuarioUnidadeRow> Vinculos => Set<UsuarioUnidadeRow>();

    public DbSet<ConfiguracaoVersaoRow> ConfiguracaoVersoes => Set<ConfiguracaoVersaoRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.Entity<UnidadeRow>(e =>
        {
            e.ToTable("unidades");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.OrganizacaoId).HasColumnName("organizacao_id");
            e.Property(x => x.Nome).HasColumnName("nome");
        });
        modelBuilder.Entity<ConfiguracaoVersaoRow>(e =>
        {
            e.ToTable("configuracoes_versoes");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.OrganizacaoId).HasColumnName("organizacao_id");
            e.Property(x => x.UnidadeId).HasColumnName("unidade_id");
            e.Property(x => x.Chave).HasColumnName("chave");
            e.Property(x => x.Versao).HasColumnName("versao");
            e.Property(x => x.Valor).HasColumnName("valor");
            e.Property(x => x.Travado).HasColumnName("travado");
            e.Property(x => x.VigenteAPartirDe).HasColumnName("vigente_a_partir_de");
            e.Property(x => x.CriadoEm).HasColumnName("criado_em");
            e.Property(x => x.CriadoPor).HasColumnName("criado_por");
            e.Property(x => x.Motivo).HasColumnName("motivo");
            e.Property(x => x.RestauraVersao).HasColumnName("restaura_versao");
        });
        modelBuilder.Entity<UsuarioUnidadeRow>(e =>
        {
            e.ToTable("usuario_unidades");
            e.HasKey(x => new { x.OrganizacaoId, x.UsuarioId, x.UnidadeId });
            e.Property(x => x.OrganizacaoId).HasColumnName("organizacao_id");
            e.Property(x => x.UsuarioId).HasColumnName("usuario_id");
            e.Property(x => x.UnidadeId).HasColumnName("unidade_id");
        });
    }
}

/// <summary>
/// Links on PostgreSQL. Joins the caller's unit of work (<see cref="TenantUnitOfWork.Require"/>), so the organization context is the one
/// the host resolved from the session. Never filters on <c>organizacao_id</c>: RLS does.
/// </summary>
public sealed class PostgresUnidadeVinculos : IUnidadeVinculos
{
    public async Task<bool> TemVinculoAsync(Guid organizationId, Guid userId, Guid unitId, CancellationToken cancellationToken)
    {
        await using var context = new OrganizacaoDbContext(TenantUnitOfWork.Require(organizationId));
        return await context.Vinculos.AsNoTracking().AnyAsync(v => v.UsuarioId == userId && v.UnidadeId == unitId, cancellationToken);
    }

    public async Task<IReadOnlyList<Unidade>> ListarDoUsuarioAsync(Guid organizationId, Guid userId, CancellationToken cancellationToken)
    {
        await using var context = new OrganizacaoDbContext(TenantUnitOfWork.Require(organizationId));
        return await context.Vinculos.AsNoTracking()
            .Where(v => v.UsuarioId == userId)
            .Join(context.Unidades.AsNoTracking(), v => v.UnidadeId, u => u.Id, (v, u) => new { u.Id, u.Nome })
            .OrderBy(u => u.Nome)
            .Select(u => new Unidade(u.Id, u.Nome))
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> VincularAsync(Guid organizationId, Guid userId, Guid unitId, CancellationToken cancellationToken)
    {
        await using var context = new OrganizacaoDbContext(TenantUnitOfWork.Require(organizationId));
        var rows = await context.Database.ExecuteSqlAsync(
            $"INSERT INTO usuario_unidades (organizacao_id, usuario_id, unidade_id) SELECT {organizationId}, {userId}, u.id FROM unidades u WHERE u.id = {unitId} ON CONFLICT DO NOTHING",
            cancellationToken);
        return rows == 1;
    }
}

internal sealed class PlanoRow
{
    public Guid Id { get; set; }

    public string Nome { get; set; } = "";

    public int? LimiteUsuarios { get; set; }

    public int? LimiteUnidades { get; set; }
}

/// <summary>The plan of the organization of the unit of work in progress, through <c>app_plano_da_organizacao()</c> (migration 0390): the application credential has no privilege on the plan table.</summary>
public sealed class PostgresPlanoDaOrganizacao : IPlanoDaOrganizacao
{
    public async Task<PlanoDaOrganizacao?> LerAsync(Guid organizacaoId, CancellationToken cancellationToken)
    {
        await using var context = new OrganizacaoDbContext(TenantUnitOfWork.Require(organizacaoId));
        var linhas = await context.Database.SqlQuery<PlanoRow>(
            $"SELECT r_plano_id AS \"Id\", r_plano_nome AS \"Nome\", r_limite_usuarios AS \"LimiteUsuarios\", r_limite_unidades AS \"LimiteUnidades\" FROM app_plano_da_organizacao()").ToListAsync(cancellationToken);
        return linhas.Count == 0 ? null : new PlanoDaOrganizacao(linhas[0].Id, linhas[0].Nome, linhas[0].LimiteUsuarios, linhas[0].LimiteUnidades);
    }
}

/// <summary>Units of the organization on PostgreSQL (F4-0277), on the unit of work in progress. The organization row is locked first so the count and the insert are one decision.</summary>
public sealed class PostgresUnidadesDaOrganizacao(IPlanoDaOrganizacao planos) : IUnidadesDaOrganizacao
{
    public async Task<(int? LimiteProprio, PlanoDaOrganizacao? Plano, int Usadas)?> TravarAsync(Guid organizacaoId, CancellationToken cancellationToken)
    {
        await using var context = new OrganizacaoDbContext(TenantUnitOfWork.Require(organizacaoId));
        // Lock first, count after: under READ COMMITTED a statement's snapshot is taken before it waits for the lock, so a count read in the locking statement would miss the unit the
        // creation that held the lock just committed. The second statement starts after the lock is held and sees it.
        var limites = await context.Database.SqlQuery<int?>(
            $"SELECT limite_unidades AS \"Value\" FROM organizacoes WHERE id = {organizacaoId} FOR NO KEY UPDATE").ToListAsync(cancellationToken);
        if (limites.Count == 0)
        {
            return null;
        }

        var usadas = await context.Database.SqlQuery<int>($"SELECT count(*)::integer AS \"Value\" FROM unidades").SingleAsync(cancellationToken);
        return (limites[0], await planos.LerAsync(organizacaoId, cancellationToken), usadas);
    }

    public async Task<bool> NomeEmUsoAsync(Guid organizacaoId, string nome, CancellationToken cancellationToken)
    {
        await using var context = new OrganizacaoDbContext(TenantUnitOfWork.Require(organizacaoId));
        return (await context.Database.SqlQuery<int>($"SELECT 1 AS \"Value\" FROM unidades WHERE lower(nome) = lower({nome}) LIMIT 1").ToListAsync(cancellationToken)).Count > 0;
    }

    public async Task InserirAsync(Guid organizacaoId, Guid id, string nome, CancellationToken cancellationToken)
    {
        await using var context = new OrganizacaoDbContext(TenantUnitOfWork.Require(organizacaoId));
        await context.Database.ExecuteSqlAsync($"INSERT INTO unidades (id, organizacao_id, nome) VALUES ({id}, {organizacaoId}, {nome})", cancellationToken);
    }

    public async Task VincularAsync(Guid organizacaoId, Guid usuarioId, Guid unidadeId, CancellationToken cancellationToken)
    {
        await using var context = new OrganizacaoDbContext(TenantUnitOfWork.Require(organizacaoId));
        await context.Database.ExecuteSqlAsync($"INSERT INTO usuario_unidades (organizacao_id, usuario_id, unidade_id) VALUES ({organizacaoId}, {usuarioId}, {unidadeId}) ON CONFLICT DO NOTHING", cancellationToken);
    }
}

internal sealed class ContextoRow
{
    public string Organizacao { get; set; } = "";

    public string Unidade { get; set; } = "";

    public string Usuario { get; set; } = "";
}

/// <summary>The names of the session on PostgreSQL. Joins the caller's unit of work; the tables are tenant tables, RLS keeps another organization's rows out and the unit is also checked against the caller's link.</summary>
public sealed class PostgresContextoDaSessaoStore : IContextoDaSessaoStore
{
    public async Task<ContextoDaSessaoNomes?> LerAsync(Guid organizationId, Guid unitId, Guid userId, CancellationToken cancellationToken)
    {
        await using var context = new OrganizacaoDbContext(TenantUnitOfWork.Require(organizationId));
        var rows = await context.Database.SqlQuery<ContextoRow>(
            $"""
            SELECT o.nome AS "Organizacao", u.nome AS "Unidade", c.nome AS "Usuario"
            FROM organizacoes o
            JOIN unidades u ON u.organizacao_id = o.id AND u.id = {unitId}
            JOIN usuario_unidades v ON v.organizacao_id = o.id AND v.unidade_id = u.id AND v.usuario_id = {userId}
            JOIN contas c ON c.organizacao_id = o.id AND c.id = v.usuario_id
            """).ToListAsync(cancellationToken);
        return rows.Count == 0 ? null : new ContextoDaSessaoNomes(rows[0].Organizacao, rows[0].Unidade, rows[0].Usuario);
    }
}

/// <summary>
/// Setting versions on PostgreSQL (spec 5.7). Joins the caller's unit of work; never filters on <c>organizacao_id</c> (RLS does). The version in force is chosen by SQL
/// (<c>DISTINCT ON</c> the scope and key, highest version among those already started), the same rule <c>ResolvedorDeConfiguracao</c> applies in memory. Append only: the
/// application credential has no UPDATE or DELETE on the table.
/// </summary>
public sealed class PostgresConfiguracoesStore(TenantDatabase tenant) : IConfiguracoesStore
{
    /// <summary>Inside a unit of work it joins it (one connection, one snapshot); outside one (a module reading an option) it opens a short read transaction of the organization, like the policy source.</summary>
    public async Task<IReadOnlyList<Organizacao.Domain.VersaoDeConfiguracao>> EmVigorAsync(Guid organizationId, IReadOnlyCollection<string> chaves, Guid? unitId, DateTimeOffset at, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(chaves);
        if (TenantUnitOfWork.InProgress(organizationId))
        {
            return await LerAsync(TenantUnitOfWork.Require(organizationId), chaves, unitId, at, cancellationToken);
        }

        await using var transaction = await tenant.BeginAsync(new OrganizationContext(organizationId, Guid.Empty), cancellationToken);
        return await LerAsync(transaction, chaves, unitId, at, cancellationToken);
    }

    private static async Task<IReadOnlyList<Organizacao.Domain.VersaoDeConfiguracao>> LerAsync(TenantTransaction transaction, IReadOnlyCollection<string> chaves, Guid? unitId, DateTimeOffset at, CancellationToken cancellationToken)
    {
        await using var context = new OrganizacaoDbContext(transaction);
        var keys = chaves.ToArray();
        var instant = at.ToUniversalTime();
        var rows = await context.ConfiguracaoVersoes
            .FromSql($"""
                SELECT DISTINCT ON (unidade_id, chave) id, organizacao_id, unidade_id, chave, versao, valor, travado, vigente_a_partir_de, criado_em, criado_por, motivo, restaura_versao
                FROM configuracoes_versoes
                WHERE chave = ANY({keys}) AND (unidade_id IS NULL OR unidade_id = {unitId}) AND vigente_a_partir_de <= {instant}
                ORDER BY unidade_id, chave, versao DESC
                """)
            .AsNoTracking()
            .ToListAsync(cancellationToken);
        return [.. rows.Select(ToVersion)];
    }

    public async Task<IReadOnlyList<Organizacao.Domain.VersaoDeConfiguracao>> HistoricoAsync(Guid organizationId, string chave, Guid? unitId, CancellationToken cancellationToken)
    {
        await using var context = new OrganizacaoDbContext(TenantUnitOfWork.Require(organizationId));
        var rows = await context.ConfiguracaoVersoes.AsNoTracking()
            .Where(v => v.Chave == chave && v.UnidadeId == unitId)
            .OrderByDescending(v => v.Versao)
            .ToListAsync(cancellationToken);
        return [.. rows.Select(ToVersion)];
    }

    public async Task<int> ProximaVersaoAsync(Guid organizationId, string chave, Guid? unitId, CancellationToken cancellationToken)
    {
        await using var context = new OrganizacaoDbContext(TenantUnitOfWork.Require(organizationId));
        var lockKey = $"cfg|{organizationId:N}|{unitId:N}|{chave}";
        _ = await context.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({lockKey}, 0))", cancellationToken);
        var atual = await context.ConfiguracaoVersoes.AsNoTracking().Where(v => v.Chave == chave && v.UnidadeId == unitId).MaxAsync(v => (int?)v.Versao, cancellationToken);
        return (atual ?? 0) + 1;
    }

    public async Task InserirAsync(Guid organizationId, Organizacao.Domain.VersaoDeConfiguracao versao, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(versao);
        await using var context = new OrganizacaoDbContext(TenantUnitOfWork.Require(organizationId));
        context.ConfiguracaoVersoes.Add(new ConfiguracaoVersaoRow
        {
            Id = versao.Id,
            OrganizacaoId = organizationId,
            UnidadeId = versao.UnidadeId,
            Chave = versao.Chave,
            Versao = versao.Versao,
            Valor = versao.Valor,
            Travado = versao.Travado,
            VigenteAPartirDe = versao.VigenteAPartirDe.ToUniversalTime(),
            CriadoEm = versao.CriadoEm.ToUniversalTime(),
            CriadoPor = versao.CriadoPor,
            Motivo = versao.Motivo,
            RestauraVersao = versao.RestauraVersao,
        });
        _ = await context.SaveChangesAsync(cancellationToken);
    }

    private static Organizacao.Domain.VersaoDeConfiguracao ToVersion(ConfiguracaoVersaoRow r) =>
        new(r.Id, r.Chave, r.UnidadeId, r.Versao, r.Valor, r.Travado, r.VigenteAPartirDe, r.CriadoEm, r.CriadoPor, r.Motivo, r.RestauraVersao);
}

public static class OrganizacaoServices
{
    /// <summary>
    /// Registers the Organizacao module: the link adapter, the application services and the layered settings (needs <c>IUnitOfWork</c>, see <c>AddTenantData</c>, and an <c>IClock</c>).
    /// <paramref name="catalogo"/> is the collected option catalog; <paramref name="valorConfigurado"/> builds, from the provider, the function that reads the SYSTEM layer from
    /// configuration (read late, after every configuration source is loaded). The host also registers <see cref="IPermissaoDoChamador"/>.
    /// </summary>
    public static IServiceCollection AddOrganizacao(this IServiceCollection services, IReadOnlyList<SettingDefinition>? catalogo = null, Func<IServiceProvider, Func<SettingDefinition, string?>>? valorConfigurado = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton<IUnidadeVinculos, PostgresUnidadeVinculos>();
        services.AddSingleton<IContextoDaSessaoStore, PostgresContextoDaSessaoStore>();
        services.AddSingleton<ContextoDaSessao>();
        services.AddSingleton<UnidadesDoUsuario>();
        services.AddSingleton<IPlanoDaOrganizacao, PostgresPlanoDaOrganizacao>();
        services.AddSingleton<IUnidadesDaOrganizacao, PostgresUnidadesDaOrganizacao>();
        services.AddSingleton<CriacaoDeUnidades>();
        services.AddSingleton<IConfiguracoesStore, PostgresConfiguracoesStore>();
        services.AddSingleton(new CatalogoDeConfiguracoes(catalogo ?? []));
        services.AddSingleton<ISettings>(provider => new ResolvedorDeConfiguracoes(
            provider.GetRequiredService<IConfiguracoesStore>(),
            valorConfigurado is null ? _ => null : valorConfigurado(provider)));
        services.AddSingleton<Configuracoes>(provider => new Configuracoes(
            provider.GetRequiredService<IUnitOfWork>(),
            provider.GetRequiredService<IConfiguracoesStore>(),
            provider.GetRequiredService<CatalogoDeConfiguracoes>(),
            provider.GetRequiredService<ISettings>(),
            provider.GetRequiredService<IPermissaoDoChamador>(),
            provider.GetRequiredService<Flow4Tech.Kernel.Audit.IAuditLog>(),
            provider.GetRequiredService<IClock>()));
        services.AddSingleton<AgendaDaUnidade>(provider => new AgendaDaUnidade(
            provider.GetRequiredService<IUnitOfWork>(),
            provider.GetRequiredService<ISettings>(),
            provider.GetRequiredService<Configuracoes>(),
            provider.GetRequiredService<IPermissaoDoChamador>(),
            provider.GetRequiredService<IClock>()));
        return services;
    }
}
