using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Flow4Tech.Estoque.Application;
using Flow4Tech.Estoque.Domain;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Infrastructure.Outbox;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Kernel.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;

namespace Flow4Tech.Estoque.Infrastructure;

internal sealed class RegraDeAlertaRow
{
    public Guid OrganizacaoId { get; set; }

    public Guid UnidadeId { get; set; }

    public Guid InsumoId { get; set; }

    public int Versao { get; set; }

    public string Tipo { get; set; } = "";

    public decimal? Valor { get; set; }

    public decimal? Ideal { get; set; }

    public Guid UsuarioId { get; set; }

    public DateTimeOffset CriadoEm { get; set; }
}

internal sealed class AlertaRow
{
    public Guid OrganizacaoId { get; set; }

    public Guid UnidadeId { get; set; }

    public Guid InsumoId { get; set; }

    public bool Silenciado { get; set; }

    public DateTimeOffset? AbaixoDesde { get; set; }

    public decimal Disponivel { get; set; }

    public decimal Limite { get; set; }

    public static void Mapear(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<RegraDeAlertaRow>(e =>
        {
            e.ToTable("estoque_alerta_regras");
            e.HasKey(x => new { x.OrganizacaoId, x.UnidadeId, x.InsumoId, x.Versao });
            e.Property(x => x.OrganizacaoId).HasColumnName("organizacao_id");
            e.Property(x => x.UnidadeId).HasColumnName("unidade_id");
            e.Property(x => x.InsumoId).HasColumnName("insumo_id");
            e.Property(x => x.Versao).HasColumnName("versao");
            e.Property(x => x.Tipo).HasColumnName("tipo");
            e.Property(x => x.Valor).HasColumnName("valor").HasColumnType("numeric(18,6)");
            e.Property(x => x.Ideal).HasColumnName("ideal").HasColumnType("numeric(18,6)");
            e.Property(x => x.UsuarioId).HasColumnName("usuario_id");
            e.Property(x => x.CriadoEm).HasColumnName("criado_em");
        });
        modelBuilder.Entity<AlertaRow>(e =>
        {
            e.ToTable("estoque_alertas");
            e.HasKey(x => new { x.OrganizacaoId, x.UnidadeId, x.InsumoId });
            e.Property(x => x.OrganizacaoId).HasColumnName("organizacao_id");
            e.Property(x => x.UnidadeId).HasColumnName("unidade_id");
            e.Property(x => x.InsumoId).HasColumnName("insumo_id");
            e.Property(x => x.Silenciado).HasColumnName("silenciado");
            e.Property(x => x.AbaixoDesde).HasColumnName("abaixo_desde");
            e.Property(x => x.Disponivel).HasColumnName("disponivel").HasColumnType("numeric(18,6)");
            e.Property(x => x.Limite).HasColumnName("limite").HasColumnType("numeric(18,6)");
        });
    }
}

