using System.Data.Common;
using Flow4Tech.Estoque.Application;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Infrastructure.Outbox;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Kernel.Events;
using Microsoft.EntityFrameworkCore;

namespace Flow4Tech.Estoque.Infrastructure;

internal sealed class MovimentoRow
{
    public Guid Id { get; set; }

    public Guid OrganizacaoId { get; set; }

    public Guid UnidadeId { get; set; }

    public Guid InsumoId { get; set; }

    public long Sequencia { get; set; }

    public string Tipo { get; set; } = "";

    public decimal Quantidade { get; set; }

    public long ValorCentavos { get; set; }

    public long? ValorPagoCentavos { get; set; }

    public decimal SaldoQuantidade { get; set; }

    public long SaldoValorCentavos { get; set; }

    public string Motivo { get; set; } = "";

    public string Chave { get; set; } = "";

    public Guid UsuarioId { get; set; }

    public DateTimeOffset CriadoEm { get; set; }

    public Guid? EstornaId { get; set; }

    public string? OrigemTipo { get; set; }

    public Guid? OrigemId { get; set; }

    public static void Mapear(ModelBuilder modelBuilder) => modelBuilder.Entity<MovimentoRow>(e =>
    {
        e.ToTable("estoque_movimentos");
        e.HasKey(x => x.Id);
        e.Property(x => x.Id).HasColumnName("id");
        e.Property(x => x.OrganizacaoId).HasColumnName("organizacao_id");
        e.Property(x => x.UnidadeId).HasColumnName("unidade_id");
        e.Property(x => x.InsumoId).HasColumnName("insumo_id");
        e.Property(x => x.Sequencia).HasColumnName("sequencia");
        e.Property(x => x.Tipo).HasColumnName("tipo");
        e.Property(x => x.Quantidade).HasColumnName("quantidade").HasColumnType("numeric(18,6)");
        e.Property(x => x.ValorCentavos).HasColumnName("valor_centavos");
        e.Property(x => x.ValorPagoCentavos).HasColumnName("valor_pago_centavos");
        e.Property(x => x.SaldoQuantidade).HasColumnName("saldo_quantidade").HasColumnType("numeric(18,6)");
        e.Property(x => x.SaldoValorCentavos).HasColumnName("saldo_valor_centavos");
        e.Property(x => x.Motivo).HasColumnName("motivo");
        e.Property(x => x.Chave).HasColumnName("chave");
        e.Property(x => x.UsuarioId).HasColumnName("usuario_id");
        e.Property(x => x.CriadoEm).HasColumnName("criado_em");
        e.Property(x => x.EstornaId).HasColumnName("estorna_id");
        e.Property(x => x.OrigemTipo).HasColumnName("origem_tipo");
        e.Property(x => x.OrigemId).HasColumnName("origem_id");
    });
}

/// <summary>Movements and balances on PostgreSQL. Joins the caller's unit of work; never filters on <c>organizacao_id</c> (RLS does). Movements are only inserted.</summary>
public sealed class PostgresMovimentoStore : IMovimentoStore
{
    public async Task<IReadOnlySet<Guid>> InsumosMovidosAsync(Guid organizationId, Guid unitId, CancellationToken cancellationToken)
    {
        await using var context = new EstoqueDbContext(TenantUnitOfWork.Require(organizationId));
        return (await context.Movimentos.AsNoTracking().Where(m => m.UnidadeId == unitId).Select(m => m.InsumoId).Distinct().ToListAsync(cancellationToken)).ToHashSet();
    }

    public async Task<IReadOnlyList<Guid>> UnidadesComMovimentoAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        await using var context = new EstoqueDbContext(TenantUnitOfWork.Require(organizationId));
        return await context.Movimentos.AsNoTracking().Select(m => m.UnidadeId).Distinct().ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyDictionary<ChaveDoSaldo, SaldoTravado>> TravarAsync(Guid organizationId, IReadOnlyCollection<ChaveDoSaldo> saldos, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(saldos);
        if (saldos.Count == 0)
        {
            return new Dictionary<ChaveDoSaldo, SaldoTravado>();
        }

        await using var context = new EstoqueDbContext(TenantUnitOfWork.Require(organizationId));
        var unidades = saldos.Select(s => s.UnidadeId).ToArray();
        var insumos = saldos.Select(s => s.InsumoId).ToArray();
        _ = await context.Database.ExecuteSqlAsync(
            $"INSERT INTO estoque_saldos (organizacao_id, unidade_id, insumo_id) SELECT {organizationId}, c.u, c.i FROM unnest({unidades}::uuid[], {insumos}::uuid[]) AS c (u, i) ORDER BY c.u, c.i ON CONFLICT DO NOTHING",
            cancellationToken);
        var rows = await context.Saldos
            .FromSql($"SELECT s.* FROM estoque_saldos s JOIN unnest({unidades}::uuid[], {insumos}::uuid[]) AS c (u, i) ON s.unidade_id = c.u AND s.insumo_id = c.i ORDER BY s.unidade_id, s.insumo_id FOR UPDATE OF s")
            .AsNoTracking()
            .ToListAsync(cancellationToken);
        return rows.ToDictionary(r => new ChaveDoSaldo(r.UnidadeId, r.InsumoId), r => new SaldoTravado(r.Quantidade, r.ValorCentavos, r.Reservado, r.UltimaSequencia));
    }

