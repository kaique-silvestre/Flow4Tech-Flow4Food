using Flow4Tech.Kernel.Importacao;
using Flow4Tech.Comandas.Application;
using Flow4Tech.Comandas.Domain;
using Flow4Tech.Estoque.Application;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Infrastructure.Outbox;
using System.Text.Json.Nodes;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Kernel.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Flow4Tech.Comandas.Infrastructure;

internal sealed class MesaRow
{
    public Guid Id { get; set; }

    public Guid OrganizacaoId { get; set; }

    public Guid UnidadeId { get; set; }

    public string Identificacao { get; set; } = "";

    public int? Capacidade { get; set; }

    public bool Ativa { get; set; }

    public DateTimeOffset CriadaEm { get; set; }

    public Guid? AreaId { get; set; }
}

internal sealed class AreaRow
{
    public Guid Id { get; set; }

    public Guid OrganizacaoId { get; set; }

    public Guid UnidadeId { get; set; }

    public string Nome { get; set; } = "";

    public bool Ativa { get; set; }

    public DateTimeOffset CriadaEm { get; set; }
}

/// <summary>Projection of the map query: one row per table held by open comandas.</summary>
internal sealed class OcupacaoRow
{
    public Guid MesaId { get; set; }

    public int Abertas { get; set; }

    public DateTimeOffset PrimeiraAbertura { get; set; }

    public int Aguardando { get; set; }
}

internal sealed class ComandaRow
{
    public Guid Id { get; set; }

    public Guid OrganizacaoId { get; set; }

    public Guid UnidadeId { get; set; }

    public DateOnly DiaOperacional { get; set; }

    public int Numero { get; set; }

    public string Identificacao { get; set; } = "";

    public Guid? MesaId { get; set; }

    public string Canal { get; set; } = "";

    public Guid GarcomId { get; set; }

    public int? Pessoas { get; set; }

    public string Estado { get; set; } = "";

    public DateTimeOffset AbertaEm { get; set; }

    public DateTimeOffset? FechadaEm { get; set; }

    public decimal TaxaServicoPercentual { get; set; }

    public bool TaxaServicoRemovida { get; set; }

    public int Versao { get; set; }

    public string? Observacao { get; set; }

    public string? MotivoCancelamento { get; set; }

    public Guid? JuntadaNaComandaId { get; set; }

    public DateTimeOffset? ContaPedidaEm { get; set; }

    public Guid? ClienteId { get; set; }
}

internal sealed class RodadaRow
{
    public Guid Id { get; set; }

    public Guid OrganizacaoId { get; set; }

    public Guid UnidadeId { get; set; }

    public Guid ComandaId { get; set; }

    public Guid EnviadaPor { get; set; }

    public DateTimeOffset EnviadaEm { get; set; }

    public DateTimeOffset? DesfeitaEm { get; set; }

    public int ComandaVersao { get; set; }
}

internal sealed class ItemRow
{
    public Guid Id { get; set; }

    public Guid OrganizacaoId { get; set; }

    public Guid ComandaId { get; set; }

    public Guid RodadaId { get; set; }

    public int Posicao { get; set; }

    public Guid ProdutoId { get; set; }

    public string ProdutoNome { get; set; } = "";

    public long PrecoCentavos { get; set; }

    public int Quantidade { get; set; }

    public string? Observacao { get; set; }

    public string Estado { get; set; } = "";

    public string? MotivoCancelamento { get; set; }

    public Guid? CanceladoPor { get; set; }

    public DateTimeOffset? CanceladoEm { get; set; }

    public string Tipo { get; set; } = "normal";

    public string? MotivoTipo { get; set; }

    public Guid? TipoPor { get; set; }

    public DateTimeOffset? TipoEm { get; set; }

    public int? Assento { get; set; }

    public Guid? PromocaoId { get; set; }

    public string? PromocaoNome { get; set; }

    public long PromocaoCentavos { get; set; }
}

internal sealed class DescontoRow
{
    public Guid Id { get; set; }

    public Guid OrganizacaoId { get; set; }

    public Guid UnidadeId { get; set; }

    public Guid ComandaId { get; set; }

    public Guid? ItemId { get; set; }

    public string Forma { get; set; } = "";

    public decimal? Percentual { get; set; }

    public long? ValorCentavos { get; set; }

    public long AplicadoCentavos { get; set; }

    public string Motivo { get; set; } = "";

    public Guid CriadoPor { get; set; }

    public DateTimeOffset CriadoEm { get; set; }

    public Guid? PromocaoId { get; set; }
}

internal sealed class PromocaoRow
{
    public Guid Id { get; set; }

    public Guid OrganizacaoId { get; set; }

    public Guid? UnidadeId { get; set; }

    public string Nome { get; set; } = "";

    public string Tipo { get; set; } = "";

    public decimal? Percentual { get; set; }

    public long? ValorCentavos { get; set; }

    public bool Ativo { get; set; }

    public DateTimeOffset? ValidoDe { get; set; }

    public DateTimeOffset? ValidoAte { get; set; }

    public short DiasSemana { get; set; }

    public TimeOnly? HoraInicio { get; set; }

    public TimeOnly? HoraFim { get; set; }

    public int Versao { get; set; }

    public Guid CriadoPor { get; set; }

    public DateTimeOffset CriadoEm { get; set; }

    public Guid AtualizadoPor { get; set; }

    public DateTimeOffset AtualizadoEm { get; set; }
}

internal sealed class PromocaoProdutoRow
{
    public Guid OrganizacaoId { get; set; }

    public Guid PromocaoId { get; set; }

    public Guid ProdutoId { get; set; }

    public int Quantidade { get; set; }
}

internal sealed class DivisaoRow
{
    public Guid Id { get; set; }

    public Guid OrganizacaoId { get; set; }

    public Guid UnidadeId { get; set; }

    public Guid ComandaId { get; set; }

    public string Modo { get; set; } = "";

    public int ComandaVersao { get; set; }

    public string Assinatura { get; set; } = "";

    public long TotalCentavos { get; set; }

    public long TaxaServicoCentavos { get; set; }

    public long GorjetaCentavos { get; set; }

    public Guid CriadoPor { get; set; }

    public DateTimeOffset CriadoEm { get; set; }
}

internal sealed class DivisaoParteRow
{
    public Guid OrganizacaoId { get; set; }

    public Guid DivisaoId { get; set; }

    public int Numero { get; set; }

    public int? Assento { get; set; }

    public Guid[] ItemIds { get; set; } = [];

    public long ConsumoCentavos { get; set; }

    public long TaxaServicoCentavos { get; set; }

    public long TotalCentavos { get; set; }

    public long GorjetaCentavos { get; set; }
}

internal sealed class ItemOpcaoRow
{
    public Guid OrganizacaoId { get; set; }

    public Guid ItemId { get; set; }

    public Guid OpcaoId { get; set; }

    public Guid GrupoId { get; set; }

    public string Nome { get; set; } = "";

    public long PrecoCentavos { get; set; }
}

internal sealed class NumeracaoRow
{
    public Guid OrganizacaoId { get; set; }

    public Guid UnidadeId { get; set; }

    public DateOnly DiaOperacional { get; set; }

    public int Ultimo { get; set; }
}

internal sealed class ReservaRow
{
    public Guid Id { get; set; }

    public Guid OrganizacaoId { get; set; }

    public Guid UnidadeId { get; set; }

    public Guid? MesaId { get; set; }

    public string Nome { get; set; } = "";

    public string? Telefone { get; set; }

    public int Pessoas { get; set; }

    public DateTimeOffset Horario { get; set; }

    public DateOnly DiaOperacional { get; set; }

    public string? Observacao { get; set; }

    public string Estado { get; set; } = "";

    public Guid? ComandaId { get; set; }

    public DateTimeOffset CriadaEm { get; set; }

    public DateTimeOffset AtualizadaEm { get; set; }
}

/// <summary>EF mapping of the tables, areas and comandas (schemas owned by <c>0017_mesas.sql</c>, <c>0018_comandas.sql</c> and <c>0024_areas.sql</c>). One instance per unit of work, from a tenant transaction.</summary>
internal sealed class MesasDbContext(TenantTransaction transaction) : TenantDbContext(transaction)
{
    public DbSet<MesaRow> Mesas => Set<MesaRow>();

    public DbSet<AreaRow> Areas => Set<AreaRow>();

    public DbSet<ReservaRow> Reservas => Set<ReservaRow>();

    public DbSet<ComandaRow> Comandas => Set<ComandaRow>();

    public DbSet<NumeracaoRow> Numeracoes => Set<NumeracaoRow>();

    public DbSet<RodadaRow> Rodadas => Set<RodadaRow>();

    public DbSet<ItemRow> Itens => Set<ItemRow>();

    public DbSet<DivisaoRow> Divisoes => Set<DivisaoRow>();

    public DbSet<DivisaoParteRow> DivisaoPartes => Set<DivisaoParteRow>();

    public DbSet<ItemOpcaoRow> ItemOpcoes => Set<ItemOpcaoRow>();

    public DbSet<DescontoRow> Descontos => Set<DescontoRow>();

    public DbSet<PromocaoRow> Promocoes => Set<PromocaoRow>();

