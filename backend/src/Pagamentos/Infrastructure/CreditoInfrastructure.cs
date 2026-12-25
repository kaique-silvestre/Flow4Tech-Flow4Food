using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Pagamentos.Application;
using Flow4Tech.Pagamentos.Domain;
using Microsoft.EntityFrameworkCore;

namespace Flow4Tech.Pagamentos.Infrastructure;

internal sealed class ContaDeFiadoRow
{
    public Guid OrganizacaoId { get; set; }

    public Guid ClienteId { get; set; }

    public long LimiteCentavos { get; set; }

    public long DividaCentavos { get; set; }

    public int? PrazoDias { get; set; }
}

internal sealed class LancamentoDeFiadoRow
{
    public Guid Id { get; set; }

    public Guid OrganizacaoId { get; set; }

    public Guid UnidadeId { get; set; }

    public Guid ClienteId { get; set; }

    public string Tipo { get; set; } = "";

    public long ValorCentavos { get; set; }

    public long DividaAposCentavos { get; set; }

    public Guid? ComandaId { get; set; }

    public Guid? PagamentoId { get; set; }

    public Guid? EstornoId { get; set; }

    public Guid? TurnoId { get; set; }

    public Guid? MetodoId { get; set; }

    public string? MetodoNome { get; set; }

    public Guid OperadorId { get; set; }

    public DateTimeOffset RegistradoEm { get; set; }

    public DateOnly? VencimentoEm { get; set; }
}

internal sealed class VoucherRow
{
    public Guid Id { get; set; }

    public Guid OrganizacaoId { get; set; }

    public Guid UnidadeId { get; set; }

    public Guid ClienteId { get; set; }

    public long EmitidoCentavos { get; set; }

    public long SaldoCentavos { get; set; }

    public DateOnly? Validade { get; set; }

    public string Motivo { get; set; } = "";

    public Guid EmitidoPor { get; set; }

    public DateTimeOffset EmitidoEm { get; set; }
}

internal sealed class LancamentoDeVoucherRow
{
    public Guid Id { get; set; }

    public Guid OrganizacaoId { get; set; }

    public Guid UnidadeId { get; set; }

    public Guid VoucherId { get; set; }

    public string Tipo { get; set; } = "";

    public long ValorCentavos { get; set; }

    public long SaldoAposCentavos { get; set; }

    public Guid? ComandaId { get; set; }

    public Guid? PagamentoId { get; set; }

    public Guid? EstornoId { get; set; }

    public Guid OperadorId { get; set; }

    public DateTimeOffset RegistradoEm { get; set; }
}

/// <summary>EF mapping of the customer balances (schema owned by <c>0060_fiado_e_vouchers.sql</c>). One instance per unit of work, from a tenant transaction.</summary>
internal sealed class CreditoDbContext(TenantTransaction transaction) : TenantDbContext(transaction)
{
    public DbSet<ContaDeFiadoRow> Contas => Set<ContaDeFiadoRow>();

    public DbSet<LancamentoDeFiadoRow> Lancamentos => Set<LancamentoDeFiadoRow>();

    public DbSet<VoucherRow> Vouchers => Set<VoucherRow>();