    public async Task<IReadOnlyDictionary<string, Movimento>> PorChavesAsync(Guid organizationId, IReadOnlyCollection<string> chaves, CancellationToken cancellationToken)
    {
        await using var context = new EstoqueDbContext(TenantUnitOfWork.Require(organizationId));
        var procuradas = chaves.ToArray();
        var rows = await context.Movimentos.AsNoTracking().Where(m => procuradas.Contains(m.Chave)).ToListAsync(cancellationToken);
        return (await MapearAsync(context, rows, cancellationToken)).ToDictionary(m => m.Chave);
    }

    public async Task ReservarAsync(Guid organizationId, ChaveDoSaldo saldo, decimal quantidade, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(saldo);
        await using var context = new EstoqueDbContext(TenantUnitOfWork.Require(organizationId));
        _ = await context.Database.ExecuteSqlAsync(
            $"UPDATE estoque_saldos SET reservado = reservado + {quantidade} WHERE unidade_id = {saldo.UnidadeId} AND insumo_id = {saldo.InsumoId}",
            cancellationToken);
    }

    public async Task<Movimento?> AcharAsync(Guid organizationId, Guid id, CancellationToken cancellationToken)
    {
        await using var context = new EstoqueDbContext(TenantUnitOfWork.Require(organizationId));
        var rows = await context.Movimentos.AsNoTracking().Where(m => m.Id == id).ToListAsync(cancellationToken);
        return (await MapearAsync(context, rows, cancellationToken)).SingleOrDefault();
    }

    public async Task<IReadOnlyList<Movimento>> ExtratoAsync(Guid organizationId, ChaveDoSaldo saldo, long? antesDaSequencia, int limite, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(saldo);
        await using var context = new EstoqueDbContext(TenantUnitOfWork.Require(organizationId));
        var antes = antesDaSequencia ?? long.MaxValue;
        var rows = await context.Movimentos.AsNoTracking()
            .Where(m => m.UnidadeId == saldo.UnidadeId && m.InsumoId == saldo.InsumoId && m.Sequencia < antes)
            .OrderByDescending(m => m.Sequencia)
            .Take(limite)
            .ToListAsync(cancellationToken);
        return await MapearAsync(context, rows, cancellationToken);
    }

    public async Task GravarAsync(Guid organizationId, IReadOnlyList<Movimento> movimentos, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(movimentos);
        if (movimentos.Count == 0)
        {
            return;
        }

        await using var context = new EstoqueDbContext(TenantUnitOfWork.Require(organizationId));
        context.Movimentos.AddRange(movimentos.Select(movimento => new MovimentoRow
        {
            Id = movimento.Id,
            OrganizacaoId = organizationId,
            UnidadeId = movimento.UnidadeId,
            InsumoId = movimento.InsumoId,
            Sequencia = movimento.Sequencia,
            Tipo = movimento.Tipo,
            Quantidade = movimento.Quantidade,
            ValorCentavos = movimento.ValorCentavos,
            ValorPagoCentavos = movimento.ValorPagoCentavos,
            SaldoQuantidade = movimento.SaldoQuantidade,
            SaldoValorCentavos = movimento.SaldoValorCentavos,
            Motivo = movimento.Motivo,
            Chave = movimento.Chave,
            UsuarioId = movimento.UsuarioId,
            CriadoEm = movimento.CriadoEm,
            EstornaId = movimento.EstornaId,
            OrigemTipo = movimento.Origem?.Tipo,
            OrigemId = movimento.Origem?.Id,
        }));
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is DbException { SqlState: "23505" })
        {
            // The balances are locked, so only the key can have been taken meanwhile: by a movement of another item.
            throw new MovimentoRecusadoException(RecusaDoMovimento.ChaveReutilizada, ex);
        }

