using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Flow4Tech.Financeiro.Application;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Infrastructure.Outbox;
using Flow4Tech.Pagamentos.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Flow4Tech.Financeiro.Infrastructure;

internal sealed class VencimentosDbContext(TenantTransaction transaction) : TenantDbContext(transaction);

internal sealed class LinhaDeVencimento
{
    public Guid Id { get; set; }

    public string Descricao { get; set; } = "";

    public long ValorCentavos { get; set; }

    public long SaldoCentavos { get; set; }

    public DateOnly VenceEm { get; set; }
}

public sealed class PostgresVencimentosStore : IVencimentosStore
{
    public async Task<IReadOnlyList<ContaQueVence>> AbertasAteAsync(Guid organizationId, Guid unitId, DateOnly limite, CancellationToken cancellationToken)
    {
        await using var context = new VencimentosDbContext(TenantUnitOfWork.Require(organizationId));
        var linhas = await context.Database.SqlQuery<LinhaDeVencimento>(
            $"""
            SELECT id AS "Id", descricao AS "Descricao", valor_centavos AS "ValorCentavos", (valor_centavos - pago_centavos) AS "SaldoCentavos", vence_em AS "VenceEm"
              FROM contas_pagar
             WHERE unidade_id = {unitId} AND situacao = 'aberta' AND vence_em <= {limite}
             ORDER BY vence_em, id
            """).ToListAsync(cancellationToken);
        return [.. linhas.Select(l => new ContaQueVence(l.Id, l.Descricao, l.ValorCentavos, l.SaldoCentavos, l.VenceEm))];
    }
}

/// <summary>The units that ever sold (registry of migration 0260): the round visits each one under its own context.</summary>
public sealed class UnidadesDosVencimentos(SalesUnitsDatabase unidades) : IUnidadesDosVencimentos
{
    public Task<IReadOnlyList<OrganizationContext>> ListarAsync(CancellationToken cancellationToken) => unidades.ListAsync(cancellationToken);
}

/// <summary>Runs the due-date round inside the host every <c>intervalo</c>; null leaves it off. A round never overlaps the previous one.</summary>
internal sealed class RodadaDeVencimentos(Func<AvisosDeVencimento> avisos, ITechnicalLog log, Func<TimeSpan?> intervalo, Func<bool> emRepouso) : IHostedService, IDisposable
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
            await avisos().RodarAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The host is stopping.
        }
        catch (Exception ex)
        {
            log.Write(LogSeverity.Error, "financeiro.vencimentos.rodada-falhou", new Dictionary<string, object?>(StringComparer.Ordinal) { ["Erro"] = ex.GetType().Name });
        }
    }
}

/// <summary>A credit settlement resolves the overdue-credit Action of the customer's sales that are no longer open.</summary>
internal sealed class AvisoDoFiadoQuitado(AvisosDeVencimento avisos) : IOutboxConsumer
{
    public string Name => "financeiro.aviso-do-fiado-quitado";

    public string EventType => FiadoQuitado.Type;

    public Task HandleAsync(OutboxMessage message, TenantTransaction transaction, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var evento = JsonSerializer.Deserialize<FiadoQuitado>(message.Payload)!;
        return avisos.FiadoQuitadoAsync(new OrganizationContext(message.Organization.OrganizationId, evento.UnidadeId), evento.ClienteId, cancellationToken);
    }
}

public static class AvisosDeVencimentoServiceCollectionExtensions
{
    /// <summary>The due-date notices of the center. The round runs every <paramref name="intervalo"/> (null = off; the host reads <c>Flow4Tech:Financeiro:VencimentosSegundos</c>).</summary>
    public static IServiceCollection AddAvisosDeVencimento(this IServiceCollection services, Func<IServiceProvider, TimeSpan?> intervalo)
    {
        ArgumentNullException.ThrowIfNull(intervalo);
        services.TryAddSingleton<SalesUnitsDatabase>();
        services.AddSingleton<IVencimentosStore, PostgresVencimentosStore>();
        services.AddSingleton<IUnidadesDosVencimentos, UnidadesDosVencimentos>();
        services.AddSingleton<AvisosDeVencimento>();
        services.AddSingleton<IOutboxConsumer, AvisoDoFiadoQuitado>();
        services.AddHostedService(provider => new RodadaDeVencimentos(provider.GetRequiredService<AvisosDeVencimento>, provider.GetRequiredService<ITechnicalLog>(), () => intervalo(provider), provider.EmRepouso));
        return services;
    }
}
