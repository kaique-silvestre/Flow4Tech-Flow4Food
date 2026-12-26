using System.Globalization;
using Flow4Tech.Financeiro.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Notificacoes.Application;
using Flow4Tech.Pagamentos.Application;

namespace Flow4Tech.Financeiro.Application;

/// <summary>An open bill that is overdue, due today or about to be.</summary>
public sealed record ContaQueVence(Guid Id, string Descricao, long ValorCentavos, long SaldoCentavos, DateOnly VenceEm);

public interface IVencimentosStore
{
    /// <summary>The open bills of the unit due on or before <paramref name="limite"/> (cancelled and paid ones never come).</summary>
    Task<IReadOnlyList<ContaQueVence>> AbertasAteAsync(Guid organizationId, Guid unitId, DateOnly limite, CancellationToken cancellationToken);
}

/// <summary>The units the round visits (found without an organization context).</summary>
public interface IUnidadesDosVencimentos
{
    Task<IReadOnlyList<OrganizationContext>> ListarAsync(CancellationToken cancellationToken);
}

/// <summary>
/// The first notices of the center (02f): a bill due in <see cref="DiasDeAntecedencia"/> days, due today, overdue. Each stage is its own kind, so a bill raises each one once (the center deduplicates per person, fact and
/// kind) and the later stage resolves the Action of the earlier ones. Paying or cancelling resolves the Action for everybody (<see cref="IAvisos.ResolverAsync"/>, called by the payment itself).
/// </summary>
public sealed class AvisosDeVencimento(IUnitOfWork unitOfWork, IVencimentosStore store, IAvisos avisos, IUnidadesDosVencimentos unidades, IContaReceberStore recebiveis, IConsultaDeFiado fiado, IClock clock)
{
    public const int DiasDeAntecedencia = 3;

    public const string Link = "/financeiro?aba=pagar";

    public static string FatoDaConta(Guid id) => $"conta-pagar:{id:D}";

    public static string FatoDoRepasse(Guid id) => $"repasse:{id:D}";

    public static string FatoDoFiado(Guid vendaId) => $"fiado:{vendaId:D}";

    public const string LinkDoRepasse = "/financeiro?aba=receber";

    public async Task RodarAsync(CancellationToken cancellationToken)
    {
        foreach (var unidade in await unidades.ListarAsync(cancellationToken))
        {
            await RodarAsync(unidade, cancellationToken);
        }
    }

    public Task RodarAsync(OrganizationContext unidade, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(unidade);
        var hoje = RegrasDeContaAPagar.Hoje(clock.UtcNow);
        return unitOfWork.ExecuteAsync(
            unidade,
            async ct =>
            {
                foreach (var conta in await store.AbertasAteAsync(unidade.OrganizationId, unidade.UnitId, hoje.AddDays(DiasDeAntecedencia), ct))
                {
                    var (tipo, titulo) = Estagio(conta.VenceEm, hoje);
                    var fato = FatoDaConta(conta.Id);
                    await avisos.PublicarAsync(unidade, new PedidoDeAviso(tipo, fato, unidade.UnitId, titulo, Texto(conta), Link), ct);
                    await avisos.ResolverAsync(unidade, fato, ct, tipo);
                }

                // Overdue operator payouts (expected and not settled) and overdue credit sales: one Action each, raised once.
                foreach (var repasse in await recebiveis.ListarAsync(unidade.OrganizationId, unidade.UnitId, RegrasDeRepasse.Aberta, null, null, hoje.AddDays(-1), ct))
                {
                    if (repasse.Origem == RegrasDeRepasse.Repasse)
                    {
                        var texto = string.Create(CultureInfo.GetCultureInfo("pt-BR"), $"Repasse {repasse.Operadora ?? repasse.MetodoNome}: {(repasse.LiquidoCentavos / 100m):C} previsto para {repasse.PrevistoEm:dd/MM/yyyy}");
                        await avisos.PublicarAsync(unidade, new PedidoDeAviso(TiposDoAviso.RepasseAtrasado, FatoDoRepasse(repasse.Id), unidade.UnitId, "Repasse de operadora atrasado", texto, LinkDoRepasse), ct);
                    }
                }

                foreach (var venda in (await fiado.ListarAsync(unidade, ct)).Where(v => v.VencimentoEm < hoje))
                {
                    if (venda.EmAbertoCentavos == 0)
                    {
                        // Only an overdue sale can have raised the Action: a settled one resolves it (the event may have been missed).
                        await avisos.ResolverAsync(unidade, FatoDoFiado(venda.VendaId), ct);
                    }
                    else
                    {
                        var texto = string.Create(CultureInfo.GetCultureInfo("pt-BR"), $"Fiado de {venda.ClienteNome}: {(venda.EmAbertoCentavos / 100m):C} venceu em {venda.VencimentoEm:dd/MM/yyyy}");
                        await avisos.PublicarAsync(unidade, new PedidoDeAviso(TiposDoAviso.FiadoVencido, FatoDoFiado(venda.VendaId), unidade.UnitId, "Fiado vencido", texto, LinkDoRepasse), ct);
                    }
                }
            },
            cancellationToken);
    }

    /// <summary>A customer settled credit: the Action of every sale of theirs that is no longer open is resolved for everybody.</summary>
    public Task FiadoQuitadoAsync(OrganizationContext unidade, Guid clienteId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(unidade);
        return unitOfWork.ExecuteAsync(
            unidade,
            async ct =>
            {
                foreach (var venda in (await fiado.ListarAsync(unidade, ct)).Where(v => v.ClienteId == clienteId && v.EmAbertoCentavos == 0))
                {
                    await avisos.ResolverAsync(unidade, FatoDoFiado(venda.VendaId), ct);
                }
            },
            cancellationToken);
    }

    public static (string Tipo, string Titulo) Estagio(DateOnly venceEm, DateOnly hoje) =>
        venceEm < hoje ? (TiposDoAviso.ContaAtrasada, "Conta a pagar atrasada")
        : venceEm == hoje ? (TiposDoAviso.ContaVenceHoje, "Conta a pagar vence hoje")
        : (TiposDoAviso.ContaVenceEmBreve, "Conta a pagar vence em breve");

    private static string Texto(ContaQueVence conta) =>
        string.Create(CultureInfo.GetCultureInfo("pt-BR"), $"{conta.Descricao}: {(conta.SaldoCentavos / 100m):C} em {conta.VenceEm:dd/MM/yyyy}");
}
