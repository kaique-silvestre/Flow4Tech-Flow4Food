using Flow4Tech.Cardapio.Application;
using Flow4Tech.Estoque.Domain;
using Flow4Tech.Kernel;

namespace Flow4Tech.Estoque.Application;

/// <summary>
/// Marks in the menu the products a unit's stock cannot make one portion of, and unmarks the others. It reads the stock as it is now and never adds up deltas, so running it again, late or out
/// of order is harmless. Only the product's own recipe counts (add-ons have theirs), and only items that ever moved in the unit: "ran out" needs the item to have been there, otherwise writing a
/// recipe before the first count would empty the menu. No permission and no audit record: it is derived from changes that have their own.
/// </summary>
public sealed class DisponibilidadeDosProdutos(
    IUnitOfWork unitOfWork,
    IFichaStore fichas,
    IInsumoStore insumos,
    IMovimentoStore movimentos,
    IDisponibilidadeDoCardapio cardapio,
    IClock clock)
{
    /// <summary>After the balance of one item changed (movement or reservation).</summary>
    public Task AposMudancaNoSaldoAsync(OrganizationContext organization, ChaveDoSaldo saldo, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        ArgumentNullException.ThrowIfNull(saldo);
        return unitOfWork.ExecuteAsync(
            organization,
            async ct =>
            {
                var org = organization.OrganizationId;
                await cardapio.TravarAsync(org, saldo.UnidadeId, ct);
                var todas = await FichasAsync(org, ct);
                await MarcarAsync(org, saldo.UnidadeId, todas, Que(todas, saldo.InsumoId), ct);
                return true;
            },
            cancellationToken);
    }

    /// <summary>After a recipe changed: <paramref name="produtoId"/>, or every product when a sub-recipe did. Joins the caller's unit of work.</summary>
    public Task AposMudancaNaFichaAsync(Guid organizationId, Guid? produtoId, CancellationToken cancellationToken) =>
        AposMudancaNasFichasAsync(organizationId, produtoId is { } um ? [um] : null, cancellationToken);

    /// <summary>After many recipes changed at once: <paramref name="produtos"/>, or every product when null. One reading of the stock and a few statements however many there are.</summary>
    public async Task AposMudancaNasFichasAsync(Guid organizationId, IReadOnlyCollection<Guid>? produtos, CancellationToken cancellationToken)
    {
        var todas = await FichasAsync(organizationId, cancellationToken);
        await EmTodasAsUnidadesAsync(organizationId, todas, produtos is null ? Que(todas, null) : [.. produtos], cancellationToken);
    }

    /// <summary>After an item started or stopped being counted. Joins the caller's unit of work.</summary>
    public async Task AposMudancaNoInsumoAsync(Guid organizationId, Guid insumoId, CancellationToken cancellationToken)
    {
        var todas = await FichasAsync(organizationId, cancellationToken);
        await EmTodasAsUnidadesAsync(organizationId, todas, Que(todas, insumoId), cancellationToken);
    }

    /// <summary>The products with a recipe that takes <paramref name="insumoId"/> (all of them when null).</summary>
    private static List<Guid> Que(Dictionary<Guid, Ficha> fichas, Guid? insumoId) =>
        [.. fichas.Values
            .Where(f => f.Tipo == TiposDeFicha.Produto && (insumoId is not { } insumo || RegrasDeFicha.Explodir(f, fichas).ContainsKey(insumo)))
            .Select(f => f.Id)];

    private async Task<Dictionary<Guid, Ficha>> FichasAsync(Guid org, CancellationToken ct) => (await fichas.ListarAsync(org, ct)).ToDictionary(f => f.Id);

    private async Task EmTodasAsUnidadesAsync(Guid org, Dictionary<Guid, Ficha> todas, List<Guid> produtos, CancellationToken ct)
    {
        // In a stable order: two of these never wait for each other in a circle.
        foreach (var unidade in (await movimentos.UnidadesComMovimentoAsync(org, ct)).Order())
        {
            await cardapio.TravarAsync(org, unidade, ct);
            await MarcarAsync(org, unidade, todas, produtos, ct);
        }
    }

    private async Task MarcarAsync(Guid org, Guid unidade, Dictionary<Guid, Ficha> todas, List<Guid> produtos, CancellationToken ct)
    {
        var movidos = await movimentos.InsumosMovidosAsync(org, unidade, ct);
        var saldos = await insumos.SaldosAsync(org, unidade, ct);
        var estoque = (await insumos.ListarAsync(org, ct)).Where(i => movidos.Contains(i.Id)).ToDictionary(
            i => i.Id,
            i => saldos.GetValueOrDefault(i.Id) is { } s
                ? new EstoqueDoInsumo(i.ControlaEstoque, s.Quantidade, s.ValorCentavos, s.Reservado)
                : new EstoqueDoInsumo(i.ControlaEstoque, 0, 0, 0));
        var (sem, com) = (new List<Guid>(), new List<Guid>());
        foreach (var produto in produtos)
        {
            // Without a recipe (removed) there is nothing to run out of; a null production is never unavailable.
            var semEstoque = todas.GetValueOrDefault(produto) is { Tipo: TiposDeFicha.Produto } ficha
                && RegrasDeFicha.Producao(RegrasDeFicha.Explodir(ficha, todas).Where(c => movidos.Contains(c.Key)).ToDictionary(), estoque) == 0;
            (semEstoque ? sem : com).Add(produto);
        }

        await cardapio.MarcarSemEstoqueEmLoteAsync(org, unidade, sem, com, clock.UtcNow, ct);
    }
}