    public DbSet<LancamentoDeVoucherRow> LancamentosDeVoucher => Set<LancamentoDeVoucherRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.Entity<VoucherRow>(e =>
        {
            e.ToTable("vouchers");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.OrganizacaoId).HasColumnName("organizacao_id");
            e.Property(x => x.UnidadeId).HasColumnName("unidade_id");
            e.Property(x => x.ClienteId).HasColumnName("cliente_id");
            e.Property(x => x.EmitidoCentavos).HasColumnName("emitido_centavos");
            e.Property(x => x.SaldoCentavos).HasColumnName("saldo_centavos");
            e.Property(x => x.Validade).HasColumnName("validade");
            e.Property(x => x.Motivo).HasColumnName("motivo");
            e.Property(x => x.EmitidoPor).HasColumnName("emitido_por");
            e.Property(x => x.EmitidoEm).HasColumnName("emitido_em");
        });
        modelBuilder.Entity<LancamentoDeVoucherRow>(e =>
        {
            e.ToTable("lancamentos_voucher");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.OrganizacaoId).HasColumnName("organizacao_id");
            e.Property(x => x.UnidadeId).HasColumnName("unidade_id");
            e.Property(x => x.VoucherId).HasColumnName("voucher_id");
            e.Property(x => x.Tipo).HasColumnName("tipo");
            e.Property(x => x.ValorCentavos).HasColumnName("valor_centavos");
            e.Property(x => x.SaldoAposCentavos).HasColumnName("saldo_apos_centavos");
            e.Property(x => x.ComandaId).HasColumnName("comanda_id");
            e.Property(x => x.PagamentoId).HasColumnName("pagamento_id");
            e.Property(x => x.EstornoId).HasColumnName("estorno_id");
            e.Property(x => x.OperadorId).HasColumnName("operador_id");
            e.Property(x => x.RegistradoEm).HasColumnName("registrado_em");
        });
        modelBuilder.Entity<ContaDeFiadoRow>(e =>
        {
            e.ToTable("contas_fiado");
            e.HasKey(x => new { x.OrganizacaoId, x.ClienteId });
            e.Property(x => x.OrganizacaoId).HasColumnName("organizacao_id");
            e.Property(x => x.ClienteId).HasColumnName("cliente_id");
            e.Property(x => x.LimiteCentavos).HasColumnName("limite_centavos");
            e.Property(x => x.DividaCentavos).HasColumnName("divida_centavos");
            e.Property(x => x.PrazoDias).HasColumnName("prazo_dias");
        });
        modelBuilder.Entity<LancamentoDeFiadoRow>(e =>
        {
            e.ToTable("lancamentos_fiado");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.OrganizacaoId).HasColumnName("organizacao_id");
            e.Property(x => x.UnidadeId).HasColumnName("unidade_id");
            e.Property(x => x.ClienteId).HasColumnName("cliente_id");
            e.Property(x => x.Tipo).HasColumnName("tipo");
            e.Property(x => x.ValorCentavos).HasColumnName("valor_centavos");
            e.Property(x => x.DividaAposCentavos).HasColumnName("divida_apos_centavos");
            e.Property(x => x.ComandaId).HasColumnName("comanda_id");
            e.Property(x => x.PagamentoId).HasColumnName("pagamento_id");
            e.Property(x => x.EstornoId).HasColumnName("estorno_id");
            e.Property(x => x.TurnoId).HasColumnName("turno_id");
            e.Property(x => x.MetodoId).HasColumnName("metodo_id");
            e.Property(x => x.MetodoNome).HasColumnName("metodo_nome");
            e.Property(x => x.OperadorId).HasColumnName("operador_id");
            e.Property(x => x.RegistradoEm).HasColumnName("registrado_em");
            e.Property(x => x.VencimentoEm).HasColumnName("vencimento_em");
        });
    }
}

/// <summary>
/// The customer balances on PostgreSQL. Joins the caller's unit of work; RLS filters by organization. A balance that is going to change is read only through its row lock (<c>FOR UPDATE</c>) in a statement
/// of its own: under READ COMMITTED it returns what whoever was waited for committed. The histories are insert-only: the application credential has no UPDATE or DELETE on them.
/// </summary>
public sealed class PostgresCreditoStore : ICreditoStore
{
    public async Task<ContaDeFiado?> AcharContaAsync(Guid organizationId, Guid clienteId, CancellationToken cancellationToken)
    {
        await using var context = new CreditoDbContext(TenantUnitOfWork.Require(organizationId));
        var row = await context.Contas.AsNoTracking().Where(c => c.ClienteId == clienteId).FirstOrDefaultAsync(cancellationToken);
        return row is null ? null : Para(row);
    }

    public async Task CriarContaSeFaltarAsync(Guid organizationId, Guid clienteId, CancellationToken cancellationToken)
    {
        await using var context = new CreditoDbContext(TenantUnitOfWork.Require(organizationId));
        _ = await context.Database.ExecuteSqlAsync(
            $"INSERT INTO contas_fiado (organizacao_id, cliente_id, limite_centavos, divida_centavos) VALUES ({organizationId}, {clienteId}, 0, 0) ON CONFLICT DO NOTHING",
            cancellationToken);
    }

    public async Task<ContaDeFiado?> TravarContaAsync(Guid organizationId, Guid clienteId, CancellationToken cancellationToken)
    {
        await using var context = new CreditoDbContext(TenantUnitOfWork.Require(organizationId));
        var rows = await context.Contas.FromSql($"SELECT * FROM contas_fiado WHERE cliente_id = {clienteId} FOR UPDATE").AsNoTracking().ToListAsync(cancellationToken);
        return rows.Count == 0 ? null : Para(rows[0]);
    }

    public async Task SalvarContaAsync(Guid organizationId, ContaDeFiado conta, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(conta);
        await using var context = new CreditoDbContext(TenantUnitOfWork.Require(organizationId));
        var rows = await context.Database.ExecuteSqlAsync(
            $"UPDATE contas_fiado SET limite_centavos = {conta.LimiteCentavos}, divida_centavos = {conta.DividaCentavos}, prazo_dias = {conta.PrazoDias} WHERE cliente_id = {conta.ClienteId}",
            cancellationToken);
        if (rows != 1)
        {
            throw new InvalidOperationException("A conta de fiado nao existe.");
        }
    }