        // Each balance moves by what its movements say, never by an absolute write, so a balance someone tampered with stays visibly different from the sum.
        var somas = movimentos
            .GroupBy(m => (m.UnidadeId, m.InsumoId))
            .Select(g => (g.Key.UnidadeId, g.Key.InsumoId, Quantidade: g.Sum(m => m.Quantidade), Valor: g.Sum(m => m.ValorCentavos), Sequencia: g.Max(m => m.Sequencia)))
            .ToList();
        var unidades = somas.Select(s => s.UnidadeId).ToArray();
        var insumos = somas.Select(s => s.InsumoId).ToArray();
        var quantidades = somas.Select(s => s.Quantidade).ToArray();
        var valores = somas.Select(s => s.Valor).ToArray();
        var sequencias = somas.Select(s => s.Sequencia).ToArray();
        _ = await context.Database.ExecuteSqlAsync(
            $"""
            UPDATE estoque_saldos s SET quantidade = s.quantidade + m.quantidade, valor_centavos = s.valor_centavos + m.valor, ultima_sequencia = m.sequencia
            FROM unnest({unidades}::uuid[], {insumos}::uuid[], {quantidades}::numeric[], {valores}::bigint[], {sequencias}::bigint[]) AS m (unidade, insumo, quantidade, valor, sequencia)
            WHERE s.unidade_id = m.unidade AND s.insumo_id = m.insumo
            """,
            cancellationToken);
    }

    private static async Task<List<Movimento>> MapearAsync(EstoqueDbContext context, List<MovimentoRow> rows, CancellationToken cancellationToken)
    {
        var ids = rows.Select(r => (Guid?)r.Id).ToList();
        var estornos = await context.Movimentos.AsNoTracking()
            .Where(m => ids.Contains(m.EstornaId))
            .ToDictionaryAsync(m => m.EstornaId!.Value, m => m.Id, cancellationToken);
        return [.. rows.Select(r => new Movimento(
            r.Id,
            r.UnidadeId,
            r.InsumoId,
            r.Sequencia,
            r.Tipo,
            r.Quantidade,
            r.ValorCentavos,
            r.ValorPagoCentavos,
            r.SaldoQuantidade,
            r.SaldoValorCentavos,
            r.Motivo,
            r.Chave,
            r.UsuarioId,
            r.CriadoEm,
            r.EstornaId,
            r.OrigemTipo is { } tipo && r.OrigemId is { } origem ? new OrigemDoMovimento(tipo, origem) : null,
            estornos.TryGetValue(r.Id, out var por) ? por : null))];
    }
}

public sealed class OutboxEventosDoEstoque(OutboxWriter outbox) : IEventosDoEstoque
{
    public Task PublicarAsync(OrganizationContext organization, IDomainEvent evento, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        return outbox.AddAsync(TenantUnitOfWork.Require(organization.OrganizationId), organization, evento, cancellationToken);
    }

    public Task PublicarVariosAsync(OrganizationContext organization, IReadOnlyList<IDomainEvent> eventos, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        return outbox.AddManyAsync(TenantUnitOfWork.Require(organization.OrganizationId), organization, eventos, cancellationToken);
    }
}

/// <summary>
/// The automatic check (story 12): after a movement, compares the balance of that unit and item with the sum of its movements. A difference marks the balance, writes one Error line in the technical
/// log and raises <see cref="SaldoDivergente"/>, once until it verifies again. It repairs nothing. Running it twice changes nothing, so it needs no inbox.
/// </summary>
public sealed class ConferenciaDeSaldo(OutboxWriter outbox, ITechnicalLog log, IClock clock) : IOutboxConsumer
{
    public string Name => "estoque.conferencia-de-saldo";

    public string EventType => EstoqueMovimentado.Type;

    public async Task HandleAsync(OutboxMessage message, TenantTransaction transaction, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var evento = System.Text.Json.JsonSerializer.Deserialize<EstoqueMovimentado>(message.Payload)!;
        await using var context = new EstoqueDbContext(transaction);

        // Lock first: movements hold this row while they write, so the sum read next matches it.
        var saldo = (await context.Saldos
            .FromSql($"SELECT * FROM estoque_saldos WHERE unidade_id = {evento.UnidadeId} AND insumo_id = {evento.InsumoId} FOR UPDATE")
            .AsNoTracking()
            .ToListAsync(cancellationToken)).SingleOrDefault();
        if (saldo is null)
        {
            return;
        }

        var doItem = context.Movimentos.Where(m => m.UnidadeId == evento.UnidadeId && m.InsumoId == evento.InsumoId);
        var quantidade = await doItem.SumAsync(m => m.Quantidade, cancellationToken);
        var valor = await doItem.SumAsync(m => m.ValorCentavos, cancellationToken);
        var diverge = quantidade != saldo.Quantidade || valor != saldo.ValorCentavos;
        if (diverge == (saldo.DivergenteEm is not null))
        {
            return;
        }

        DateTimeOffset? desde = diverge ? clock.UtcNow : null;
        _ = await context.Database.ExecuteSqlAsync(
            $"UPDATE estoque_saldos SET divergente_em = {desde} WHERE unidade_id = {evento.UnidadeId} AND insumo_id = {evento.InsumoId}",
            cancellationToken);
        if (diverge)
        {
            log.Write(
                LogSeverity.Error,
                "estoque.saldo-divergente",
                new Dictionary<string, object?>(StringComparer.Ordinal) { ["OrganizacaoId"] = message.Organization.OrganizationId, ["UnidadeId"] = evento.UnidadeId, ["InsumoId"] = evento.InsumoId });
            await outbox.AddAsync(transaction, message.Organization, new SaldoDivergente(EntityId.New().Value, evento.UnidadeId, evento.InsumoId), cancellationToken);
        }
    }
}
