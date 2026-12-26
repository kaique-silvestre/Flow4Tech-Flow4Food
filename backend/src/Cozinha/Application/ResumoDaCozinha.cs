using Flow4Tech.Comandas.Application;
using Flow4Tech.Cozinha.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Settings;

namespace Flow4Tech.Cozinha.Application;

/// <summary>An item that passes by a station, with the order it is in, by its step alone.</summary>
public sealed record EtapaNoResumo(Guid ItemId, Guid ComandaId, Guid PedidoId, DateTimeOffset EnviadoEm, EtapaDoItem Etapa);

/// <summary>An open comanda in the kitchen. <c>Etapa</c>: the step of its item furthest behind, null when every item was cancelled or refused. <c>Itens</c> leaves out the cancelled ones.</summary>
public sealed record ComandaNoResumo(Guid ComandaId, EtapaDoItem? Etapa, IReadOnlyList<EtapaNoResumo> Itens);

/// <summary>What the floor needs to know of the kitchen: when each order not ready yet was sent (so the late ones can be counted as time goes by), how many are ready and waiting, and the step of each open comanda.</summary>
public sealed record ResumoDaUnidade(bool UsaFila, long Versao, int TempoAlvoMinutos, DateTimeOffset Agora, IReadOnlyList<DateTimeOffset> NaoProntos, int Prontos, IReadOnlyList<ComandaNoResumo> Comandas);

/// <summary>The kitchen seen from the floor (F4-0330): the badge of the comandas and the counters, read from the same steps the board shows.</summary>
public sealed class ResumoDaCozinha(IUnitOfWork unitOfWork, IFilaDePreparoStore store, ILeituraParaPreparo comandas, ISettings settings, IClock clock)
{
    /// <summary>The active unit now. A unit that does not use the queue answers so, with nothing else.</summary>
    public Task<ResumoDaUnidade> LerAsync(IRequestContext request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (org, unit) = (request.Organization.OrganizationId, request.Organization.UnitId);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var agora = clock.UtcNow;
                var alvo = (int)(await settings.ResolveAsync(CozinhaSettings.TempoAlvoMinutos, org, unit, agora, ct)).AsInteger();
                if (!(await settings.ResolveAsync(CozinhaSettings.FilaDePreparo, org, unit, agora, ct)).AsBoolean())
                {
                    return new ResumoDaUnidade(false, 0, alvo, agora, [], 0, []);
                }

                // The version first: a change that commits while the rest is read is then told again by the stream, never lost.
                var versao = await store.VersaoAsync(org, unit, ct);
                var abertas = (await comandas.AbertasAsync(org, unit, ct)).ToHashSet();
                var etapas = await store.EtapasAsync(org, unit, abertas, ct);
                var pedidos = etapas.GroupBy(e => (e.PedidoId, e.EnviadoEm)).Select(p => (p.Key.EnviadoEm, Etapa: CicloDoItem.Menor(p.Select(e => e.Etapa)))).ToList();
                return new ResumoDaUnidade(
                    true,
                    versao,
                    alvo,
                    agora,
                    [.. pedidos.Where(p => p.Etapa is EtapaDoItem.Novo or EtapaDoItem.EmPreparo).Select(p => p.EnviadoEm).Order()],
                    pedidos.Count(p => p.Etapa == EtapaDoItem.Pronto),
                    [
                        .. etapas.Where(e => e.Etapa != EtapaDoItem.Cancelado && abertas.Contains(e.ComandaId))
                            .GroupBy(e => e.ComandaId)
                            .Select(c => new ComandaNoResumo(c.Key, CicloDoItem.Menor(c.Select(e => e.Etapa)), [.. c])),
                    ]);
            },
            cancellationToken);
    }
}