/// <summary>
/// The one evaluation of a warning, shared by the movement and reservation consumers, the rule change and the reconciliation. It reads the stock as it is now and records only the transition, so running it
/// again, late or out of order changes nothing. The warning row is locked first, which serializes the callers.
/// </summary>
public sealed class AvaliacaoDeAlertas(ISettings settings, OutboxWriter outbox, IClock clock)
{
    public async Task AvaliarAsync(TenantTransaction transaction, OrganizationContext organization, ChaveDoSaldo chave, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        ArgumentNullException.ThrowIfNull(organization);
        ArgumentNullException.ThrowIfNull(chave);
        var org = organization.OrganizationId;
        var (unidade, insumo) = (chave.UnidadeId, chave.InsumoId);
        await using var context = new EstoqueDbContext(transaction);
        var regra = await context.RegrasDeAlerta.AsNoTracking()
            .Where(r => r.UnidadeId == unidade && r.InsumoId == insumo)
            .OrderByDescending(r => r.Versao)
            .FirstOrDefaultAsync(cancellationToken);
        if (regra is null)
        {
            return;
        }

        _ = await context.Database.ExecuteSqlAsync(
            $"INSERT INTO estoque_alertas (organizacao_id, unidade_id, insumo_id) VALUES ({org}, {unidade}, {insumo}) ON CONFLICT DO NOTHING",
            cancellationToken);
        var alerta = (await context.Alertas
            .FromSql($"SELECT * FROM estoque_alertas WHERE unidade_id = {unidade} AND insumo_id = {insumo} FOR UPDATE")
            .AsNoTracking()
            .ToListAsync(cancellationToken)).Single();

        var geral = (int)(await settings.ResolveAsync(AlertaSettings.PercentualGeral, org, unidade, clock.UtcNow, cancellationToken)).AsInteger();
        var limite = RegrasDeAlerta.Limite(new RegraDeAlerta(regra.Tipo, regra.Valor, regra.Ideal), geral);
        var saldo = await context.Saldos.AsNoTracking().FirstOrDefaultAsync(s => s.UnidadeId == unidade && s.InsumoId == insumo, cancellationToken);
        var disponivel = saldo is null ? 0 : saldo.Quantidade - saldo.Reservado;
        var controlado = await context.Insumos.AsNoTracking().AnyAsync(i => i.Id == insumo && i.Ativo && i.ControlaEstoque, cancellationToken);

        var abaixo = controlado && disponivel <= limite;
        var desde = abaixo ? alerta.AbaixoDesde ?? clock.UtcNow : (DateTimeOffset?)null;
        var teto = limite ?? 0;
        _ = await context.Database.ExecuteSqlAsync(
            $"UPDATE estoque_alertas SET abaixo_desde = {desde}, disponivel = {disponivel}, limite = {teto} WHERE unidade_id = {unidade} AND insumo_id = {insumo}",
            cancellationToken);
        if (abaixo && alerta.AbaixoDesde is null)
        {
            await outbox.AddAsync(transaction, organization, new EstoqueAbaixoDoMinimo(EntityId.New().Value, unidade, insumo), cancellationToken);
        }
    }
}

/// <summary>The warnings on PostgreSQL. Joins the caller's unit of work; never filters on <c>organizacao_id</c> (RLS does). Rules are only inserted.</summary>
public sealed class PostgresAlertaStore(AvaliacaoDeAlertas avaliacao) : IAlertaStore
{
    public async Task<IReadOnlyList<VersaoDaRegra>> HistoricoAsync(Guid organizationId, ChaveDoSaldo chave, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(chave);
        await using var context = new EstoqueDbContext(TenantUnitOfWork.Require(organizationId));
        var rows = await context.RegrasDeAlerta.AsNoTracking()
            .Where(r => r.UnidadeId == chave.UnidadeId && r.InsumoId == chave.InsumoId)
            .OrderByDescending(r => r.Versao)
            .ToListAsync(cancellationToken);
        return [.. rows.Select(r => new VersaoDaRegra(r.Versao, new RegraDeAlerta(r.Tipo, r.Valor, r.Ideal), r.UsuarioId, r.CriadoEm))];
    }

    public async Task<bool> SilenciadoAsync(Guid organizationId, ChaveDoSaldo chave, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(chave);
        await using var context = new EstoqueDbContext(TenantUnitOfWork.Require(organizationId));
        return await context.Alertas.AsNoTracking().AnyAsync(a => a.UnidadeId == chave.UnidadeId && a.InsumoId == chave.InsumoId && a.Silenciado, cancellationToken);
    }

