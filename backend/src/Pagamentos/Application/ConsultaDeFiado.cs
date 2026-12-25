using Flow4Tech.Clientes.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Settings;
using Flow4Tech.Pagamentos.Domain;

namespace Flow4Tech.Pagamentos.Application;

/// <summary>
/// The credit sales of a unit as receivables (F4-0302). A sale born after this ticket carries its due date; an older one gets it from the purchase day plus the customer's term (or the organization's default
/// TODAY: the history is append-only and is never rewritten). What each sale still owes comes from the rule in <see cref="RegrasDeVencimentoDoFiado"/> (payments cover the oldest first).
/// </summary>
public sealed class ConsultaDeFiado(ICreditoStore store, IConsultaDeNomes nomes, ISettings settings, IClock clock) : IConsultaDeFiado
{
    public async Task<IReadOnlyList<FiadoAReceber>> ListarAsync(OrganizationContext organization, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        var org = organization.OrganizationId;
        var historico = await store.ListarHistoricoAsync(org, cancellationToken);
        if (historico.Count == 0)
        {
            return [];
        }

        var padrao = (int)(await settings.ResolveAsync(FiadoSettings.PrazoDias, org, null, clock.UtcNow, cancellationToken)).AsInteger();
        var prazos = await store.ListarPrazosAsync(org, cancellationToken);
        var porCliente = historico.GroupBy(l => l.ClienteId).ToList();
        var porId = await nomes.NomesAsync(org, [.. porCliente.Select(g => g.Key)], cancellationToken);
        var lista = new List<FiadoAReceber>();
        foreach (var cliente in porCliente)
        {
            var vendas = cliente.Where(l => l.Tipo == LancamentoDeFiado.Venda).ToList();
            var aberto = RegrasDeVencimentoDoFiado.EmAberto([.. vendas.Select(v => v.ValorCentavos)], cliente.Sum(l => l.ValorCentavos));
            var prazo = prazos.TryGetValue(cliente.Key, out var proprio) ? proprio : padrao;
            for (var i = 0; i < vendas.Count; i++)
            {
                var v = vendas[i];
                if (v.UnidadeId != organization.UnitId)
                {
                    continue;
                }

                var compra = RegrasDeVencimentoDoFiado.DiaDaCompra(v.RegistradoEm);
                lista.Add(new FiadoAReceber(v.Id, cliente.Key, porId.GetValueOrDefault(cliente.Key, ""), compra, v.VencimentoEm ?? RegrasDeVencimentoDoFiado.Vencimento(compra, prazo), v.ValorCentavos, aberto[i]));
            }
        }

        return lista;
    }
}
