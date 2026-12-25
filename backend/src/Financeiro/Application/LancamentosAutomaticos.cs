using System.Globalization;
using System.Text.Json.Nodes;
using Flow4Tech.Caixa.Application;
using Flow4Tech.Financeiro.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Pagamentos.Application;

namespace Flow4Tech.Financeiro.Application;

/// <summary>
/// What the register and the store credit do to the financial accounts, from the outbox (no person: the author is <see cref="ContasDeCompras.Sistema"/>). The cash of a closed shift and a cash settlement of store credit
/// enter the cash account of the unit. A redelivery is harmless: the posting key (one per shift, one per settlement) is checked under the account lock. A unit with no cash account (or a settlement by a method with no account yet)
/// keeps the event as a pending entry with a readable reason: nothing is lost and the consumer does not fail. Each change and its audit record are ONE unit of work.
/// </summary>
public sealed class LancamentosAutomaticos(IUnitOfWork unitOfWork, IContaFinanceiraStore store, IAuditLog audit, IClock clock)
{
    public const string SemContaCaixa = "A unidade não tem conta caixa ativa para receber o lançamento.";

    public const string MetodoSemConta = "O método de pagamento não tem conta financeira ligada; só dinheiro entra na conta caixa da unidade.";

    /// <summary>The counted cash of the shift enters the cash account of the unit, once.</summary>
    public Task TurnoFechadoAsync(OrganizationContext organization, CaixaFechado evento)
    {
        ArgumentNullException.ThrowIfNull(evento);
        return LancarAsync(organization, RegrasDeContaFinanceira.OrigemTurno, evento.TurnoId, evento.ContadoCentavos, "Fechamento do turno de caixa", true, null);
    }

    /// <summary>A cash settlement enters the cash account of the unit, once; another method is kept pending.</summary>
    public Task FiadoQuitadoAsync(OrganizationContext organization, FiadoQuitado evento)
    {
        ArgumentNullException.ThrowIfNull(evento);
        return LancarAsync(organization, RegrasDeContaFinanceira.OrigemFiado, evento.RecebimentoId, evento.ValorCentavos, "Quitação de fiado", evento.Dinheiro, MetodoSemConta);
    }

    private Task LancarAsync(OrganizationContext organization, string origem, Guid origemId, long valorCentavos, string motivo, bool temConta, string? semConta)
    {
        ArgumentNullException.ThrowIfNull(organization);
        if (valorCentavos <= 0)
        {
            return Task.CompletedTask;
        }

        return unitOfWork.ExecuteAsync(
            organization,
            async ct =>
            {
                var org = organization.OrganizationId;
                var agora = clock.UtcNow;
                var chave = $"{origem}:{origemId:N}";
                var conta = temConta
                    ? (await store.ListarAsync(org, organization.UnitId, false, ct)).Where(c => c.Tipo == RegrasDeContaFinanceira.Caixa && c.UnidadeId == organization.UnitId).OrderBy(c => c.Id).FirstOrDefault()
                    : null;
                if (conta is null)
                {
                    if (await store.PendenciarAsync(org, organization.UnitId, origem, origemId, valorCentavos, semConta ?? SemContaCaixa, agora, ct))
                    {
                        await audit.RecordAsync(
                            organization,
                            new AuditEntry
                            {
                                Action = FinanceiroAuditActions.PendenciarLancamento,
                                UnitId = organization.UnitId,
                                ObjectType = origem,
                                ObjectId = origemId.ToString("D"),
                                After = new JsonObject { ["valorCentavos"] = valorCentavos, ["motivo"] = semConta ?? SemContaCaixa },
                            },
                            ct);
                    }

                    return;
                }

                // Under the account lock a parallel delivery of the same event waits, then finds the posting.
                _ = await store.TravarUmaAsync(org, conta.Id, ct);
                if (await store.ExisteChaveAsync(org, chave, ct))
                {
                    return;
                }

                var hoje = RegrasDeContaAPagar.Hoje(agora);
                await store.LancarAsync(org, new LancamentoFinanceiro(EntityId.New().Value, conta.Id, valorCentavos, hoje, hoje, null, organization.UnitId, origem, origemId, null, chave, motivo, ContasDeCompras.Sistema, agora), ct);
                await audit.RecordAsync(
                    organization,
                    new AuditEntry
                    {
                        Action = FinanceiroAuditActions.LancarAutomatico,
                        UnitId = organization.UnitId,
                        ObjectType = "conta-financeira",
                        ObjectId = conta.Id.ToString("D"),
                        After = new JsonObject { ["origem"] = origem, ["origemId"] = origemId.ToString("D"), ["valorCentavos"] = valorCentavos, ["caixaEm"] = hoje.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) },
                    },
                    ct);
            },
            CancellationToken.None);
    }
}