    public async Task<bool> GravarRegraAsync(Guid organizationId, ChaveDoSaldo chave, VersaoDaRegra versao, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(chave);
        ArgumentNullException.ThrowIfNull(versao);
        await using var context = new EstoqueDbContext(TenantUnitOfWork.Require(organizationId));
        var (regra, numero) = (versao.Regra, versao.Versao);
        return await context.Database.ExecuteSqlAsync(
            $"INSERT INTO estoque_alerta_regras (organizacao_id, unidade_id, insumo_id, versao, tipo, valor, ideal, usuario_id, criado_em) VALUES ({organizationId}, {chave.UnidadeId}, {chave.InsumoId}, {numero}, {regra.Tipo}, {regra.Valor}, {regra.Ideal}, {versao.UsuarioId}, {versao.CriadoEm}) ON CONFLICT DO NOTHING",
            cancellationToken) == 1;
    }

    public async Task SilenciarAsync(Guid organizationId, ChaveDoSaldo chave, bool silenciado, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(chave);
        await using var context = new EstoqueDbContext(TenantUnitOfWork.Require(organizationId));
        _ = await context.Database.ExecuteSqlAsync(
            $"INSERT INTO estoque_alertas (organizacao_id, unidade_id, insumo_id, silenciado) VALUES ({organizationId}, {chave.UnidadeId}, {chave.InsumoId}, {silenciado}) ON CONFLICT (organizacao_id, unidade_id, insumo_id) DO UPDATE SET silenciado = excluded.silenciado",
            cancellationToken);
    }

    public Task AvaliarAsync(OrganizationContext organization, ChaveDoSaldo chave, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        return avaliacao.AvaliarAsync(TenantUnitOfWork.Require(organization.OrganizationId), organization, chave, cancellationToken);
    }

    public async Task<IReadOnlyList<Aviso>> AvisosAsync(Guid organizationId, Guid unitId, CancellationToken cancellationToken)
    {
        await using var context = new EstoqueDbContext(TenantUnitOfWork.Require(organizationId));
        var rows = await context.Alertas.AsNoTracking()
            .Where(a => a.UnidadeId == unitId && a.AbaixoDesde != null && !a.Silenciado)
            .Join(context.Insumos.Where(i => i.Ativo && i.ControlaEstoque), a => a.InsumoId, i => i.Id, (a, i) => new { a, i.Nome, i.UnidadeBase })
            .OrderBy(x => x.a.AbaixoDesde)
            .ThenBy(x => x.Nome)
            .ToListAsync(cancellationToken);
        return [.. rows.Select(x => new Aviso(x.a.InsumoId, x.Nome, x.UnidadeBase, x.a.Disponivel, x.a.Limite, x.a.AbaixoDesde!.Value))];
    }

    public async Task<IReadOnlyList<AvisoDaUnidade>> AvisosDaOrganizacaoAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        await using var context = new EstoqueDbContext(TenantUnitOfWork.Require(organizationId));
        var rows = await context.Alertas.AsNoTracking()
            .Where(a => a.AbaixoDesde != null && !a.Silenciado)
            .Join(context.Insumos.Where(i => i.Ativo && i.ControlaEstoque), a => a.InsumoId, i => i.Id, (a, i) => new { a, i.Nome, i.UnidadeBase })
            .OrderBy(x => x.a.AbaixoDesde)
            .ThenBy(x => x.Nome)
            .ToListAsync(cancellationToken);
        return [.. rows.Select(x => new AvisoDaUnidade(x.a.UnidadeId, new Aviso(x.a.InsumoId, x.Nome, x.UnidadeBase, x.a.Disponivel, x.a.Limite, x.a.AbaixoDesde!.Value)))];
    }
}

/// <summary>Reevaluates the warning of each movement. Idempotent by construction (see <see cref="AvaliacaoDeAlertas"/>), so it needs no inbox.</summary>
public sealed class AlertaNoMovimento(AvaliacaoDeAlertas avaliacao) : IOutboxConsumer
{
    public string Name => "estoque.alerta";

    public string EventType => EstoqueMovimentado.Type;

    public Task HandleAsync(OutboxMessage message, TenantTransaction transaction, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var evento = JsonSerializer.Deserialize<EstoqueMovimentado>(message.Payload)!;
        return avaliacao.AvaliarAsync(transaction, message.Organization, new ChaveDoSaldo(evento.UnidadeId, evento.InsumoId), cancellationToken);
    }
}

