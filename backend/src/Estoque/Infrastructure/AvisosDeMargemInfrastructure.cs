using System.Text.Json;
using Flow4Tech.Cardapio.Application;
using Flow4Tech.Estoque.Application;
using Flow4Tech.Estoque.Domain;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Infrastructure.Outbox;
using Flow4Tech.Kernel;
using Microsoft.EntityFrameworkCore;

namespace Flow4Tech.Estoque.Infrastructure;

internal sealed class CustoDoInsumoRow
{
    public bool Controla { get; set; }

    public decimal Quantidade { get; set; }

    public long ValorCentavos { get; set; }

    public decimal Reservado { get; set; }

    public decimal? Referencia { get; set; }
}

/// <summary>What the watch of the margin remembers, on PostgreSQL. Joins the caller's unit of work; never filters on <c>organizacao_id</c> (RLS does).</summary>
public sealed class PostgresMonitorDeMargemStore : IMonitorDeMargemStore
{
    public async Task TravarAsync(Guid organizationId, Guid unitId, CancellationToken cancellationToken)
    {
        await using var context = new EstoqueDbContext(TenantUnitOfWork.Require(organizationId));
        var chave = $"monitor-de-margem:{organizationId:D}:{unitId:D}";
        await context.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({chave}, 0))", cancellationToken);
    }

    public async Task<int?> AlvoDaCasaJulgadoAsync(Guid organizationId, Guid unitId, CancellationToken cancellationToken)
    {
        await using var context = new EstoqueDbContext(TenantUnitOfWork.Require(organizationId));
        var linhas = await context.Database.SqlQuery<int>($"SELECT alvo_da_casa AS \"Value\" FROM margem_unidades WHERE unidade_id = {unitId}").ToListAsync(cancellationToken);
        return linhas is [var alvo] ? alvo : null;
    }

    public async Task GravarAlvoDaCasaJulgadoAsync(Guid organizationId, Guid unitId, int percentual, CancellationToken cancellationToken)
    {
        await using var context = new EstoqueDbContext(TenantUnitOfWork.Require(organizationId));
        await context.Database.ExecuteSqlAsync(
            $"INSERT INTO margem_unidades (organizacao_id, unidade_id, alvo_da_casa) VALUES ({organizationId}, {unitId}, {percentual}) ON CONFLICT (organizacao_id, unidade_id) DO UPDATE SET alvo_da_casa = EXCLUDED.alvo_da_casa",
            cancellationToken);
    }

    public async Task<(EstoqueDoInsumo Atual, decimal? Referencia)> CustoDoInsumoAsync(Guid organizationId, Guid unitId, Guid insumoId, CancellationToken cancellationToken)
    {
        await using var context = new EstoqueDbContext(TenantUnitOfWork.Require(organizationId));
        var linha = await context.Database.SqlQuery<CustoDoInsumoRow>(
            $"""
            SELECT i.controla_estoque AS "Controla", COALESCE(s.quantidade, 0) AS "Quantidade", COALESCE(s.valor_centavos, 0) AS "ValorCentavos", COALESCE(s.reservado, 0) AS "Reservado", r.custo AS "Referencia"
              FROM insumos i
              LEFT JOIN estoque_saldos s ON s.organizacao_id = i.organizacao_id AND s.unidade_id = {unitId} AND s.insumo_id = i.id
              LEFT JOIN margem_custos_referencia r ON r.organizacao_id = i.organizacao_id AND r.unidade_id = {unitId} AND r.insumo_id = i.id
             WHERE i.id = {insumoId}
            """).SingleAsync(cancellationToken);
        return (new EstoqueDoInsumo(linha.Controla, linha.Quantidade, linha.ValorCentavos, linha.Reservado), linha.Referencia);
    }

    public async Task GravarReferenciasAsync(Guid organizationId, Guid unitId, IReadOnlyDictionary<Guid, decimal> custos, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(custos);
        await using var context = new EstoqueDbContext(TenantUnitOfWork.Require(organizationId));
        var (insumos, valores) = (custos.Keys.ToArray(), custos.Values.ToArray());
        await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO margem_custos_referencia (organizacao_id, unidade_id, insumo_id, custo)
            SELECT {organizationId}, {unitId}, c.insumo, c.custo FROM unnest({insumos}::uuid[], {valores}::numeric[]) AS c (insumo, custo)
            ON CONFLICT (organizacao_id, unidade_id, insumo_id) DO UPDATE SET custo = EXCLUDED.custo
            """,
            cancellationToken);
    }

    public async Task EsquecerReferenciasAsync(Guid organizationId, Guid unitId, IReadOnlyCollection<Guid> insumos, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(insumos);
        await using var context = new EstoqueDbContext(TenantUnitOfWork.Require(organizationId));
        var ids = insumos.ToArray();
        await context.Database.ExecuteSqlAsync($"DELETE FROM margem_custos_referencia WHERE unidade_id = {unitId} AND insumo_id = ANY({ids})", cancellationToken);
    }

    public async Task<IReadOnlySet<Guid>> QuedasAsync(Guid organizationId, Guid unitId, CancellationToken cancellationToken)
    {
        await using var context = new EstoqueDbContext(TenantUnitOfWork.Require(organizationId));
        return (await context.Database.SqlQuery<Guid>($"SELECT produto_id AS \"Value\" FROM margem_quedas WHERE unidade_id = {unitId}").ToListAsync(cancellationToken)).ToHashSet();
    }

    public async Task MudarQuedasAsync(Guid organizationId, Guid unitId, IReadOnlyCollection<Guid> abrir, IReadOnlyCollection<Guid> fechar, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(abrir);
        ArgumentNullException.ThrowIfNull(fechar);
        await using var context = new EstoqueDbContext(TenantUnitOfWork.Require(organizationId));
        var (novas, encerradas) = (abrir.ToArray(), fechar.ToArray());
        await context.Database.ExecuteSqlAsync($"DELETE FROM margem_quedas WHERE unidade_id = {unitId} AND produto_id = ANY({encerradas})", cancellationToken);
        await context.Database.ExecuteSqlAsync(
            $"INSERT INTO margem_quedas (organizacao_id, unidade_id, produto_id, desde) SELECT {organizationId}, {unitId}, p, {now} FROM unnest({novas}::uuid[]) AS p ON CONFLICT DO NOTHING",
            cancellationToken);
    }
}

/// <summary>An event that may change what a product leaves, and what to look at when it comes.</summary>
internal sealed record GatilhoDaMargem(string Evento, Func<AvisosDeMargem, OutboxMessage, CancellationToken, Task> Avaliar);

internal static class GatilhosDaMargem
{
    /// <summary>A new product has no recipe yet, so it is not here. The spreadsheet of the menu and a category that moved say nothing about which products they touched: all are looked at.</summary>
    public static readonly IReadOnlyList<GatilhoDaMargem> Todos =
    [
        new(EstoqueMovimentado.Type, MovimentoAsync),
        new(MargemAReavaliar.Type, (margem, m, ct) => EmTodasAsync(margem, m, Ler<MargemAReavaliar>(m).ProdutoIds, ct)),
        new(ProdutoAlterado.Type, (margem, m, ct) => EmTodasAsync(margem, m, [Ler<ProdutoAlterado>(m).ProdutoId], ct)),
        new(PrecoDaUnidadeDefinido.Type, PrecoDaUnidadeAsync),
        new(PrecoDaUnidadeRemovido.Type, PrecoDaUnidadeAsync),
        new(CategoriaAlterada.Type, (margem, m, ct) => EmTodasAsync(margem, m, null, ct)),
        new(CardapioImportado.Type, (margem, m, ct) => EmTodasAsync(margem, m, null, ct)),
    ];

    private static Task MovimentoAsync(AvisosDeMargem margem, OutboxMessage message, CancellationToken ct)
    {
        var evento = Ler<EstoqueMovimentado>(message);
        return margem.AposMovimentoAsync(new OrganizationContext(message.Organization.OrganizationId, evento.UnidadeId), evento.InsumoId, ct);
    }

    /// <summary>Set or removed: both events say the product and the unit, and the price is read again.</summary>
    private static Task PrecoDaUnidadeAsync(AvisosDeMargem margem, OutboxMessage message, CancellationToken ct)
    {
        var evento = Ler<PrecoDaUnidadeRemovido>(message);
        return margem.ReavaliarAsync(new OrganizationContext(message.Organization.OrganizationId, evento.UnidadeId), [evento.ProdutoId], ct);
    }

    /// <summary>What holds for the whole organization is judged in each unit, with its own cost, price and target.</summary>
    private static async Task EmTodasAsync(AvisosDeMargem margem, OutboxMessage message, IReadOnlyCollection<Guid>? produtos, CancellationToken ct)
    {
        foreach (var unidade in await margem.UnidadesAsync(message.Organization, ct))
        {
            await margem.ReavaliarAsync(new OrganizationContext(message.Organization.OrganizationId, unidade), produtos, ct);
        }
    }

    private static T Ler<T>(OutboxMessage message) => JsonSerializer.Deserialize<T>(message.Payload)!;
}

/// <summary>
/// Turns one kind of event into an evaluation (F4-0357). It works in units of work of its own, one per unit, not in the delivery transaction: a failure still keeps the event for another try, and running twice is
/// harmless (see <see cref="AvisosDeMargem"/>).
/// </summary>
internal sealed class ConsumidorDaMargem(GatilhoDaMargem gatilho, AvisosDeMargem margem) : IOutboxConsumer
{
    public string Name => $"estoque.margem:{gatilho.Evento}";

    public string EventType => gatilho.Evento;

    public Task HandleAsync(OutboxMessage message, TenantTransaction transaction, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        return gatilho.Avaliar(margem, message, cancellationToken);
    }
}