    public DbSet<PromocaoProdutoRow> PromocaoProdutos => Set<PromocaoProdutoRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.Entity<MesaRow>(e =>
        {
            e.ToTable("mesas");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.OrganizacaoId).HasColumnName("organizacao_id");
            e.Property(x => x.UnidadeId).HasColumnName("unidade_id");
            e.Property(x => x.Identificacao).HasColumnName("identificacao");
            e.Property(x => x.Capacidade).HasColumnName("capacidade");
            e.Property(x => x.Ativa).HasColumnName("ativa");
            e.Property(x => x.CriadaEm).HasColumnName("criada_em");
            e.Property(x => x.AreaId).HasColumnName("area_id");
        });
        modelBuilder.Entity<AreaRow>(e =>
        {
            e.ToTable("areas");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.OrganizacaoId).HasColumnName("organizacao_id");
            e.Property(x => x.UnidadeId).HasColumnName("unidade_id");
            e.Property(x => x.Nome).HasColumnName("nome");
            e.Property(x => x.Ativa).HasColumnName("ativa");
            e.Property(x => x.CriadaEm).HasColumnName("criada_em");
        });
        modelBuilder.Entity<ReservaRow>(e =>
        {
            e.ToTable("reservas");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.OrganizacaoId).HasColumnName("organizacao_id");
            e.Property(x => x.UnidadeId).HasColumnName("unidade_id");
            e.Property(x => x.MesaId).HasColumnName("mesa_id");
            e.Property(x => x.Nome).HasColumnName("nome");
            e.Property(x => x.Telefone).HasColumnName("telefone");
            e.Property(x => x.Pessoas).HasColumnName("pessoas");
            e.Property(x => x.Horario).HasColumnName("horario");
            e.Property(x => x.DiaOperacional).HasColumnName("dia_operacional");
            e.Property(x => x.Observacao).HasColumnName("observacao");
            e.Property(x => x.Estado).HasColumnName("estado");
            e.Property(x => x.ComandaId).HasColumnName("comanda_id");
            e.Property(x => x.CriadaEm).HasColumnName("criada_em");
            e.Property(x => x.AtualizadaEm).HasColumnName("atualizada_em");
        });
        modelBuilder.Entity<ComandaRow>(e =>
        {
            e.ToTable("comandas");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.OrganizacaoId).HasColumnName("organizacao_id");
            e.Property(x => x.UnidadeId).HasColumnName("unidade_id");
            e.Property(x => x.DiaOperacional).HasColumnName("dia_operacional");
            e.Property(x => x.Numero).HasColumnName("numero");
            e.Property(x => x.Identificacao).HasColumnName("identificacao");
            e.Property(x => x.MesaId).HasColumnName("mesa_id");
            e.Property(x => x.Canal).HasColumnName("canal");
            e.Property(x => x.GarcomId).HasColumnName("garcom_id");
            e.Property(x => x.Pessoas).HasColumnName("pessoas");
            e.Property(x => x.Estado).HasColumnName("estado");
            e.Property(x => x.AbertaEm).HasColumnName("aberta_em");
            e.Property(x => x.FechadaEm).HasColumnName("fechada_em");
            e.Property(x => x.TaxaServicoPercentual).HasColumnName("taxa_servico_percentual").HasColumnType("numeric(5,2)");
            e.Property(x => x.TaxaServicoRemovida).HasColumnName("taxa_servico_removida");
            e.Property(x => x.Versao).HasColumnName("versao");
            e.Property(x => x.Observacao).HasColumnName("observacao");
            e.Property(x => x.MotivoCancelamento).HasColumnName("motivo_cancelamento");
            e.Property(x => x.JuntadaNaComandaId).HasColumnName("juntada_na_comanda_id");
            e.Property(x => x.ContaPedidaEm).HasColumnName("conta_pedida_em");
            e.Property(x => x.ClienteId).HasColumnName("cliente_id");
        });
        modelBuilder.Entity<RodadaRow>(e =>
        {
            e.ToTable("rodadas");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.OrganizacaoId).HasColumnName("organizacao_id");
            e.Property(x => x.UnidadeId).HasColumnName("unidade_id");
            e.Property(x => x.ComandaId).HasColumnName("comanda_id");
            e.Property(x => x.EnviadaPor).HasColumnName("enviada_por");
            e.Property(x => x.EnviadaEm).HasColumnName("enviada_em");
            e.Property(x => x.DesfeitaEm).HasColumnName("desfeita_em");
            e.Property(x => x.ComandaVersao).HasColumnName("comanda_versao");
        });
        modelBuilder.Entity<ItemRow>(e =>
        {
            e.ToTable("itens_comanda");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.OrganizacaoId).HasColumnName("organizacao_id");
            e.Property(x => x.ComandaId).HasColumnName("comanda_id");
            e.Property(x => x.RodadaId).HasColumnName("rodada_id");
            e.Property(x => x.Posicao).HasColumnName("posicao");
            e.Property(x => x.ProdutoId).HasColumnName("produto_id");
            e.Property(x => x.ProdutoNome).HasColumnName("produto_nome");
            e.Property(x => x.PrecoCentavos).HasColumnName("preco_centavos");
            e.Property(x => x.Quantidade).HasColumnName("quantidade");
            e.Property(x => x.Observacao).HasColumnName("observacao");
            e.Property(x => x.Estado).HasColumnName("estado");
            e.Property(x => x.MotivoCancelamento).HasColumnName("motivo_cancelamento");
            e.Property(x => x.CanceladoPor).HasColumnName("cancelado_por");
            e.Property(x => x.CanceladoEm).HasColumnName("cancelado_em");
            e.Property(x => x.Tipo).HasColumnName("tipo");
            e.Property(x => x.MotivoTipo).HasColumnName("motivo_tipo");
            e.Property(x => x.TipoPor).HasColumnName("tipo_por");
            e.Property(x => x.TipoEm).HasColumnName("tipo_em");
            e.Property(x => x.Assento).HasColumnName("assento");
            e.Property(x => x.PromocaoId).HasColumnName("promocao_id");
            e.Property(x => x.PromocaoNome).HasColumnName("promocao_nome");
            e.Property(x => x.PromocaoCentavos).HasColumnName("promocao_centavos");
        });
        modelBuilder.Entity<PromocaoRow>(e =>
        {
            e.ToTable("promocoes");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.OrganizacaoId).HasColumnName("organizacao_id");
            e.Property(x => x.UnidadeId).HasColumnName("unidade_id");
            e.Property(x => x.Nome).HasColumnName("nome");
            e.Property(x => x.Tipo).HasColumnName("tipo");
            e.Property(x => x.Percentual).HasColumnName("percentual").HasColumnType("numeric(5,2)");
            e.Property(x => x.ValorCentavos).HasColumnName("valor_centavos");
            e.Property(x => x.Ativo).HasColumnName("ativo");
            e.Property(x => x.ValidoDe).HasColumnName("valido_de");
            e.Property(x => x.ValidoAte).HasColumnName("valido_ate");
            e.Property(x => x.DiasSemana).HasColumnName("dias_semana");
            e.Property(x => x.HoraInicio).HasColumnName("hora_inicio");
            e.Property(x => x.HoraFim).HasColumnName("hora_fim");
            e.Property(x => x.Versao).HasColumnName("versao");
            e.Property(x => x.CriadoPor).HasColumnName("criado_por");
            e.Property(x => x.CriadoEm).HasColumnName("criado_em");
            e.Property(x => x.AtualizadoPor).HasColumnName("atualizado_por");
            e.Property(x => x.AtualizadoEm).HasColumnName("atualizado_em");
        });
        modelBuilder.Entity<PromocaoProdutoRow>(e =>
        {
            e.ToTable("promocao_produtos");
            e.HasKey(x => new { x.OrganizacaoId, x.PromocaoId, x.ProdutoId });
            e.Property(x => x.OrganizacaoId).HasColumnName("organizacao_id");
            e.Property(x => x.PromocaoId).HasColumnName("promocao_id");
            e.Property(x => x.ProdutoId).HasColumnName("produto_id");
            e.Property(x => x.Quantidade).HasColumnName("quantidade");
        });
        modelBuilder.Entity<DescontoRow>(e =>
        {
            e.ToTable("descontos_comanda");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.OrganizacaoId).HasColumnName("organizacao_id");
            e.Property(x => x.UnidadeId).HasColumnName("unidade_id");
            e.Property(x => x.ComandaId).HasColumnName("comanda_id");
            e.Property(x => x.ItemId).HasColumnName("item_id");
            e.Property(x => x.Forma).HasColumnName("forma");
            e.Property(x => x.Percentual).HasColumnName("percentual").HasColumnType("numeric(5,2)");
            e.Property(x => x.ValorCentavos).HasColumnName("valor_centavos");
            e.Property(x => x.AplicadoCentavos).HasColumnName("aplicado_centavos");
            e.Property(x => x.Motivo).HasColumnName("motivo");
            e.Property(x => x.CriadoPor).HasColumnName("criado_por");
            e.Property(x => x.CriadoEm).HasColumnName("criado_em");
            e.Property(x => x.PromocaoId).HasColumnName("promocao_id");
        });
        modelBuilder.Entity<DivisaoRow>(e =>
        {
            e.ToTable("divisoes");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.OrganizacaoId).HasColumnName("organizacao_id");
            e.Property(x => x.UnidadeId).HasColumnName("unidade_id");
            e.Property(x => x.ComandaId).HasColumnName("comanda_id");
            e.Property(x => x.Modo).HasColumnName("modo");
            e.Property(x => x.ComandaVersao).HasColumnName("comanda_versao");
            e.Property(x => x.Assinatura).HasColumnName("assinatura");
            e.Property(x => x.TotalCentavos).HasColumnName("total_centavos");
            e.Property(x => x.TaxaServicoCentavos).HasColumnName("taxa_servico_centavos");
            e.Property(x => x.GorjetaCentavos).HasColumnName("gorjeta_centavos");
            e.Property(x => x.CriadoPor).HasColumnName("criado_por");
            e.Property(x => x.CriadoEm).HasColumnName("criado_em");
        });
        modelBuilder.Entity<DivisaoParteRow>(e =>
        {
            e.ToTable("divisao_partes");
            e.HasKey(x => new { x.DivisaoId, x.Numero });
            e.Property(x => x.OrganizacaoId).HasColumnName("organizacao_id");
            e.Property(x => x.DivisaoId).HasColumnName("divisao_id");
            e.Property(x => x.Numero).HasColumnName("numero");
            e.Property(x => x.Assento).HasColumnName("assento");
            e.Property(x => x.ItemIds).HasColumnName("item_ids");
            e.Property(x => x.ConsumoCentavos).HasColumnName("consumo_centavos");
            e.Property(x => x.TaxaServicoCentavos).HasColumnName("taxa_servico_centavos");
            e.Property(x => x.TotalCentavos).HasColumnName("total_centavos");
            e.Property(x => x.GorjetaCentavos).HasColumnName("gorjeta_centavos");
        });
        modelBuilder.Entity<ItemOpcaoRow>(e =>
        {
            e.ToTable("item_opcoes");
            e.HasKey(x => new { x.OrganizacaoId, x.ItemId, x.OpcaoId });
            e.Property(x => x.OrganizacaoId).HasColumnName("organizacao_id");
            e.Property(x => x.ItemId).HasColumnName("item_id");
            e.Property(x => x.OpcaoId).HasColumnName("opcao_id");
            e.Property(x => x.GrupoId).HasColumnName("grupo_id");
            e.Property(x => x.Nome).HasColumnName("nome");
            e.Property(x => x.PrecoCentavos).HasColumnName("preco_centavos");
        });
        modelBuilder.Entity<NumeracaoRow>(e =>
        {
            e.ToTable("comanda_numeracao");
            e.HasKey(x => new { x.OrganizacaoId, x.UnidadeId, x.DiaOperacional });
            e.Property(x => x.OrganizacaoId).HasColumnName("organizacao_id");
            e.Property(x => x.UnidadeId).HasColumnName("unidade_id");
            e.Property(x => x.DiaOperacional).HasColumnName("dia_operacional");
            e.Property(x => x.Ultimo).HasColumnName("ultimo");
        });
    }
}

