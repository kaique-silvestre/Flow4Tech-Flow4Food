using Flow4Tech.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Flow4Tech.Identidade.Infrastructure;

internal sealed class ContaRow
{
    public Guid Id { get; set; }

    public Guid OrganizacaoId { get; set; }

    public string Tipo { get; set; } = "";

    public string Nome { get; set; } = "";

    public string? Email { get; set; }

    public string? Usuario { get; set; }

    public bool Dono { get; set; }

    public bool Ativa { get; set; }

    public int VersaoCredencial { get; set; }

    public DateTimeOffset CriadaEm { get; set; }

    public DateTimeOffset? DesativadaEm { get; set; }
}

internal sealed class CredencialRow
{
    public Guid OrganizacaoId { get; set; }

    public Guid ContaId { get; set; }

    public string SenhaHash { get; set; } = "";

    public bool DeveTrocarSenha { get; set; }

    public DateTimeOffset AtualizadaEm { get; set; }

    public DateTimeOffset? TemporariaExpiraEm { get; set; }
}

internal sealed class SessaoRow
{
    public Guid Id { get; set; }

    public Guid OrganizacaoId { get; set; }

    public Guid ContaId { get; set; }

    public Guid? UnidadeAtivaId { get; set; }

    public Guid FamiliaId { get; set; }

    public bool DeveTrocarSenha { get; set; }

    public int VersaoCredencial { get; set; }

    public DateTimeOffset CriadaEm { get; set; }

    public DateTimeOffset UltimaAtividadeEm { get; set; }

    public DateTimeOffset ExpiraInatividadeEm { get; set; }

    public DateTimeOffset ExpiraEm { get; set; }

    public DateTimeOffset? RevogadaEm { get; set; }

    public string? RevogadaMotivo { get; set; }

    public string? Ip { get; set; }

    public string? Agente { get; set; }

    public Guid? ImpersonacaoId { get; set; }
}

internal sealed class ImpersonacaoRow
{
    public Guid Id { get; set; }

    public Guid OrganizacaoId { get; set; }

    public Guid AdministradorId { get; set; }

    public string Modo { get; set; } = "";
}

internal sealed class SessaoRefreshRow
{
    public Guid Id { get; set; }

    public Guid OrganizacaoId { get; set; }

    public Guid SessaoId { get; set; }

    public byte[] Hash { get; set; } = [];

    public DateTimeOffset CriadoEm { get; set; }

    public DateTimeOffset? UsadoEm { get; set; }
}

internal sealed class ConviteRow
{
    public Guid Id { get; set; }

    public Guid OrganizacaoId { get; set; }

    public string Email { get; set; } = "";

    public string Nome { get; set; } = "";

    public Guid? PerfilId { get; set; }

    public Guid? UnidadeId { get; set; }

    public byte[] TokenHash { get; set; } = [];

    public Guid CriadoPor { get; set; }

    public DateTimeOffset CriadoEm { get; set; }

    public DateTimeOffset ExpiraEm { get; set; }

    public DateTimeOffset? UsadoEm { get; set; }

    public DateTimeOffset? RevogadoEm { get; set; }

    public Guid? ContaId { get; set; }
}

internal sealed class RecuperacaoRow
{
    public Guid Id { get; set; }

    public Guid OrganizacaoId { get; set; }

    public Guid ContaId { get; set; }

    public byte[] TokenHash { get; set; } = [];

    public DateTimeOffset CriadoEm { get; set; }

    public DateTimeOffset ExpiraEm { get; set; }

    public DateTimeOffset? UsadoEm { get; set; }
}

internal sealed class IdentidadeExternaRow
{
    public Guid OrganizacaoId { get; set; }

    public Guid ContaId { get; set; }

    public string Provedor { get; set; } = "";

    public string Sub { get; set; } = "";

    public string Email { get; set; } = "";

    public string TipoConta { get; set; } = "";

    public DateTimeOffset CriadaEm { get; set; }
}

/// <summary>The organization row as the session check sees it: whether it is suspended by the emergency lock (F4-0250) and its subscription (F4-0286). RLS shows the caller's own row.</summary>
internal sealed class OrganizacaoRow
{
    public Guid Id { get; set; }

    public DateTimeOffset? SuspensaEm { get; set; }

    public string AssinaturaEstado { get; set; } = "ativa";