/// <summary>The same for a reservation made or released, which changes what is available without a movement. The event only names the balance: the evaluation reads it again.</summary>
public sealed class AlertaNaReserva(AvaliacaoDeAlertas avaliacao) : IOutboxConsumer
{
    public string Name => "estoque.alerta-reserva";

    public string EventType => ReservaDeEstoqueAlterada.Type;

    public Task HandleAsync(OutboxMessage message, TenantTransaction transaction, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var evento = JsonSerializer.Deserialize<ReservaDeEstoqueAlterada>(message.Payload)!;
        return avaliacao.AvaliarAsync(transaction, message.Organization, new ChaveDoSaldo(evento.UnidadeId, evento.InsumoId), cancellationToken);
    }
}

/// <summary>
/// The safety net: reevaluates every item that has a rule, in every organization that has one, one short transaction each. It recovers a lost or parked event and picks up what moves no stock
/// (a change of the general percentage, an item deactivated).
/// </summary>
public sealed class ReconciliacaoDeAlertas(AlertOrganizationsDatabase organizacoes, TenantDatabase tenant, AvaliacaoDeAlertas avaliacao)
{
    public async Task ExecutarAsync(CancellationToken cancellationToken = default)
    {
        foreach (var organizacao in await organizacoes.ListAsync(cancellationToken))
        {
            var organization = new OrganizationContext(organizacao, Guid.Empty);
            List<ChaveDoSaldo> chaves;
            await using (var tx = await tenant.BeginAsync(organization, cancellationToken))
            {
                await using var context = new EstoqueDbContext(tx);
                chaves = await context.RegrasDeAlerta.AsNoTracking().Select(r => new ChaveDoSaldo(r.UnidadeId, r.InsumoId)).Distinct().ToListAsync(cancellationToken);
            }

            foreach (var chave in chaves)
            {
                await using var tx = await tenant.BeginAsync(organization, cancellationToken);
                await avaliacao.AvaliarAsync(tx, organization, chave, cancellationToken);
                await tx.CommitAsync(cancellationToken);
            }
        }
    }
}

/// <summary>
/// Runs the reconciliation inside the host every <c>intervalo</c>; null leaves it off. A round never overlaps the previous one. Stopping completes at once when no round is running: a stop
/// that always yields lets the test host dispose the services stopped after this one before they are stopped.
/// </summary>
internal sealed class ReconciliacaoPeriodica(Func<ReconciliacaoDeAlertas> reconciliacao, ITechnicalLog log, Func<TimeSpan?> intervalo, Func<bool> emRepouso) : IHostedService, IDisposable
{
    private readonly CancellationTokenSource _parando = new();
    private Timer? _relogio;
    private Task _rodada = Task.CompletedTask;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (intervalo() is { } cada)
        {
            _relogio = new Timer(_ => Rodar(), null, cada, cada);
        }

        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_relogio is not null)
        {
            await _relogio.DisposeAsync();
        }

        if (!_rodada.IsCompleted)
        {
            await _parando.CancelAsync();
            await _rodada;
        }
    }

    public void Dispose()
    {
        _relogio?.Dispose();
        _parando.Dispose();
    }

    private void Rodar()
    {
        if (_rodada.IsCompleted && !_parando.IsCancellationRequested && !emRepouso())
        {
            _rodada = RodarAsync(_parando.Token);
        }
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A failed round (database away) is logged and the next one tries again.")]
    private async Task RodarAsync(CancellationToken cancellationToken)
    {
        try
        {
            await reconciliacao().ExecutarAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The host is stopping: the round in flight rolled back.
        }
        catch (Exception ex)
        {
            log.Write(LogSeverity.Error, "estoque.reconciliacao-falhou", new Dictionary<string, object?>(StringComparer.Ordinal) { ["Erro"] = ex.GetType().Name });
        }
    }
}