/// <summary>
/// The tables on PostgreSQL. Joins the caller's unit of work (<see cref="TenantUnitOfWork.Require"/>); never filters on <c>organizacao_id</c> (RLS does). Inserting is one
/// <c>INSERT ... ON CONFLICT DO NOTHING</c> against the unique index on the lower-cased identification, so two simultaneous inserts cannot abort the transaction: the loser gets zero rows.
/// </summary>
public sealed class PostgresMesasStore : IMesasStore
{
    public async Task<bool> TentarInserirAsync(Guid organizationId, Mesa mesa, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(mesa);
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var rows = await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO mesas (id, organizacao_id, unidade_id, identificacao, capacidade, ativa, criada_em, area_id)
            VALUES ({mesa.Id}, {organizationId}, {mesa.UnidadeId}, {mesa.Identificacao}, {mesa.Capacidade}, {mesa.Ativa}, {now}, {mesa.AreaId})
            ON CONFLICT (organizacao_id, unidade_id, lower(identificacao)) DO NOTHING
            """,
            cancellationToken);
        return rows == 1;
    }

    public async Task<IReadOnlyList<Mesa>> ListarAtivasAsync(Guid organizationId, Guid unitId, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        return await Ativas(context, unitId).Select(m => new Mesa(m.Id, m.UnidadeId, m.Identificacao, m.Capacidade, m.Ativa, m.AreaId)).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Mesa>> ListarTodasAsync(Guid organizationId, Guid unitId, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        return await context.Mesas.AsNoTracking().Where(m => m.UnidadeId == unitId).OrderBy(m => m.Identificacao).ThenBy(m => m.Id)
            .Select(m => new Mesa(m.Id, m.UnidadeId, m.Identificacao, m.Capacidade, m.Ativa, m.AreaId))
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> AtualizarAsync(Guid organizationId, Guid unitId, Guid mesaId, int? capacidade, bool ativa, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        return await context.Database.ExecuteSqlAsync($"UPDATE mesas SET capacidade = {capacidade}, ativa = {ativa} WHERE id = {mesaId} AND unidade_id = {unitId}", cancellationToken) == 1;
    }

    public async Task<Mesa?> AcharAtivaAsync(Guid organizationId, Guid unitId, Guid mesaId, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        return await context.Mesas.AsNoTracking()
            .Where(m => m.Id == mesaId && m.UnidadeId == unitId && m.Ativa)
            .Select(m => new Mesa(m.Id, m.UnidadeId, m.Identificacao, m.Capacidade, m.Ativa, m.AreaId))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<Mesa?> AcharAsync(Guid organizationId, Guid unitId, Guid mesaId, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        return await context.Mesas.AsNoTracking()
            .Where(m => m.Id == mesaId && m.UnidadeId == unitId)
            .Select(m => new Mesa(m.Id, m.UnidadeId, m.Identificacao, m.Capacidade, m.Ativa, m.AreaId))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, OcupacaoDaMesa>> OcupacaoAsync(Guid organizationId, Guid unitId, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var rows = await Ocupacao(context, unitId).ToListAsync(cancellationToken);
        return rows.ToDictionary(r => r.MesaId, r => new OcupacaoDaMesa(r.Abertas, r.Aguardando, r.PrimeiraAbertura));
    }

    public async Task<IReadOnlyList<Area>> ListarAreasAtivasAsync(Guid organizationId, Guid unitId, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        return await AreasAtivas(context, unitId).Select(a => new Area(a.Id, a.UnidadeId, a.Nome, a.Ativa)).ToListAsync(cancellationToken);
    }

    public async Task<Area?> AcharAreaAtivaAsync(Guid organizationId, Guid unitId, Guid areaId, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        return await context.Areas.AsNoTracking()
            .Where(a => a.Id == areaId && a.UnidadeId == unitId && a.Ativa)
            .Select(a => new Area(a.Id, a.UnidadeId, a.Nome, a.Ativa))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<Area?> AcharAreaAsync(Guid organizationId, Guid unitId, Guid areaId, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        return await context.Areas.AsNoTracking()
            .Where(a => a.Id == areaId && a.UnidadeId == unitId)
            .Select(a => new Area(a.Id, a.UnidadeId, a.Nome, a.Ativa))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<bool> TentarInserirAreaAsync(Guid organizationId, Area area, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(area);
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        await TravarAreasAsync(context, area.UnidadeId, cancellationToken);
        var rows = await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO areas (id, organizacao_id, unidade_id, nome, ativa, criada_em)
            VALUES ({area.Id}, {organizationId}, {area.UnidadeId}, {area.Nome}, {area.Ativa}, {now})
            ON CONFLICT (organizacao_id, unidade_id, lower(nome)) DO NOTHING
            """,
            cancellationToken);
        return rows == 1;
    }

    public async Task<bool> TentarAtualizarAreaAsync(Guid organizationId, Guid unitId, Guid areaId, string nome, bool ativa, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        await TravarAreasAsync(context, unitId, cancellationToken);
        var rows = await context.Database.ExecuteSqlAsync(
            $"""
            UPDATE areas SET nome = {nome}, ativa = {ativa}
            WHERE id = {areaId} AND unidade_id = {unitId}
              AND NOT EXISTS (SELECT 1 FROM areas o WHERE o.unidade_id = {unitId} AND o.id <> {areaId} AND lower(o.nome) = lower({nome}))
            """,
            cancellationToken);
        return rows == 1;
    }

    public async Task<bool> DefinirAreaDaMesaAsync(Guid organizationId, Guid unitId, Guid mesaId, Guid? areaId, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var rows = await context.Database.ExecuteSqlAsync(
            $"UPDATE mesas SET area_id = {areaId} WHERE id = {mesaId} AND unidade_id = {unitId} AND ativa",
            cancellationToken);
        return rows == 1;
    }

    /// <summary>
    /// Serializes the writers of one unit's areas until the unit of work ends, so two simultaneous creates/renames to the same name cannot abort a transaction on the unique index:
    /// the second one waits, then sees the first one's row.
    /// </summary>
    private static Task<int> TravarAreasAsync(MesasDbContext context, Guid unitId, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({"areas:" + unitId.ToString("D")}, 0))", cancellationToken);

    /// <summary>Open comandas per table (count and first opening), exposed so a test can assert its SQL text (no organization filter: RLS does it).</summary>
    internal static IQueryable<OcupacaoRow> Ocupacao(MesasDbContext context, Guid unitId) =>
        context.Comandas.AsNoTracking()
            .Where(c => c.UnidadeId == unitId && c.Estado == "aberta" && c.MesaId != null)
            .GroupBy(c => c.MesaId!.Value)
            .Select(g => new OcupacaoRow { MesaId = g.Key, Abertas = g.Count(), PrimeiraAbertura = g.Min(c => c.AbertaEm), Aguardando = g.Count(c => c.ContaPedidaEm != null) });

    /// <summary>The active areas of the unit by name, exposed so a test can assert its SQL text (no organization filter: RLS does it).</summary>
    internal static IQueryable<AreaRow> AreasAtivas(MesasDbContext context, Guid unitId) =>
        context.Areas.AsNoTracking().Where(a => a.UnidadeId == unitId && a.Ativa).OrderBy(a => a.Nome).ThenBy(a => a.Id);

    /// <summary>The list query, exposed so a test can assert its SQL text (no organization filter: RLS does it).</summary>
    internal static IQueryable<MesaRow> Ativas(MesasDbContext context, Guid unitId) =>
        context.Mesas.AsNoTracking().Where(m => m.UnidadeId == unitId && m.Ativa).OrderBy(m => m.Identificacao).ThenBy(m => m.Id);
}

