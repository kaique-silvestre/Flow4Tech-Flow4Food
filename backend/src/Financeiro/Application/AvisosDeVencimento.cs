using System.Globalization;
using Flow4Tech.Financeiro.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Notificacoes.Application;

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
public sealed class AvisosDeVencimento(IUnitOfWork unitOfWork, IVencimentosStore store, IAvisos avisos, IUnidadesDosVencimentos unidades, IClock clock)
{
    public const int DiasDeAntecedencia = 3;

    public const string Link = "/financeiro?aba=pagar";

    public static string FatoDaConta(Guid id) => $"conta-pagar:{id:D}";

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
                    await avisos.PublicarAsync(unidade, new PedidoDeAviso(tipo, fato, unidade.UnitId, titulo, Texto(conta), Link, Data: conta.VenceEm), ct);
                    await avisos.ResolverAsync(unidade, fato, ct, tipo);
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
