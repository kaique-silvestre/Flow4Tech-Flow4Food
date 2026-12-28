using Flow4Tech.Estoque.Domain;
using Flow4Tech.Kernel;

namespace Flow4Tech.Estoque.Application;

/// <summary>An item as another module sees it: what it needs to buy, count or move it.</summary>
public sealed record InsumoDoCatalogo(Guid Id, string Nome, string UnidadeBase, bool Ativo, bool ControlaEstoque, IReadOnlyList<(string Nome, decimal Quantidade)> Embalagens)
{
    public string? CodigoDeBarras { get; init; }

    /// <summary>Closed bottles of <paramref name="embalagem"/> plus the open one, in the base unit; null when the item has no such package or the numbers are not acceptable.</summary>
    public decimal? NaBase(decimal fechadas, string? embalagem, GarrafaAberta aberta) =>
        Embalagem(embalagem) is { } ml && ContagemDeGarrafas.Total(UnidadeBase, ml, fechadas, aberta) is { } total && total <= LivroDeEstoque.MaximoPorMovimento ? total : null;

    /// <summary>
    /// <paramref name="quantidade"/> of <paramref name="medida"/> (blank = base unit; kg, L or the name of one of the packages) in the base unit; null when the number or the measure is not acceptable.
    /// </summary>
    public decimal? NaBase(decimal quantidade, string? medida)
    {
        var fator = Conversoes.Fator(UnidadeBase, medida) ?? Embalagem(medida);
        return Conversoes.Valida(quantidade) && fator is { } f && Conversoes.ParaBase(quantidade, f) is var naBase && naBase <= LivroDeEstoque.MaximoPorMovimento ? naBase : null;
    }

    private decimal? Embalagem(string? nome) =>
        Embalagens.Where(e => string.Equals(e.Nome, nome?.Trim(), StringComparison.OrdinalIgnoreCase)).Select(e => (decimal?)e.Quantidade).FirstOrDefault();
}

/// <summary>The public reading of the stock items for other modules. Joins the caller's unit of work; checks no permission.</summary>
public sealed class CatalogoDeInsumos(IUnitOfWork unitOfWork, IInsumoStore store)
{
    /// <summary>Every item of the organization, by id.</summary>
    public Task<IReadOnlyDictionary<Guid, InsumoDoCatalogo>> TodosAsync(IRequestContext request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return TodosAsync(request.Organization, cancellationToken);
    }

    /// <summary>The same reading for a consumer, that has an organization and no person.</summary>
    public Task<IReadOnlyDictionary<Guid, InsumoDoCatalogo>> TodosAsync(OrganizationContext organization, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(organization);
        return unitOfWork.ExecuteAsync<IReadOnlyDictionary<Guid, InsumoDoCatalogo>>(
            organization,
            async ct => (await store.ListarAsync(organization.OrganizationId, ct)).ToDictionary(i => i.Id, Mapa),
            cancellationToken);
    }

    /// <summary>Keeps these items from being renamed until the caller's unit of work ends. Lock them BEFORE the balances and before creating items, then read them again.</summary>
    public Task TravarAsync(IRequestContext request, IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                await store.TravarAsync(request.Organization.OrganizationId, ids, ct);
                return true;
            },
            cancellationToken);
    }

    internal static InsumoDoCatalogo Mapa(Insumo i) => new(i.Id, i.Nome, i.UnidadeBase, i.Ativo, i.ControlaEstoque, [.. i.Embalagens.Select(e => (e.Nome, e.Quantidade))]) { CodigoDeBarras = i.CodigoDeBarras };
}