/// <summary>
/// The reservations on PostgreSQL. Joins the caller's unit of work (<see cref="TenantUnitOfWork.Require"/>); never filters on <c>organizacao_id</c> (RLS does). Writers of one table's bookings queue on
/// an advisory lock of the table; the booking being moved is read <c>FOR UPDATE</c>, so a repeated arrival waits for the first and then finds it done.
/// </summary>
public sealed class PostgresReservasStore : IReservasStore
{
    public async Task TravarMesaAsync(Guid organizationId, Guid mesaId, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        await context.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({"reservas:" + mesaId.ToString("D")}, 0))", cancellationToken);
    }

    public async Task InserirAsync(Guid organizationId, Reserva reserva, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reserva);
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var estado = RegrasDeReserva.Palavra(reserva.Estado);
        await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO reservas (id, organizacao_id, unidade_id, mesa_id, nome, telefone, pessoas, horario, dia_operacional, observacao, estado, comanda_id, criada_em, atualizada_em)
            VALUES ({reserva.Id}, {organizationId}, {reserva.UnidadeId}, {reserva.MesaId}, {reserva.Nome}, {reserva.Telefone}, {reserva.Pessoas}, {reserva.Horario}, {reserva.DiaOperacional}, {reserva.Observacao}, {estado}, {reserva.ComandaId}, {reserva.CriadaEm}, {reserva.CriadaEm})
            """,
            cancellationToken);
    }

    public async Task<IReadOnlyList<ReservaNaMesa>> EmEsperaDaMesaAsync(Guid organizationId, Guid unitId, Guid mesaId, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var rows = await EmEspera(context, unitId).Where(r => r.MesaId == mesaId).Select(r => new { MesaId = r.MesaId!.Value, r.Horario }).ToListAsync(cancellationToken);
        return [.. rows.Select(r => new ReservaNaMesa(r.MesaId, r.Horario, EstadoDaReserva.Reservada))];
    }

    public async Task<IReadOnlyList<ReservaNaMesa>> EmEsperaComMesaAsync(Guid organizationId, Guid unitId, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var rows = await EmEspera(context, unitId).Select(r => new { MesaId = r.MesaId!.Value, r.Horario }).ToListAsync(cancellationToken);
        return [.. rows.Select(r => new ReservaNaMesa(r.MesaId, r.Horario, EstadoDaReserva.Reservada))];
    }

    public async Task<Reserva?> AcharParaMudarAsync(Guid organizationId, Guid unitId, Guid reservaId, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var row = await context.Reservas
            .FromSql($"SELECT * FROM reservas WHERE id = {reservaId} AND unidade_id = {unitId} FOR UPDATE")
            .AsNoTracking()
            .SingleOrDefaultAsync(cancellationToken);
        return row is null ? null : Mapear(row);
    }

    public async Task MudarEstadoAsync(Guid organizationId, Guid reservaId, EstadoDaReserva estado, Guid? comandaId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var palavra = RegrasDeReserva.Palavra(estado);
        var rows = await context.Database.ExecuteSqlAsync($"UPDATE reservas SET estado = {palavra}, comanda_id = {comandaId}, atualizada_em = {now} WHERE id = {reservaId} AND estado = 'reservada'", cancellationToken);
        if (rows != 1)
        {
            throw new InvalidOperationException("The reservation is not waiting any more.");
        }
    }

    public async Task<IReadOnlyList<Reserva>> ListarDoDiaAsync(Guid organizationId, Guid unitId, DateOnly dia, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var rows = await DoDia(context, unitId, dia).ToListAsync(cancellationToken);
        return [.. rows.Select(Mapear)];
    }

    /// <summary>The waiting bookings of the unit that name a table, exposed so a test can assert its SQL text (no organization filter: RLS does it).</summary>
    internal static IQueryable<ReservaRow> EmEspera(MesasDbContext context, Guid unitId) =>
        context.Reservas.AsNoTracking().Where(r => r.UnidadeId == unitId && r.Estado == "reservada" && r.MesaId != null);

    /// <summary>The bookings of one operating day by time, exposed so a test can assert its SQL text (no organization filter: RLS does it).</summary>
    internal static IQueryable<ReservaRow> DoDia(MesasDbContext context, Guid unitId, DateOnly dia) =>
        context.Reservas.AsNoTracking().Where(r => r.UnidadeId == unitId && r.DiaOperacional == dia).OrderBy(r => r.Horario).ThenBy(r => r.Id);

    private static Reserva Mapear(ReservaRow r) =>
        new(r.Id, r.UnidadeId, r.MesaId, r.Nome, r.Telefone, r.Pessoas, r.Horario, r.DiaOperacional, r.Observacao, RegrasDeReserva.EstadoDe(r.Estado), r.ComandaId, r.CriadaEm);
}

/// <summary>
/// The comandas on PostgreSQL. Joins the caller's unit of work (<see cref="TenantUnitOfWork.Require"/>); never filters on <c>organizacao_id</c> (RLS does). The display number is one
/// upsert on the per-day counter row: concurrent opens queue on the row lock (no aborted transaction, no gap, no repeat) and a rollback gives the number back.
/// </summary>
public sealed class PostgresComandasStore : IComandasStore
{
    public async Task<int> ProximoNumeroAsync(Guid organizationId, Guid unitId, DateOnly dia, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO comanda_numeracao (organizacao_id, unidade_id, dia_operacional, ultimo)
            VALUES ({organizationId}, {unitId}, {dia}, 1)
            ON CONFLICT (organizacao_id, unidade_id, dia_operacional) DO UPDATE SET ultimo = comanda_numeracao.ultimo + 1
            """,
            cancellationToken);
        return await context.Numeracoes.AsNoTracking().Where(n => n.UnidadeId == unitId && n.DiaOperacional == dia).Select(n => n.Ultimo).SingleAsync(cancellationToken);
    }

    public async Task<bool> TentarInserirAsync(Guid organizationId, Comanda comanda, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(comanda);
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var estado = RegrasDeComanda.Palavra(comanda.Estado);
        var linhas = await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO comandas (id, organizacao_id, unidade_id, dia_operacional, numero, identificacao, mesa_id, canal, garcom_id, pessoas, estado, aberta_em, fechada_em, taxa_servico_percentual, taxa_servico_removida, versao)
            VALUES ({comanda.Id}, {organizationId}, {comanda.UnidadeId}, {comanda.DiaOperacional}, {comanda.Numero}, {comanda.Identificacao}, {comanda.MesaId}, {comanda.Canal}, {comanda.GarcomId}, {comanda.Pessoas}, {estado}, {comanda.AbertaEm}, {comanda.FechadaEm}, {comanda.TaxaServicoPercentual}, {comanda.TaxaServicoRemovida}, {comanda.Versao})
            ON CONFLICT (organizacao_id, id) DO NOTHING
            """,
            cancellationToken);
        return linhas == 1;
    }

    public async Task<Comanda?> AcharNaOrganizacaoAsync(Guid organizationId, Guid comandaId, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var c = await context.Comandas.AsNoTracking().Where(x => x.Id == comandaId).FirstOrDefaultAsync(cancellationToken);
        return c is null ? null : ParaComanda(c);
    }

    public async Task<Comanda?> AcharAsync(Guid organizationId, Guid unitId, Guid comandaId, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var c = await Achar(context, unitId, comandaId).FirstOrDefaultAsync(cancellationToken);
        return c is null ? null : ParaComanda(c);
    }

    public async Task<bool> AvancarVersaoAsync(Guid organizationId, Guid comandaId, int versaoEsperada, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var rows = await context.Database.ExecuteSqlAsync(
            $"UPDATE comandas SET versao = versao + 1 WHERE id = {comandaId} AND versao = {versaoEsperada} AND estado = 'aberta'",
            cancellationToken);
        return rows == 1;
    }

    public async Task<bool> AvancarVersaoSemConferirAsync(Guid organizationId, Guid comandaId, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var rows = await context.Database.ExecuteSqlAsync($"UPDATE comandas SET versao = versao + 1 WHERE id = {comandaId} AND estado = 'aberta'", cancellationToken);
        return rows == 1;
    }

    public async Task<bool> FecharAsync(Guid organizationId, Guid comandaId, DateTimeOffset fechadaEm, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var rows = await context.Database.ExecuteSqlAsync(
            $"UPDATE comandas SET estado = 'fechada', fechada_em = {fechadaEm}, conta_pedida_em = NULL, conta_pedida_por = NULL WHERE id = {comandaId} AND estado = 'aberta'",
            cancellationToken);
        return rows == 1;
    }

    public async Task<bool> TrocarMesaAsync(Guid organizationId, Guid comandaId, Guid mesaId, string identificacao, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var rows = await context.Database.ExecuteSqlAsync(
            $"UPDATE comandas SET mesa_id = {mesaId}, identificacao = {identificacao} WHERE id = {comandaId} AND estado = 'aberta'",
            cancellationToken);
        return rows == 1;
    }

    public async Task<bool> RenomearAsync(Guid organizationId, Guid comandaId, string identificacao, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var rows = await context.Database.ExecuteSqlAsync($"UPDATE comandas SET identificacao = {identificacao} WHERE id = {comandaId} AND estado = 'aberta'", cancellationToken);
        return rows == 1;
    }

    public async Task<bool> TrocarGarcomAsync(Guid organizationId, Guid comandaId, Guid garcomId, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var rows = await context.Database.ExecuteSqlAsync($"UPDATE comandas SET garcom_id = {garcomId} WHERE id = {comandaId} AND estado = 'aberta'", cancellationToken);
        return rows == 1;
    }

    public async Task<bool> VincularClienteAsync(Guid organizationId, Guid comandaId, Guid? clienteId, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var rows = await context.Database.ExecuteSqlAsync($"UPDATE comandas SET cliente_id = {clienteId} WHERE id = {comandaId} AND estado = 'aberta'", cancellationToken);
        return rows == 1;
    }

    public async Task<bool> AtualizarDadosAsync(Guid organizationId, Guid comandaId, int? pessoas, string? observacao, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var rows = await context.Database.ExecuteSqlAsync($"UPDATE comandas SET pessoas = {pessoas}, observacao = {observacao} WHERE id = {comandaId} AND estado = 'aberta'", cancellationToken);
        return rows == 1;
    }

    public async Task<bool> CancelarAsync(Guid organizationId, Guid comandaId, string motivo, Guid por, DateTimeOffset quando, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var rows = await context.Database.ExecuteSqlAsync(
            $"UPDATE comandas SET estado = 'cancelada', fechada_em = {quando}, conta_pedida_em = NULL, conta_pedida_por = NULL, motivo_cancelamento = {motivo}, cancelada_por = {por} WHERE id = {comandaId} AND estado = 'aberta'",
            cancellationToken);
        return rows == 1;
    }

    public async Task<bool> JuntarAsync(Guid organizationId, Guid comandaId, Guid destinoId, Guid por, DateTimeOffset quando, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var rows = await context.Database.ExecuteSqlAsync(
            $"UPDATE comandas SET estado = 'juntada', fechada_em = {quando}, conta_pedida_em = NULL, conta_pedida_por = NULL, juntada_na_comanda_id = {destinoId}, juntada_por = {por} WHERE id = {comandaId} AND estado = 'aberta'",
            cancellationToken);
        return rows == 1;
    }

    public async Task<bool> MarcarContaPedidaAsync(Guid organizationId, Guid comandaId, Guid por, DateTimeOffset quando, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var rows = await context.Database.ExecuteSqlAsync(
            $"UPDATE comandas SET conta_pedida_em = {quando}, conta_pedida_por = {por} WHERE id = {comandaId} AND estado = 'aberta' AND conta_pedida_em IS NULL",
            cancellationToken);
        return rows == 1;
    }

    public async Task<bool> RemoverTaxaServicoAsync(Guid organizationId, Guid comandaId, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var rows = await context.Database.ExecuteSqlAsync(
            $"UPDATE comandas SET taxa_servico_removida = true WHERE id = {comandaId} AND estado = 'aberta' AND NOT taxa_servico_removida",
            cancellationToken);
        return rows == 1;
    }

    public async Task<IReadOnlyList<Comanda>> ListarAbertasAsync(Guid organizationId, Guid unitId, ConsultaDaCentral consulta, int limite, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(consulta);
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var rows = await Abertas(context, unitId, consulta.GarcomId, consulta.MesaId, consulta.AbertaAte, consulta.Numero).Take(limite).ToListAsync(cancellationToken);
        return rows.Select(c => ParaComanda(c)).ToList();
    }

    public async Task<int> ContarAbertasAsync(Guid organizationId, Guid unitId, ConsultaDaCentral consulta, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(consulta);
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        return await Abertas(context, unitId, consulta.GarcomId, consulta.MesaId, consulta.AbertaAte, consulta.Numero).CountAsync(cancellationToken);
    }

    public async Task<Comanda?> UltimaFechadaDaMesaAsync(Guid organizationId, Guid unitId, Guid mesaId, Guid? garcomId, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var c = await UltimaFechadaDaMesa(context, unitId, mesaId, garcomId).FirstOrDefaultAsync(cancellationToken);
        return c is null ? null : ParaComanda(c);
    }

    private static Comanda ParaComanda(ComandaRow c) =>
        new(c.Id, c.UnidadeId, c.DiaOperacional, c.Numero, c.Identificacao, c.MesaId, c.Canal, c.GarcomId, c.Pessoas, RegrasDeComanda.Estado(c.Estado), c.AbertaEm, c.FechadaEm, c.TaxaServicoPercentual, c.TaxaServicoRemovida, c.Versao, c.Observacao, c.MotivoCancelamento, c.JuntadaNaComandaId, c.ContaPedidaEm, c.ClienteId);

    /// <summary>The last-closed query, exposed so a test can assert its SQL text (unit filter explicit, no organization filter: RLS does it).</summary>
    internal static IQueryable<ComandaRow> UltimaFechadaDaMesa(MesasDbContext context, Guid unitId, Guid mesaId, Guid? garcomId)
    {
        var query = context.Comandas.AsNoTracking().Where(c => c.UnidadeId == unitId && c.MesaId == mesaId && c.Estado == "fechada");
        if (garcomId is { } own)
        {
            query = query.Where(c => c.GarcomId == own);
        }

        return query.OrderByDescending(c => c.FechadaEm).ThenBy(c => c.Id).Take(1);
    }

    /// <summary>The lookup query, exposed so a test can assert its SQL text (no organization filter: RLS does it).</summary>
    internal static IQueryable<ComandaRow> Achar(MesasDbContext context, Guid unitId, Guid comandaId) =>
        context.Comandas.AsNoTracking().Where(c => c.UnidadeId == unitId && c.Id == comandaId);

    /// <summary>The list query, exposed so a test can assert its SQL text (no organization filter: RLS does it).</summary>
    internal static IQueryable<ComandaRow> Abertas(MesasDbContext context, Guid unitId, Guid? garcomId, Guid? mesaId = null, DateTimeOffset? abertaAte = null, int? numero = null)
    {
        var query = context.Comandas.AsNoTracking().Where(c => c.UnidadeId == unitId && c.Estado == "aberta");
        if (garcomId is { } own)
        {
            query = query.Where(c => c.GarcomId == own);
        }

        if (mesaId is { } mesa)
        {
            query = query.Where(c => c.MesaId == mesa);
        }

        if (abertaAte is { } ate)
        {
            query = query.Where(c => c.AbertaEm <= ate);
        }

        if (numero is { } n)
        {
            query = query.Where(c => c.Numero == n);
        }

        return query.OrderByDescending(c => c.AbertaEm).ThenBy(c => c.Id);
    }
}

/// <summary>
/// The rounds and items on PostgreSQL. Joins the caller's unit of work; never filters on <c>organizacao_id</c> (RLS does). The round id is the primary key: a concurrent repeat cannot add a second
/// round (the comanda row lock taken by <see cref="PostgresComandasStore.AvancarVersaoAsync"/> already serializes writers of one comanda).
/// </summary>
public sealed class PostgresRodadasStore : IRodadasStore
{
    public async Task<RodadaComItens?> AcharRodadaAsync(Guid organizationId, Guid rodadaId, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var rodada = await context.Rodadas.AsNoTracking().Where(r => r.Id == rodadaId).FirstOrDefaultAsync(cancellationToken);
        if (rodada is null)
        {
            return null;
        }

        var itens = await ItensDaRodada(context, rodadaId).ToListAsync(cancellationToken);
        var escolhas = await EscolhasAsync(context, itens, cancellationToken);
        return new RodadaComItens(new Rodada(rodada.Id, rodada.ComandaId, rodada.UnidadeId, rodada.EnviadaPor, rodada.EnviadaEm, rodada.DesfeitaEm, rodada.ComandaVersao), itens.Select(i => ParaItem(i, escolhas)).ToList());
    }

    public async Task<IReadOnlyList<ItemDaComanda>> ListarItensAsync(Guid organizationId, Guid comandaId, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var rows = await ItensDaComanda(context, comandaId).ToListAsync(cancellationToken);
        var escolhas = await EscolhasAsync(context, rows, cancellationToken);
        return rows.Select(i => ParaItem(i, escolhas)).ToList();
    }

    public async Task<ItemDaComanda?> AcharItemAsync(Guid organizationId, Guid itemId, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var row = await context.Itens.AsNoTracking().Where(i => i.Id == itemId).FirstOrDefaultAsync(cancellationToken);
        return row is null ? null : ParaItem(row, await EscolhasAsync(context, [row], cancellationToken));
    }

    public async Task InserirRodadaAsync(Guid organizationId, RodadaComItens rodada, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rodada);
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var r = rodada.Rodada;
        await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO rodadas (id, organizacao_id, unidade_id, comanda_id, enviada_por, enviada_em, desfeita_em, comanda_versao)
            VALUES ({r.Id}, {organizationId}, {r.UnidadeId}, {r.ComandaId}, {r.EnviadaPor}, {r.EnviadaEm}, {r.DesfeitaEm}, {r.ComandaVersao})
            """,
            cancellationToken);
        foreach (var i in rodada.Itens)
        {
            var estado = RegrasDeRodada.Palavra(i.Estado);
            await context.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO itens_comanda (id, organizacao_id, comanda_id, rodada_id, posicao, produto_id, produto_nome, preco_centavos, quantidade, observacao, estado, motivo_cancelamento, cancelado_por, cancelado_em, assento, promocao_id, promocao_nome, promocao_centavos)
                VALUES ({i.Id}, {organizationId}, {i.ComandaId}, {i.RodadaId}, {i.Posicao}, {i.ProdutoId}, {i.ProdutoNome}, {i.PrecoCentavos}, {i.Quantidade}, {i.Observacao}, {estado}, {i.MotivoCancelamento}, {i.CanceladoPor}, {i.CanceladoEm}, {i.Assento}, {i.PromocaoId}, {i.PromocaoNome}, {i.PromocaoCentavos})
                """,
                cancellationToken);
            foreach (var o in i.Opcoes)
            {
                await context.Database.ExecuteSqlAsync(
                    $"""
                    INSERT INTO item_opcoes (organizacao_id, item_id, opcao_id, grupo_id, nome, preco_centavos)
                    VALUES ({organizationId}, {i.Id}, {o.OpcaoId}, {o.GrupoId}, {o.Nome}, {o.PrecoCentavos})
                    """,
                    cancellationToken);
            }
        }
    }

    public async Task RegistrarFrequenciaAsync(Guid organizationId, Guid unitId, Guid garcomId, IReadOnlyCollection<Guid> produtos, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(produtos);
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        foreach (var produto in produtos)
        {
            await context.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO produtos_frequencia (organizacao_id, unidade_id, produto_id, lancamentos)
                VALUES ({organizationId}, {unitId}, {produto}, 1)
                ON CONFLICT (organizacao_id, unidade_id, produto_id) DO UPDATE SET lancamentos = produtos_frequencia.lancamentos + 1
                """,
                cancellationToken);
            await context.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO produtos_frequencia_garcom (organizacao_id, unidade_id, garcom_id, produto_id, lancamentos)
                VALUES ({organizationId}, {unitId}, {garcomId}, {produto}, 1)
                ON CONFLICT (organizacao_id, unidade_id, garcom_id, produto_id) DO UPDATE SET lancamentos = produtos_frequencia_garcom.lancamentos + 1
                """,
                cancellationToken);
        }
    }

    public async Task RegistrarFrequenciaDeOpcoesAsync(Guid organizationId, Guid unitId, IReadOnlyCollection<(Guid ProdutoId, Guid OpcaoId)> usos, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(usos);
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        foreach (var (produto, opcao) in usos)
        {
            await context.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO opcoes_frequencia (organizacao_id, unidade_id, produto_id, opcao_id, lancamentos)
                VALUES ({organizationId}, {unitId}, {produto}, {opcao}, 1)
                ON CONFLICT (organizacao_id, unidade_id, produto_id, opcao_id) DO UPDATE SET lancamentos = opcoes_frequencia.lancamentos + 1
                """,
                cancellationToken);
        }
    }

    public async Task<bool> CancelarItemAsync(Guid organizationId, Guid itemId, string motivo, Guid por, DateTimeOffset quando, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var rows = await context.Database.ExecuteSqlAsync(
            $"UPDATE itens_comanda SET estado = 'cancelado', motivo_cancelamento = {motivo}, cancelado_por = {por}, cancelado_em = {quando} WHERE id = {itemId} AND estado = 'lancado'",
            cancellationToken);
        return rows == 1;
    }

    public async Task<bool> DefinirTipoAsync(Guid organizationId, Guid itemId, TipoDoItem tipo, string motivo, Guid por, DateTimeOffset quando, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var palavra = RegrasDeDesconto.Palavra(tipo);
        var rows = await context.Database.ExecuteSqlAsync(
            $"UPDATE itens_comanda SET tipo = {palavra}, motivo_tipo = {motivo}, tipo_por = {por}, tipo_em = {quando} WHERE id = {itemId} AND estado = 'lancado' AND tipo = 'normal'",
            cancellationToken);
        return rows == 1;
    }

    public async Task<bool> AlterarItemAsync(Guid organizationId, Guid itemId, int quantidade, string? observacao, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var rows = await context.Database.ExecuteSqlAsync($"UPDATE itens_comanda SET quantidade = {quantidade}, observacao = {observacao} WHERE id = {itemId} AND estado = 'lancado'", cancellationToken);
        return rows == 1;
    }

    public async Task<int> CancelarItensVivosAsync(Guid organizationId, Guid comandaId, string motivo, Guid por, DateTimeOffset quando, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        return await context.Database.ExecuteSqlAsync(
            $"UPDATE itens_comanda SET estado = 'cancelado', motivo_cancelamento = {motivo}, cancelado_por = {por}, cancelado_em = {quando} WHERE comanda_id = {comandaId} AND estado = 'lancado'",
            cancellationToken);
    }

    public async Task<int> MoverItensAsync(Guid organizationId, IReadOnlyCollection<Guid> itemIds, Guid destinoId, int destinoVersao, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var ids = itemIds.ToArray();
        var rodadas = await context.Itens.AsNoTracking().Where(i => ids.Contains(i.Id)).Select(i => i.RodadaId).Distinct().ToListAsync(cancellationToken);
        var movidos = 0;
        foreach (var antiga in rodadas)
        {
            // The items keep their send time, author and position, in a copy of their round that belongs to the destination: undoing the old round can never reach an item that left it.
            var nova = EntityId.New().Value;
            await context.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO rodadas (id, organizacao_id, unidade_id, comanda_id, enviada_por, enviada_em, desfeita_em, comanda_versao)
                SELECT {nova}, organizacao_id, unidade_id, {destinoId}, enviada_por, enviada_em, desfeita_em, {destinoVersao} FROM rodadas WHERE id = {antiga}
                """,
                cancellationToken);
            movidos += await context.Database.ExecuteSqlAsync(
                $"UPDATE itens_comanda SET comanda_id = {destinoId}, rodada_id = {nova} WHERE rodada_id = {antiga} AND id = ANY({ids}) AND estado = 'lancado'",
                cancellationToken);
        }

        return movidos;
    }

    public async Task<bool> DesfazerRodadaAsync(Guid organizationId, Guid rodadaId, string motivo, Guid por, DateTimeOffset quando, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var rows = await context.Database.ExecuteSqlAsync($"UPDATE rodadas SET desfeita_em = {quando} WHERE id = {rodadaId} AND desfeita_em IS NULL", cancellationToken);
        if (rows != 1)
        {
            return false;
        }

        await context.Database.ExecuteSqlAsync(
            $"UPDATE itens_comanda SET estado = 'cancelado', motivo_cancelamento = {motivo}, cancelado_por = {por}, cancelado_em = {quando} WHERE rodada_id = {rodadaId} AND estado = 'lancado'",
            cancellationToken);
        return true;
    }

    /// <summary>The items of one comanda in launch order (round send time, then position in the round), exposed so a test can assert its SQL text.</summary>
    internal static IQueryable<ItemRow> ItensDaComanda(MesasDbContext context, Guid comandaId) =>
        context.Itens.AsNoTracking().Where(i => i.ComandaId == comandaId)
            .Join(context.Rodadas.AsNoTracking(), i => i.RodadaId, r => r.Id, (i, r) => new { Item = i, r.EnviadaEm })
            .OrderBy(x => x.EnviadaEm).ThenBy(x => x.Item.RodadaId).ThenBy(x => x.Item.Posicao)
            .Select(x => x.Item);

    /// <summary>The items of one round in launch order, exposed so a test can assert its SQL text (no organization filter: RLS does it).</summary>
    internal static IQueryable<ItemRow> ItensDaRodada(MesasDbContext context, Guid rodadaId) =>
        context.Itens.AsNoTracking().Where(i => i.RodadaId == rodadaId).OrderBy(i => i.Posicao);

    /// <summary>The frozen options of these items, in the order they were chosen at launch (name, then id: a stable order).</summary>
    internal static async Task<ILookup<Guid, OpcaoDoItem>> EscolhasAsync(MesasDbContext context, IReadOnlyList<ItemRow> itens, CancellationToken cancellationToken)
    {
        var ids = itens.Select(i => i.Id).ToList();
        var rows = ids.Count == 0 ? [] : await context.ItemOpcoes.AsNoTracking().Where(o => ids.Contains(o.ItemId)).OrderBy(o => o.Nome).ThenBy(o => o.OpcaoId).ToListAsync(cancellationToken);
        return rows.ToLookup(o => o.ItemId, o => new OpcaoDoItem(o.OpcaoId, o.GrupoId, o.Nome, o.PrecoCentavos));
    }

    internal static ItemDaComanda ParaItem(ItemRow i, ILookup<Guid, OpcaoDoItem> escolhas) =>
        new(i.Id, i.ComandaId, i.RodadaId, i.Posicao, i.ProdutoId, i.ProdutoNome, i.PrecoCentavos, i.Quantidade, i.Observacao, RegrasDeRodada.EstadoDe(i.Estado), i.MotivoCancelamento, i.CanceladoPor, i.CanceladoEm, escolhas[i.Id].ToList(), RegrasDeDesconto.Tipo(i.Tipo), i.MotivoTipo, i.Assento, i.PromocaoId, i.PromocaoNome, i.PromocaoCentavos);
}

internal sealed class GarcomRow
{
    public Guid Id { get; set; }

    public string Nome { get; set; } = "";
}

internal sealed class HistoricoRow
{
    public Guid Id { get; set; }

    public string Acao { get; set; } = "";

    public DateTimeOffset Quando { get; set; }

    public Guid? UsuarioId { get; set; }

    public string? UsuarioNome { get; set; }

    public string? Antes { get; set; }

    public string? Depois { get; set; }
}

/// <summary>
/// The timeline of a comanda from the audit trail (<c>auditoria_registros</c>, successes only): records about the comanda itself, about its rounds and items (their ids are the audit object) and about its
/// payments (the record carries the comanda id). RLS filters the organization. Only top-level scalar fields are exposed, and never a key <see cref="SensitiveData"/> calls sensitive (the audit already refuses
/// to store one; this is the second wall).
/// </summary>
public sealed class PostgresHistoricoDaComanda : IHistoricoDaComanda
{
    private static readonly HashSet<string> Escondidos = new(StringComparer.Ordinal) { "versao" };

    public async Task<IReadOnlyList<EventoDoHistorico>> ListarAsync(Guid organizationId, Guid comandaId, int limite, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var id = comandaId.ToString("D");
        var rows = await context.Database.SqlQuery<HistoricoRow>(
            $"""
            SELECT a.id AS "Id", a.acao AS "Acao", a.ocorrido_em AS "Quando", a.usuario_id AS "UsuarioId", c.nome AS "UsuarioNome", a.antes::text AS "Antes", a.depois::text AS "Depois"
            FROM auditoria_registros a
            LEFT JOIN contas c ON c.organizacao_id = a.organizacao_id AND c.id = a.usuario_id
            WHERE a.resultado = 'sucesso'
              AND ((a.objeto_tipo = 'comanda' AND a.objeto_id = {id})
                OR (a.objeto_tipo = 'rodada' AND a.objeto_id IN (SELECT r.id::text FROM rodadas r WHERE r.comanda_id = {comandaId}))
                OR (a.objeto_tipo = 'item-comanda' AND a.objeto_id IN (SELECT i.id::text FROM itens_comanda i WHERE i.comanda_id = {comandaId}))
                OR (a.objeto_tipo = 'pagamento' AND a.depois ->> 'comandaId' = {id}))
            ORDER BY a.sequencia
            LIMIT {limite}
            """).ToListAsync(cancellationToken);
        return rows.Select(r => new EventoDoHistorico(r.Id, r.Acao, r.Quando, r.UsuarioId, r.UsuarioNome, Campos(r.Antes), Campos(r.Depois))).ToList();
    }

    private static Dictionary<string, string> Campos(string? json)
    {
        var campos = new Dictionary<string, string>(StringComparer.Ordinal);
        if (string.IsNullOrEmpty(json) || JsonNode.Parse(json) is not JsonObject objeto)
        {
            return campos;
        }

        foreach (var (chave, valor) in objeto)
        {
            if (valor is JsonValue escalar && !Escondidos.Contains(chave) && !SensitiveData.IsSensitiveKey(chave))
            {
                campos[chave] = escalar.ToString();
            }
        }

        return campos;
    }
}

/// <summary>Whether an account may take comandas of a unit: an active account linked to it (the composite FK of the comanda already keeps the organization).</summary>
public sealed class PostgresGarconsDaUnidade : IGarconsDaUnidade
{
    public async Task<IReadOnlyList<GarcomDaUnidade>> ListarAsync(Guid organizationId, Guid unitId, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var rows = await context.Database.SqlQuery<GarcomRow>(
            $"""
            SELECT c.id AS "Id", c.nome AS "Nome" FROM contas c
            JOIN usuario_unidades u ON u.organizacao_id = c.organizacao_id AND u.usuario_id = c.id
            WHERE c.ativa AND u.unidade_id = {unitId}
            ORDER BY c.nome, c.id
            """).ToListAsync(cancellationToken);
        return rows.Select(r => new GarcomDaUnidade(r.Id, r.Nome)).ToList();
    }

    public async Task<bool> PodeAtenderAsync(Guid organizationId, Guid unitId, Guid contaId, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var achados = await context.Database.SqlQuery<int>(
            $"""
            SELECT 1 AS "Value" FROM contas c
            JOIN usuario_unidades u ON u.organizacao_id = c.organizacao_id AND u.usuario_id = c.id
            WHERE c.id = {contaId} AND c.ativa AND u.unidade_id = {unitId}
            """).ToListAsync(cancellationToken);
        return achados.Count > 0;
    }
}

/// <summary>
/// What the comanda list shows beside each row: the waiter's name, the consumption, the last launch, the launched units and the last launched item. Joins the caller's unit of work, one query per table for the whole list (never one per comanda); RLS
/// filters, nothing names the organization. The consumption is the one the bill uses (<see cref="RegrasDeRodada.Consumo"/>): launched items, price with options times quantity, courtesies and gifts at zero.
/// Count and last item look only at launched items (cancelled ones, undone rounds included, are out; courtesies and gifts are in): the count is the sum of quantities, the last item is that of the latest sent
/// round and, inside it, of the highest position.
/// </summary>
public sealed class PostgresResumosDasComandas : IResumosDasComandas
{
    public async Task<IReadOnlyDictionary<Guid, ResumoDaComanda>> ResumirAsync(Guid organizationId, IReadOnlyCollection<ComandaParaResumir> comandas, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(comandas);
        if (comandas.Count == 0)
        {
            return new Dictionary<Guid, ResumoDaComanda>();
        }

        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var ids = comandas.Select(c => c.Id).ToList();
        var garcomIds = comandas.Select(c => c.GarcomId).Distinct().ToList();
        var itens = await context.Itens.AsNoTracking().Where(i => ids.Contains(i.ComandaId)).ToListAsync(cancellationToken);
        var escolhas = await PostgresRodadasStore.EscolhasAsync(context, itens, cancellationToken);
        var rodadas = await context.Rodadas.AsNoTracking().Where(r => ids.Contains(r.ComandaId) && r.DesfeitaEm == null).Select(r => new { r.Id, r.ComandaId, r.EnviadaEm }).ToListAsync(cancellationToken);
        var enviadaEm = rodadas.ToDictionary(r => r.Id, r => r.EnviadaEm);
        // A round undone between the two reads leaves its items as they were in the first one: they are out of the bill, as the undo cancels them.
        var consumo = itens.Where(i => enviadaEm.ContainsKey(i.RodadaId)).Select(i => PostgresRodadasStore.ParaItem(i, escolhas)).ToLookup(i => i.ComandaId);
        var ultima = rodadas.GroupBy(r => r.ComandaId).ToDictionary(g => g.Key, g => g.Max(r => r.EnviadaEm));
        var nomes = (await context.Database.SqlQuery<GarcomRow>($"""SELECT c.id AS "Id", c.nome AS "Nome" FROM contas c WHERE c.id = ANY({garcomIds})""").ToListAsync(cancellationToken)).ToDictionary(r => r.Id, r => r.Nome);
        return comandas.ToDictionary(
            c => c.Id,
            c =>
            {
                var lancados = consumo[c.Id].Where(i => i.Estado == EstadoDoItem.Lancado).ToList();
                var item = lancados.OrderByDescending(i => enviadaEm[i.RodadaId]).ThenByDescending(i => i.RodadaId).ThenByDescending(i => i.Posicao).FirstOrDefault();
                return new ResumoDaComanda(
                    nomes.GetValueOrDefault(c.GarcomId, string.Empty),
                    RegrasDeRodada.Consumo(consumo[c.Id]),
                    ultima.TryGetValue(c.Id, out var quando) && quando > c.AbertaEm ? quando : c.AbertaEm,
                    lancados.Sum(i => i.Quantidade),
                    item is null ? null : new UltimoItemLancado(item.ProdutoNome, item.Quantidade, enviadaEm[item.RodadaId]));
            });
    }
}

/// <summary>The discounts on PostgreSQL. Joins the caller's unit of work; never filters on <c>organizacao_id</c> (RLS does). Rows are written once (the app credential has no UPDATE or DELETE).</summary>
public sealed class PostgresDescontosStore : IDescontosStore
{
    public async Task<IReadOnlyList<Desconto>> ListarAsync(Guid organizationId, Guid comandaId, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var rows = await context.Descontos.AsNoTracking().Where(d => d.ComandaId == comandaId).OrderBy(d => d.CriadoEm).ThenBy(d => d.Id).ToListAsync(cancellationToken);
        return rows.Select(d => new Desconto(d.Id, d.ComandaId, d.ItemId, RegrasDeDesconto.Forma(d.Forma), d.Percentual, d.ValorCentavos, d.AplicadoCentavos, d.Motivo, d.CriadoPor, d.CriadoEm, d.PromocaoId)).ToList();
    }

    public async Task InserirAsync(Guid organizationId, Guid unitId, Desconto desconto, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(desconto);
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var forma = RegrasDeDesconto.Palavra(desconto.Forma);
        await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO descontos_comanda (id, organizacao_id, unidade_id, comanda_id, item_id, forma, percentual, valor_centavos, aplicado_centavos, motivo, criado_por, criado_em, promocao_id)
            VALUES ({desconto.Id}, {organizationId}, {unitId}, {desconto.ComandaId}, {desconto.ItemId}, {forma}, {desconto.Percentual}, {desconto.ValorCentavos}, {desconto.AplicadoCentavos}, {desconto.Motivo}, {desconto.CriadoPor}, {desconto.CriadoEm}, {desconto.PromocaoId})
            """,
            cancellationToken);
    }
}

