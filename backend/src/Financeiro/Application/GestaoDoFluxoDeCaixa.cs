using Flow4Tech.Financeiro.Domain;
using Flow4Tech.Kernel;

namespace Flow4Tech.Financeiro.Application;

public enum ResultadoDoFluxo
{
    Ok,

    Invalido,

    /// <summary>The account asked for is unknown, another organization's or of another unit (the same answer).</summary>
    NaoEncontrada,
}

/// <summary>The flow, its lines (the origin of each one) and whether the list of lines was cut at <see cref="GestaoDoFluxoDeCaixa.MaximoDeItens"/>.</summary>
public sealed record FluxoDeCaixaCompleto(FluxoDeCaixa Fluxo, IReadOnlyList<MovimentoDoFluxo> Itens, bool ItensCortados, bool ComProjecao);

public sealed record RespostaDoFluxo(ResultadoDoFluxo Resultado, FluxoDeCaixaCompleto? Fluxo = null);

/// <summary>
/// Cash flow of the active unit (F4-0303, ADR-038): realized from the ledger of the accounts the unit sees (its own and the organization's), projected from the open bills and receivables by due date (late ones count today).
/// Read only, 15 s. The projection has no account (a bill is paid from whichever account is chosen later), so it is left out when one account is asked for. The route has already asked for <c>financeiro:ver</c>.
/// </summary>
public sealed class GestaoDoFluxoDeCaixa(IUnitOfWork unitOfWork, IContaFinanceiraStore contas, IContaPagarStore pagar, GestaoDeContasAReceber receber, IClock clock)
{
    public const int MaximoDeItens = 2000;

    public Task<RespostaDoFluxo> ConsultarAsync(IRequestContext request, DateOnly? de, DateOnly? ate, string? agrupar, Guid? contaId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var org = request.Organization;
        var hoje = RegrasDeContaAPagar.Hoje(clock.UtcNow);
        var inicio = de ?? hoje.AddDays(-30);
        var fim = ate ?? hoje.AddDays(60);
        var grupo = agrupar ?? RegrasDeFluxoDeCaixa.Semana;
        if (inicio > fim || fim.DayNumber - inicio.DayNumber >= RegrasDeFluxoDeCaixa.DiasMaximos || !RegrasDeFluxoDeCaixa.AgrupamentoValido(grupo) || org.UnitId == Guid.Empty)
        {
            return Task.FromResult(new RespostaDoFluxo(ResultadoDoFluxo.Invalido));
        }

        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                await contas.LimitarLeituraAsync(org.OrganizationId, ct);
                var visiveis = await contas.ListarAsync(org.OrganizationId, org.UnitId, true, ct);
                var escolhidas = contaId is { } id ? [.. visiveis.Where(c => c.Id == id)] : visiveis;
                if (escolhidas.Count == 0 && contaId is not null)
                {
                    return new RespostaDoFluxo(ResultadoDoFluxo.NaoEncontrada);
                }

                var saldoInicial = 0L;
                var movimentos = new List<MovimentoDoFluxo>();
                var pernasDeTransferencia = new List<LancamentoFinanceiro>();
                foreach (var conta in escolhidas)
                {
                    saldoInicial += await contas.SaldoAntesDeAsync(org.OrganizationId, conta.Id, inicio, ct);
                    foreach (var l in await contas.ExtratoAsync(org.OrganizationId, conta.Id, inicio, fim, ct))
                    {
                        if (l.Origem == RegrasDeContaFinanceira.OrigemTransferencia)
                        {
                            pernasDeTransferencia.Add(l);
                        }
                        else
                        {
                            movimentos.Add(new MovimentoDoFluxo(l.CaixaEm, l.ValorCentavos, l.Origem, l.OrigemId, l.Motivo ?? "", false));
                        }
                    }
                }

                // A transfer between two accounts of the scope is not money in or out: both legs are dropped (they cancel). One leg alone (the other account is out of scope) is a real in or out.
                var pares = pernasDeTransferencia.GroupBy(l => l.GrupoId).Where(g => g.Key is not null && g.Count() >= 2).Select(g => g.Key).ToHashSet();
                movimentos.AddRange(pernasDeTransferencia.Where(l => !pares.Contains(l.GrupoId)).Select(l => new MovimentoDoFluxo(l.CaixaEm, l.ValorCentavos, l.Origem, l.OrigemId, l.Motivo ?? "", false)));

                var comProjecao = contaId is null;
                if (comProjecao)
                {
                    foreach (var c in await pagar.AbertasAteAsync(org.OrganizationId, org.UnitId, fim, ct))
                    {
                        var saldo = c.ValorCentavos - c.PagoCentavos;
                        if (saldo > 0)
                        {
                            movimentos.Add(new MovimentoDoFluxo(RegrasDeFluxoDeCaixa.DataProjetada(c.VenceEm, hoje), -saldo, "conta-pagar", c.Id, c.Descricao, true));
                        }
                    }

                    foreach (var i in await receber.AbertasEFiadoAsync(org, hoje, fim, ct))
                    {
                        if (i.SaldoCentavos > 0 && i.Situacao is "prevista" or "atrasada" && i.VenceEm <= fim)
                        {
                            movimentos.Add(new MovimentoDoFluxo(RegrasDeFluxoDeCaixa.DataProjetada(i.VenceEm, hoje), i.SaldoCentavos, i.Origem, i.Id, i.Descricao, true));
                        }
                    }
                }

                var fluxo = RegrasDeFluxoDeCaixa.Montar(inicio, fim, grupo, saldoInicial, movimentos, hoje);
                var itens = movimentos.Where(m => m.Data >= inicio && m.Data <= fim).OrderBy(m => m.Data).ThenBy(m => m.Projetado).ThenBy(m => m.Origem, StringComparer.Ordinal).ThenBy(m => m.OrigemId).ToList();
                return new RespostaDoFluxo(ResultadoDoFluxo.Ok, new FluxoDeCaixaCompleto(fluxo, [.. itens.Take(MaximoDeItens)], itens.Count > MaximoDeItens, comProjecao));
            },
            cancellationToken);
    }
}