    public async Task<bool> InserirLancamentoAsync(Guid organizationId, LancamentoDeFiado lancamento, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(lancamento);
        await using var context = new CreditoDbContext(TenantUnitOfWork.Require(organizationId));
        var l = lancamento;
        var rows = await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO lancamentos_fiado (id, organizacao_id, unidade_id, cliente_id, tipo, valor_centavos, divida_apos_centavos, comanda_id, pagamento_id, estorno_id, turno_id, metodo_id, metodo_nome, operador_id, registrado_em, vencimento_em)
            VALUES ({l.Id}, {organizationId}, {l.UnidadeId}, {l.ClienteId}, {l.Tipo}, {l.ValorCentavos}, {l.DividaAposCentavos}, {l.ComandaId}, {l.PagamentoId}, {l.EstornoId}, {l.TurnoId}, {l.MetodoId}, {l.MetodoNome}, {l.OperadorId}, {l.RegistradoEm}, {l.VencimentoEm})
            ON CONFLICT (organizacao_id, id) DO NOTHING
            """,
            cancellationToken);
        return rows == 1;
    }

    public async Task<LancamentoDeFiado?> AcharLancamentoAsync(Guid organizationId, Guid lancamentoId, CancellationToken cancellationToken)
    {
        await using var context = new CreditoDbContext(TenantUnitOfWork.Require(organizationId));
        var row = await context.Lancamentos.AsNoTracking().Where(l => l.Id == lancamentoId).FirstOrDefaultAsync(cancellationToken);
        return row is null ? null : Para(row);
    }

    public async Task<IReadOnlyList<LancamentoDeFiado>> ListarHistoricoAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        await using var context = new CreditoDbContext(TenantUnitOfWork.Require(organizationId));
        var rows = await context.Lancamentos.AsNoTracking().OrderBy(l => l.RegistradoEm).ThenBy(l => l.Id).ToListAsync(cancellationToken);
        return [.. rows.Select(Para)];
    }

    public async Task<IReadOnlyDictionary<Guid, int>> ListarPrazosAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        await using var context = new CreditoDbContext(TenantUnitOfWork.Require(organizationId));
        var rows = await context.Contas.AsNoTracking().Where(c => c.PrazoDias != null).ToListAsync(cancellationToken);
        return rows.ToDictionary(c => c.ClienteId, c => c.PrazoDias!.Value);
    }

    public async Task<IReadOnlyList<ContaDeFiado>> ListarContasEmUsoAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        await using var context = new CreditoDbContext(TenantUnitOfWork.Require(organizationId));
        var rows = await context.Contas.AsNoTracking().Where(c => c.LimiteCentavos > 0 || c.DividaCentavos > 0).ToListAsync(cancellationToken);
        return [.. rows.Select(Para)];
    }

    public async Task<IReadOnlyList<LancamentoDeFiado>> ListarLancamentosAsync(Guid organizationId, Guid clienteId, int limite, CancellationToken cancellationToken)
    {
        await using var context = new CreditoDbContext(TenantUnitOfWork.Require(organizationId));
        var rows = await context.Lancamentos.AsNoTracking().Where(l => l.ClienteId == clienteId).OrderByDescending(l => l.RegistradoEm).ThenByDescending(l => l.Id).Take(limite).ToListAsync(cancellationToken);
        return [.. rows.Select(Para)];
    }

    public async Task<Voucher?> AcharVoucherAsync(Guid organizationId, Guid voucherId, CancellationToken cancellationToken)
    {
        await using var context = new CreditoDbContext(TenantUnitOfWork.Require(organizationId));
        var row = await context.Vouchers.AsNoTracking().Where(v => v.Id == voucherId).FirstOrDefaultAsync(cancellationToken);
        return row is null ? null : Para(row);
    }

    public async Task<Voucher?> TravarVoucherAsync(Guid organizationId, Guid voucherId, CancellationToken cancellationToken)
    {
        await using var context = new CreditoDbContext(TenantUnitOfWork.Require(organizationId));
        var rows = await context.Vouchers.FromSql($"SELECT * FROM vouchers WHERE id = {voucherId} FOR UPDATE").AsNoTracking().ToListAsync(cancellationToken);
        return rows.Count == 0 ? null : Para(rows[0]);
    }

    public async Task<bool> TentarInserirVoucherAsync(Guid organizationId, Voucher voucher, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(voucher);
        await using var context = new CreditoDbContext(TenantUnitOfWork.Require(organizationId));
        var v = voucher;
        var rows = await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO vouchers (id, organizacao_id, unidade_id, cliente_id, emitido_centavos, saldo_centavos, validade, motivo, emitido_por, emitido_em)
            VALUES ({v.Id}, {organizationId}, {v.UnidadeId}, {v.ClienteId}, {v.EmitidoCentavos}, {v.SaldoCentavos}, {v.Validade}, {v.Motivo}, {v.EmitidoPor}, {v.EmitidoEm})
            ON CONFLICT (organizacao_id, id) DO NOTHING
            """,
            cancellationToken);
        return rows == 1;
    }

    public async Task SalvarSaldoDoVoucherAsync(Guid organizationId, Voucher voucher, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(voucher);
        await using var context = new CreditoDbContext(TenantUnitOfWork.Require(organizationId));
        var rows = await context.Database.ExecuteSqlAsync($"UPDATE vouchers SET saldo_centavos = {voucher.SaldoCentavos} WHERE id = {voucher.Id}", cancellationToken);
        if (rows != 1)
        {
            throw new InvalidOperationException("O voucher nao existe.");
        }
    }

    public async Task<IReadOnlyList<Voucher>> ListarVouchersAsync(Guid organizationId, Guid clienteId, CancellationToken cancellationToken)
    {
        await using var context = new CreditoDbContext(TenantUnitOfWork.Require(organizationId));
        var rows = await context.Vouchers.AsNoTracking().Where(v => v.ClienteId == clienteId).OrderBy(v => v.EmitidoEm).ThenBy(v => v.Id).ToListAsync(cancellationToken);
        return [.. rows.Select(Para)];
    }

    public async Task InserirLancamentoDeVoucherAsync(Guid organizationId, LancamentoDeVoucher lancamento, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(lancamento);
        await using var context = new CreditoDbContext(TenantUnitOfWork.Require(organizationId));
        var l = lancamento;
        _ = await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO lancamentos_voucher (id, organizacao_id, unidade_id, voucher_id, tipo, valor_centavos, saldo_apos_centavos, comanda_id, pagamento_id, estorno_id, operador_id, registrado_em)
            VALUES ({l.Id}, {organizationId}, {l.UnidadeId}, {l.VoucherId}, {l.Tipo}, {l.ValorCentavos}, {l.SaldoAposCentavos}, {l.ComandaId}, {l.PagamentoId}, {l.EstornoId}, {l.OperadorId}, {l.RegistradoEm})
            """,
            cancellationToken);
    }

    public async Task<LancamentoDeFiado?> AcharVendaDoPagamentoAsync(Guid organizationId, Guid pagamentoId, CancellationToken cancellationToken)
    {
        await using var context = new CreditoDbContext(TenantUnitOfWork.Require(organizationId));
        var row = await context.Lancamentos.AsNoTracking().Where(l => l.PagamentoId == pagamentoId && l.Tipo == LancamentoDeFiado.Venda).FirstOrDefaultAsync(cancellationToken);
        return row is null ? null : Para(row);
    }

    public async Task<IReadOnlyList<LancamentoDeFiado>> ListarVendasDaComandaAsync(Guid organizationId, Guid comandaId, CancellationToken cancellationToken)
    {
        await using var context = new CreditoDbContext(TenantUnitOfWork.Require(organizationId));
        var rows = await context.Lancamentos.AsNoTracking().Where(l => l.ComandaId == comandaId && l.Tipo == LancamentoDeFiado.Venda).OrderBy(l => l.RegistradoEm).ThenBy(l => l.Id).ToListAsync(cancellationToken);
        return [.. rows.Select(Para)];
    }

    public async Task<LancamentoDeVoucher?> AcharUsoDoPagamentoAsync(Guid organizationId, Guid pagamentoId, CancellationToken cancellationToken)
    {
        await using var context = new CreditoDbContext(TenantUnitOfWork.Require(organizationId));
        var l = await context.LancamentosDeVoucher.AsNoTracking().Where(x => x.PagamentoId == pagamentoId && x.Tipo == LancamentoDeVoucher.Uso).FirstOrDefaultAsync(cancellationToken);
        return l is null ? null : new LancamentoDeVoucher(l.Id, l.UnidadeId, l.VoucherId, l.Tipo, l.ValorCentavos, l.SaldoAposCentavos, l.ComandaId, l.PagamentoId, l.EstornoId, l.OperadorId, l.RegistradoEm);
    }

    private static Voucher Para(VoucherRow v) => new(v.Id, v.UnidadeId, v.ClienteId, v.EmitidoCentavos, v.SaldoCentavos, v.Validade, v.Motivo, v.EmitidoPor, v.EmitidoEm);

    private static ContaDeFiado Para(ContaDeFiadoRow r) => new(r.ClienteId, r.LimiteCentavos, r.DividaCentavos, r.PrazoDias);

    private static LancamentoDeFiado Para(LancamentoDeFiadoRow l) =>
        new(l.Id, l.UnidadeId, l.ClienteId, l.Tipo, l.ValorCentavos, l.DividaAposCentavos, l.ComandaId, l.PagamentoId, l.EstornoId, l.TurnoId, l.MetodoId, l.MetodoNome, l.OperadorId, l.RegistradoEm, l.VencimentoEm);
}