    public string? AssinaturaModo { get; set; }

    public DateTimeOffset? AssinaturaDesde { get; set; }

    public string? AssinaturaMotivo { get; set; }

    public DateTimeOffset? TesteFim { get; set; }

    public DateTimeOffset? PeriodoPagoAte { get; set; }

    public int ToleranciaDias { get; set; } = 5;

    public DateTimeOffset? ExcecaoAte { get; set; }

    public DateTimeOffset? LeituraAte { get; set; }
}

/// <summary>EF mapping of accounts and credentials (schema owned by <c>0007_identidade.sql</c>). One instance per unit of work, from a tenant transaction. The global e-mail table is NOT mapped: only the SECURITY DEFINER functions touch it.</summary>
internal sealed class IdentidadeDbContext(TenantTransaction transaction) : TenantDbContext(transaction)
{
    public DbSet<OrganizacaoRow> Organizacoes => Set<OrganizacaoRow>();

    public DbSet<ContaRow> Contas => Set<ContaRow>();

    public DbSet<CredencialRow> Credenciais => Set<CredencialRow>();

    public DbSet<SessaoRow> Sessoes => Set<SessaoRow>();

    public DbSet<ImpersonacaoRow> Impersonacoes => Set<ImpersonacaoRow>();

    public DbSet<SessaoRefreshRow> SessaoRefresh => Set<SessaoRefreshRow>();

    public DbSet<ConviteRow> Convites => Set<ConviteRow>();

    public DbSet<RecuperacaoRow> Recuperacoes => Set<RecuperacaoRow>();