/// <summary>The promotion rules on PostgreSQL. Joins the caller's unit of work; never filters on <c>organizacao_id</c> (RLS does). The products of a rule are written once (the app credential has no UPDATE or DELETE on them).</summary>
public sealed class PostgresPromocoesStore : IPromocoesStore
{
    public async Task<IReadOnlyList<Promocao>> ListarAsync(Guid organizationId, Guid unitId, bool somenteAtivas, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var rows = await context.Promocoes.AsNoTracking()
            .Where(p => (p.UnidadeId == null || p.UnidadeId == unitId) && (!somenteAtivas || p.Ativo))
            .OrderByDescending(p => p.CriadoEm).ThenBy(p => p.Id)
            .ToListAsync(cancellationToken);
        return await ParaPromocoesAsync(context, rows, cancellationToken);
    }

    public async Task<Promocao?> AcharAsync(Guid organizationId, Guid promocaoId, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var row = await context.Promocoes.AsNoTracking().Where(p => p.Id == promocaoId).FirstOrDefaultAsync(cancellationToken);
        return row is null ? null : (await ParaPromocoesAsync(context, [row], cancellationToken))[0];
    }

    public async Task InserirAsync(Guid organizationId, Promocao promocao, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(promocao);
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var tipo = RegrasDePromocao.Palavra(promocao.Tipo);
        var dias = (short)promocao.DiasDaSemana;
        await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO promocoes (id, organizacao_id, unidade_id, nome, tipo, percentual, valor_centavos, ativo, valido_de, valido_ate, dias_semana, hora_inicio, hora_fim, versao, criado_por, criado_em, atualizado_por, atualizado_em)
            VALUES ({promocao.Id}, {organizationId}, {promocao.UnidadeId}, {promocao.Nome}, {tipo}, {promocao.Percentual}, {promocao.ValorCentavos}, {promocao.Ativo}, {promocao.ValidoDe}, {promocao.ValidoAte}, {dias}, {promocao.HoraInicio}, {promocao.HoraFim}, {promocao.Versao}, {promocao.CriadoPor}, {promocao.CriadoEm}, {promocao.AtualizadoPor}, {promocao.AtualizadoEm})
            """,
            cancellationToken);
        foreach (var p in promocao.Produtos)
        {
            await context.Database.ExecuteSqlAsync(
                $"INSERT INTO promocao_produtos (organizacao_id, promocao_id, produto_id, quantidade) VALUES ({organizationId}, {promocao.Id}, {p.ProdutoId}, {p.Quantidade})",
                cancellationToken);
        }
    }

    public async Task<bool> AtualizarAsync(Guid organizationId, Promocao promocao, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(promocao);
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var dias = (short)promocao.DiasDaSemana;
        var anterior = promocao.Versao - 1;
        var linhas = await context.Database.ExecuteSqlAsync(
            $"""
            UPDATE promocoes SET unidade_id = {promocao.UnidadeId}, nome = {promocao.Nome}, percentual = {promocao.Percentual}, valor_centavos = {promocao.ValorCentavos}, ativo = {promocao.Ativo},
              valido_de = {promocao.ValidoDe}, valido_ate = {promocao.ValidoAte}, dias_semana = {dias}, hora_inicio = {promocao.HoraInicio}, hora_fim = {promocao.HoraFim},
              versao = {promocao.Versao}, atualizado_por = {promocao.AtualizadoPor}, atualizado_em = {promocao.AtualizadoEm}
            WHERE id = {promocao.Id} AND versao = {anterior}
            """,
            cancellationToken);
        return linhas == 1;
    }

    private static async Task<IReadOnlyList<Promocao>> ParaPromocoesAsync(MesasDbContext context, IReadOnlyList<PromocaoRow> rows, CancellationToken cancellationToken)
    {
        var ids = rows.Select(r => r.Id).ToList();
        var produtos = (await context.PromocaoProdutos.AsNoTracking().Where(p => ids.Contains(p.PromocaoId)).OrderBy(p => p.ProdutoId).ToListAsync(cancellationToken)).ToLookup(p => p.PromocaoId);
        return rows.Select(r => new Promocao(
            r.Id,
            r.UnidadeId,
            r.Nome,
            Enum.Parse<TipoDePromocao>(r.Tipo, ignoreCase: true),
            r.Percentual,
            r.ValorCentavos,
            r.Ativo,
            r.ValidoDe,
            r.ValidoAte,
            r.DiasSemana,
            r.HoraInicio,
            r.HoraFim,
            r.Versao,
            [.. produtos[r.Id].Select(p => new ProdutoDaPromocao(p.ProdutoId, p.Quantidade))],
            r.CriadoPor,
            r.CriadoEm,
            r.AtualizadoPor,
            r.AtualizadoEm)).ToList();
    }
}

/// <summary>The recorded splits on PostgreSQL. Joins the caller's unit of work; never filters on <c>organizacao_id</c> (RLS does). Rows are written once (the app credential has no UPDATE or DELETE).</summary>
public sealed class PostgresDivisoesStore : IDivisoesStore
{
    public async Task<DivisaoGravada?> AcharAsync(Guid organizationId, Guid divisaoId, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var row = await context.Divisoes.AsNoTracking().Where(d => d.Id == divisaoId).FirstOrDefaultAsync(cancellationToken);
        return row is null ? null : await ParaDivisaoAsync(context, row, cancellationToken);
    }

    public async Task<DivisaoGravada?> UltimaDaComandaAsync(Guid organizationId, Guid comandaId, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var row = await context.Divisoes.AsNoTracking().Where(d => d.ComandaId == comandaId).OrderByDescending(d => d.CriadoEm).ThenByDescending(d => d.Id).FirstOrDefaultAsync(cancellationToken);
        return row is null ? null : await ParaDivisaoAsync(context, row, cancellationToken);
    }

    public async Task<bool> InserirAsync(Guid organizationId, DivisaoGravada divisao, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(divisao);
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var modo = RegrasDeDivisao.Palavra(divisao.Modo);
        var gravadas = await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO divisoes (id, organizacao_id, unidade_id, comanda_id, modo, comanda_versao, assinatura, total_centavos, taxa_servico_centavos, gorjeta_centavos, criado_por, criado_em)
            VALUES ({divisao.Id}, {organizationId}, {divisao.UnidadeId}, {divisao.ComandaId}, {modo}, {divisao.ComandaVersao}, {divisao.Assinatura}, {divisao.TotalCentavos}, {divisao.TaxaServicoCentavos}, {divisao.GorjetaCentavos}, {divisao.CriadoPor}, {divisao.CriadoEm})
            ON CONFLICT (organizacao_id, id) DO NOTHING
            """,
            cancellationToken);
        if (gravadas == 0)
        {
            return false;
        }

        foreach (var p in divisao.Partes)
        {
            var itens = p.ItemIds.ToArray();
            await context.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO divisao_partes (organizacao_id, divisao_id, numero, assento, item_ids, consumo_centavos, taxa_servico_centavos, total_centavos, gorjeta_centavos)
                VALUES ({organizationId}, {divisao.Id}, {p.Numero}, {p.Assento}, {itens}, {p.ConsumoCentavos}, {p.TaxaServicoCentavos}, {p.TotalCentavos}, {p.GorjetaCentavos})
                """,
                cancellationToken);
        }

        return true;
    }

    private static async Task<DivisaoGravada> ParaDivisaoAsync(MesasDbContext context, DivisaoRow d, CancellationToken cancellationToken)
    {
        var partes = await context.DivisaoPartes.AsNoTracking().Where(p => p.DivisaoId == d.Id).OrderBy(p => p.Numero).ToListAsync(cancellationToken);
        RegrasDeDivisao.TentarModo(d.Modo, out var modo);
        return new DivisaoGravada(
            d.Id,
            d.ComandaId,
            d.UnidadeId,
            modo,
            d.ComandaVersao,
            d.Assinatura,
            d.TotalCentavos,
            d.TaxaServicoCentavos,
            d.GorjetaCentavos,
            d.CriadoPor,
            d.CriadoEm,
            partes.Select(p => new ParteDaDivisao(p.Numero, p.Assento, p.ItemIds, p.ConsumoCentavos, p.TaxaServicoCentavos, p.TotalCentavos, p.GorjetaCentavos)).ToList());
    }
}

internal sealed class EventoDoFluxoRow
{
    public Guid Id { get; set; }

    public string Tipo { get; set; } = "";

    public string Payload { get; set; } = "";

    public DateTimeOffset OcorridoEm { get; set; }
}

/// <summary>
/// The comanda stream on PostgreSQL: reads the unit's comanda and payment events straight from <c>outbox_eventos</c> (delivered or not: the stream never depends on the dispatcher) and the current comanda
/// versions. Joins the caller's unit of work; RLS filters the organization, the unit is the session's (it sits in every event payload).
/// </summary>
public sealed class PostgresFluxoDeComandas : IFluxoDeComandasStore
{
    public async Task<IReadOnlyList<EventoBrutoDoFluxo>> LerAsync(Guid organizationId, Guid unitId, DateTimeOffset desde, IReadOnlyCollection<Guid> jaEntregues, int limite, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(jaEntregues);
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var unidade = unitId.ToString();
        var pulados = jaEntregues.ToArray();
        var rows = await context.Database
            .SqlQuery<EventoDoFluxoRow>(
                $"""
                SELECT id AS "Id", tipo AS "Tipo", payload::text AS "Payload", ocorrido_em AS "OcorridoEm"
                FROM outbox_eventos
                WHERE (tipo LIKE 'comanda.%' OR tipo = 'pagamento.registrado') AND payload ->> 'UnidadeId' = {unidade} AND ocorrido_em >= {desde} AND id <> ALL({pulados})
                ORDER BY ocorrido_em, id LIMIT {limite}
                """)
            .ToListAsync(cancellationToken);
        return [.. rows.Select(r => new EventoBrutoDoFluxo(r.Id, r.Tipo, r.Payload, r.OcorridoEm))];
    }

    public async Task<IReadOnlyList<VersaoDeComanda>> VersoesAsync(Guid organizationId, Guid unitId, IReadOnlyCollection<Guid> comandaIds, Guid? garcomId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(comandaIds);
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var ids = comandaIds.ToList();
        var query = context.Comandas.AsNoTracking().Where(c => c.UnidadeId == unitId && ids.Contains(c.Id));
        if (garcomId is { } own)
        {
            query = query.Where(c => c.GarcomId == own);
        }

        return await query.Select(c => new VersaoDeComanda(c.Id, c.Versao)).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<VersaoDeComanda>> VersoesDasAbertasAsync(Guid organizationId, Guid unitId, Guid? garcomId, int limite, CancellationToken cancellationToken)
    {
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        return await PostgresComandasStore.Abertas(context, unitId, garcomId).Take(limite).Select(c => new VersaoDeComanda(c.Id, c.Versao)).ToListAsync(cancellationToken);
    }
}

/// <summary>Comanda events through the outbox, on the unit of work in progress (they commit or roll back with the change that raised them).</summary>
public sealed class OutboxEventosDeComandas(OutboxWriter outbox) : IEventosDeComandas
{
    public Task PublicarAsync(OrganizationContext organization, IDomainEvent evento, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        return outbox.AddAsync(TenantUnitOfWork.Require(organization.OrganizationId), organization, evento, cancellationToken);
    }
}

public static class ComandasServices
{
    /// <summary>Registers the comandas module (tables and comandas). Needs <c>AddTenantData</c>, <c>AddAuditoria</c>, <c>ISettings</c>, <c>IClock</c>, an <see cref="IPermissaoDaComanda"/> and an <see cref="IDiaOperacional"/> (adapted in the host).</summary>
    public static IServiceCollection AddComandas(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton<IMesasStore, PostgresMesasStore>();
        services.AddSingleton<GestaoDeMesas>();
        services.AddSingleton<ImportadorDeMesas>();
        services.AddSingleton<IImportadorDeCadastro>(provider => provider.GetRequiredService<ImportadorDeMesas>());
        services.AddSingleton<GestaoDeAreas>();
        services.AddSingleton<IReservasStore, PostgresReservasStore>();
        services.AddSingleton<GestaoDeReservas>();
        services.AddSingleton<ConsultaDoMapaDeMesas>();
        services.TryAddSingleton<OutboxWriter>();
        services.AddSingleton<IComandasStore, PostgresComandasStore>();
        services.AddSingleton<ILeituraDeComandasDoPeriodo, PostgresLeituraDeComandasDoPeriodo>();
        services.AddSingleton<ILeituraDeVendasDaJanela, PostgresLeituraDeVendasDaJanela>();
        services.AddSingleton<ILeituraParaPreparo, PostgresLeituraParaPreparo>();
        services.AddSingleton<IEventosDeComandas, OutboxEventosDeComandas>();
        services.AddSingleton<GestaoDeComandas>();
        services.AddSingleton<IRodadasStore, PostgresRodadasStore>();
        services.AddSingleton<IConsumosStore, PostgresConsumosStore>();
        services.AddSingleton<IVendasDeFichas, PostgresVendasDeFichas>();
        services.AddSingleton<EstoqueDaComanda>();
        services.AddSingleton<GestaoDeRodadas>();
        services.AddSingleton<GestaoDoRecebimento>();
        services.AddSingleton<GestaoDaTrocaDeMesa>();
        services.AddSingleton<IHistoricoDaComanda, PostgresHistoricoDaComanda>();
        services.AddSingleton<IGarconsDaUnidade, PostgresGarconsDaUnidade>();
        services.AddSingleton<IResumosDasComandas, PostgresResumosDasComandas>();
        services.AddSingleton<GestaoDaEdicaoDaComanda>();
        services.AddSingleton<IDescontosStore, PostgresDescontosStore>();
        services.AddSingleton<GestaoDeDescontos>();
        services.AddSingleton<IPromocoesStore, PostgresPromocoesStore>();
        services.AddSingleton<GestaoDePromocoes>();
        services.AddSingleton<AvaliadorDePromocoes>();
        services.AddSingleton<IDivisoesStore, PostgresDivisoesStore>();
        services.AddSingleton<GestaoDaDivisaoDaConta>();
        services.AddSingleton<GestaoDaTransferenciaDeItens>();
        services.AddSingleton<GestaoDoComprovante>();
        services.AddSingleton<ConsultaDoHistoricoDaComanda>();
        services.AddSingleton<ConsultaDeGarcons>();
        services.AddSingleton<ConsultaDaUltimaVez>();
        services.AddSingleton<IFluxoDeComandasStore, PostgresFluxoDeComandas>();
        services.TryAddSingleton(new FluxoOptions());
        services.AddSingleton<FluxoDeComandas>();
        return services;
    }
}

/// <summary>Which products were sold with a recipe that covers the one given (F4-0253): reads the frozen lines, so the stock module never touches the comanda tables.</summary>
public sealed class PostgresVendasDeFichas : IVendasDeFichas
{
    public async Task<IReadOnlyCollection<Guid>> ProdutosVendidosComAsync(Guid organizationId, IReadOnlyCollection<ReceitaDoProduto> receitas, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(receitas);
        var linhas = receitas.SelectMany(r => r.Consumos.Select(c => (r.ProdutoId, InsumoId: c.Key, Quantidade: c.Value))).ToList();
        var produtos = receitas.Select(r => r.ProdutoId).Distinct().ToArray();
        var (pProduto, pInsumo, pQuantidade) = (linhas.Select(l => l.ProdutoId).ToArray(), linhas.Select(l => l.InsumoId).ToArray(), linhas.Select(l => l.Quantidade).ToArray());
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        return await context.Database
            .SqlQuery<Guid>(
                $"""
                SELECT DISTINCT i.produto_id AS "Value"
                FROM itens_comanda i
                WHERE i.ficha_quantidade IS NOT NULL AND i.estado = 'lancado' AND i.produto_id = ANY({produtos})
                  AND NOT EXISTS (
                    SELECT 1 FROM unnest({pProduto}, {pInsumo}, {pQuantidade}) AS r(produto_id, insumo_id, quantidade)
                    WHERE r.produto_id = i.produto_id
                      AND NOT EXISTS (SELECT 1 FROM item_consumos c WHERE c.item_id = i.id AND c.insumo_id = r.insumo_id AND c.quantidade >= r.quantidade * i.ficha_quantidade))
                """)
            .ToListAsync(cancellationToken);
    }
}

/// <summary>The frozen recipe of each line (F4-0200). Raw SQL on the caller's unit of work; never filters on <c>organizacao_id</c> (RLS does).</summary>
public sealed class PostgresConsumosStore : IConsumosStore
{
    public async Task GravarAsync(Guid organizationId, IReadOnlyList<FichaCongelada> fichas, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(fichas);
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        foreach (var f in fichas)
        {
            _ = await context.Database.ExecuteSqlAsync(
                $"UPDATE itens_comanda SET ficha_quantidade = {f.Quantidade}, custo_centavos = {f.CustoCentavos}, custo_completo = {f.CustoCompleto} WHERE id = {f.ItemId}",
                cancellationToken);
            foreach (var c in f.Consumos)
            {
                _ = await context.Database.ExecuteSqlAsync(
                    $"INSERT INTO item_consumos (organizacao_id, item_id, insumo_id, quantidade, controla_estoque) VALUES ({organizationId}, {f.ItemId}, {c.InsumoId}, {c.Quantidade}, {c.ControlaEstoque})",
                    cancellationToken);
            }
        }
    }

    public async Task<IReadOnlyList<FichaCongelada>> ListarAsync(Guid organizationId, IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        await using var context = new MesasDbContext(TenantUnitOfWork.Require(organizationId));
        var ids = itemIds.ToArray();
        var linhas = await context.Database.SqlQuery<LinhaDeConsumo>(
            $"""
            SELECT i.id AS "ItemId", i.ficha_quantidade AS "FichaQuantidade", i.custo_centavos AS "CustoCentavos", i.custo_completo AS "CustoCompleto",
                   c.insumo_id AS "InsumoId", c.quantidade AS "Quantidade", c.controla_estoque AS "ControlaEstoque"
            FROM itens_comanda i
            LEFT JOIN item_consumos c ON c.item_id = i.id
            WHERE i.id = ANY({ids}) AND i.ficha_quantidade IS NOT NULL
            """).ToListAsync(cancellationToken);
        return [.. linhas
            .GroupBy(l => l.ItemId)
            .Select(g => new FichaCongelada(
                g.Key,
                g.First().FichaQuantidade,
                g.First().CustoCentavos,
                g.First().CustoCompleto,
                [.. g.Where(l => l.InsumoId is not null).Select(l => new ConsumoCongelado(l.InsumoId!.Value, l.Quantidade!.Value, l.ControlaEstoque!.Value))]))];
    }

    private sealed record LinhaDeConsumo(Guid ItemId, int FichaQuantidade, long CustoCentavos, bool CustoCompleto, Guid? InsumoId, decimal? Quantidade, bool? ControlaEstoque);
}