    public DbSet<IdentidadeExternaRow> IdentidadesExternas => Set<IdentidadeExternaRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.Entity<OrganizacaoRow>(e =>
        {
            e.ToTable("organizacoes");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.SuspensaEm).HasColumnName("suspensa_em");
            e.Property(x => x.AssinaturaEstado).HasColumnName("assinatura_estado");
            e.Property(x => x.AssinaturaModo).HasColumnName("assinatura_modo");
            e.Property(x => x.AssinaturaDesde).HasColumnName("assinatura_desde");
            e.Property(x => x.AssinaturaMotivo).HasColumnName("assinatura_motivo");
            e.Property(x => x.TesteFim).HasColumnName("teste_fim");
            e.Property(x => x.PeriodoPagoAte).HasColumnName("periodo_pago_ate");
            e.Property(x => x.ToleranciaDias).HasColumnName("tolerancia_dias");
            e.Property(x => x.ExcecaoAte).HasColumnName("excecao_ate");
            e.Property(x => x.LeituraAte).HasColumnName("leitura_ate");
        });
        modelBuilder.Entity<ContaRow>(e =>
        {
            e.ToTable("contas");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.OrganizacaoId).HasColumnName("organizacao_id");
            e.Property(x => x.Tipo).HasColumnName("tipo");
            e.Property(x => x.Nome).HasColumnName("nome");
            e.Property(x => x.Email).HasColumnName("email");
            e.Property(x => x.Usuario).HasColumnName("usuario");
            e.Property(x => x.Dono).HasColumnName("dono");
            e.Property(x => x.Ativa).HasColumnName("ativa");
            e.Property(x => x.VersaoCredencial).HasColumnName("versao_credencial");
            e.Property(x => x.CriadaEm).HasColumnName("criada_em");
            e.Property(x => x.DesativadaEm).HasColumnName("desativada_em");
        });
        modelBuilder.Entity<SessaoRow>(e =>
        {
            e.ToTable("sessoes");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.OrganizacaoId).HasColumnName("organizacao_id");
            e.Property(x => x.ContaId).HasColumnName("conta_id");
            e.Property(x => x.UnidadeAtivaId).HasColumnName("unidade_ativa_id");
            e.Property(x => x.FamiliaId).HasColumnName("familia_id");
            e.Property(x => x.DeveTrocarSenha).HasColumnName("deve_trocar_senha");
            e.Property(x => x.VersaoCredencial).HasColumnName("versao_credencial");
            e.Property(x => x.CriadaEm).HasColumnName("criada_em");
            e.Property(x => x.UltimaAtividadeEm).HasColumnName("ultima_atividade_em");
            e.Property(x => x.ExpiraInatividadeEm).HasColumnName("expira_inatividade_em");
            e.Property(x => x.ExpiraEm).HasColumnName("expira_em");
            e.Property(x => x.RevogadaEm).HasColumnName("revogada_em");
            e.Property(x => x.RevogadaMotivo).HasColumnName("revogada_motivo");
            e.Property(x => x.Ip).HasColumnName("ip");
            e.Property(x => x.Agente).HasColumnName("agente");
            e.Property(x => x.ImpersonacaoId).HasColumnName("impersonacao_id");
        });
        modelBuilder.Entity<ImpersonacaoRow>(e =>
        {
            e.ToTable("impersonacoes");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.OrganizacaoId).HasColumnName("organizacao_id");
            e.Property(x => x.AdministradorId).HasColumnName("administrador_id");
            e.Property(x => x.Modo).HasColumnName("modo");
        });
        modelBuilder.Entity<SessaoRefreshRow>(e =>
        {
            e.ToTable("sessao_refresh");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.OrganizacaoId).HasColumnName("organizacao_id");
            e.Property(x => x.SessaoId).HasColumnName("sessao_id");
            e.Property(x => x.Hash).HasColumnName("hash");
            e.Property(x => x.CriadoEm).HasColumnName("criado_em");
            e.Property(x => x.UsadoEm).HasColumnName("usado_em");
        });
        modelBuilder.Entity<ConviteRow>(e =>
        {
            e.ToTable("convites");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.OrganizacaoId).HasColumnName("organizacao_id");
            e.Property(x => x.Email).HasColumnName("email");
            e.Property(x => x.Nome).HasColumnName("nome");
            e.Property(x => x.PerfilId).HasColumnName("perfil_id");
            e.Property(x => x.UnidadeId).HasColumnName("unidade_id");
            e.Property(x => x.TokenHash).HasColumnName("token_hash");
            e.Property(x => x.CriadoPor).HasColumnName("criado_por");
            e.Property(x => x.CriadoEm).HasColumnName("criado_em");
            e.Property(x => x.ExpiraEm).HasColumnName("expira_em");
            e.Property(x => x.UsadoEm).HasColumnName("usado_em");
            e.Property(x => x.RevogadoEm).HasColumnName("revogado_em");
            e.Property(x => x.ContaId).HasColumnName("conta_id");
        });
        modelBuilder.Entity<RecuperacaoRow>(e =>
        {
            e.ToTable("recuperacoes");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.OrganizacaoId).HasColumnName("organizacao_id");
            e.Property(x => x.ContaId).HasColumnName("conta_id");
            e.Property(x => x.TokenHash).HasColumnName("token_hash");
            e.Property(x => x.CriadoEm).HasColumnName("criado_em");
            e.Property(x => x.ExpiraEm).HasColumnName("expira_em");
            e.Property(x => x.UsadoEm).HasColumnName("usado_em");
        });
        modelBuilder.Entity<IdentidadeExternaRow>(e =>
        {
            e.ToTable("identidades_externas");
            e.HasKey(x => new { x.OrganizacaoId, x.ContaId, x.Provedor });
            e.Property(x => x.OrganizacaoId).HasColumnName("organizacao_id");
            e.Property(x => x.ContaId).HasColumnName("conta_id");
            e.Property(x => x.Provedor).HasColumnName("provedor");
            e.Property(x => x.Sub).HasColumnName("sub");
            e.Property(x => x.Email).HasColumnName("email");
            e.Property(x => x.TipoConta).HasColumnName("tipo_conta");
            e.Property(x => x.CriadaEm).HasColumnName("criada_em");
        });
        modelBuilder.Entity<CredencialRow>(e =>
        {
            e.ToTable("credenciais");
            e.HasKey(x => new { x.OrganizacaoId, x.ContaId });
            e.Property(x => x.OrganizacaoId).HasColumnName("organizacao_id");
            e.Property(x => x.ContaId).HasColumnName("conta_id");
            e.Property(x => x.SenhaHash).HasColumnName("senha_hash");
            e.Property(x => x.DeveTrocarSenha).HasColumnName("deve_trocar_senha");
            e.Property(x => x.AtualizadaEm).HasColumnName("atualizada_em");
            e.Property(x => x.TemporariaExpiraEm).HasColumnName("temporaria_expira_em");
        });
    }
}
