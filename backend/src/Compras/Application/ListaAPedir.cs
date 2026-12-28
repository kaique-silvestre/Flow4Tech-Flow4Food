using Flow4Tech.Compras.Domain;
using Flow4Tech.Estoque.Application;
using Flow4Tech.Kernel;

namespace Flow4Tech.Compras.Application;

/// <summary>What is still to arrive of one item in one open purchase, in the base unit. <paramref name="Rascunho"/>: in an order the supplier has not received yet.</summary>
public sealed record ItemAChegar(Guid InsumoId, Guid CompraId, long Numero, DateTimeOffset? PrevistoPara, decimal Falta, bool Rascunho = false);

/// <summary>Whole packages: <paramref name="Quantidade"/> of <paramref name="Medida"/> (null: the base unit), which is <paramref name="NaBase"/>.</summary>
public sealed record SugestaoDeCompra(decimal Quantidade, string? Medida, decimal NaBase);

/// <summary>An item below its minimum. Without <paramref name="Sugestao"/>, what is coming already covers it. <paramref name="DuraDias"/> is null without recent consumption.</summary>
public sealed record ItemAPedir(Aviso Aviso, int? DuraDias, SugestaoDeCompra? Sugestao, IReadOnlyList<ItemAChegar> AChegar, FornecedorPreferido De);

/// <summary>What to order in the session's unit (F4-0367): the items with a standing low stock warning, how much and from whom. Read only.</summary>
public sealed class ListaAPedir(
    IUnitOfWork unitOfWork,
    ICompraStore compras,
    IFornecedorStore fornecedores,
    GestaoDeAlertas alertas,
    CatalogoDeInsumos insumos,
    ConsumoDosInsumos consumo,
    IPermissaoDeCompras permissoes)
{
    /// <summary>The most urgent first. Null when the caller may not see the stock: the list says how much there is.</summary>
    public Task<IReadOnlyList<ItemAPedir>?> LerAsync(IRequestContext request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync<IReadOnlyList<ItemAPedir>?>(
            request,
            async ct =>
            {
                if (!await permissoes.PodeAsync(request, EstoquePermissions.Ver, ct))
                {
                    return null;
                }

                var avisos = await alertas.AvisosAsync(request, ct);
                if (avisos.Count == 0)
                {
                    return [];
                }

                var (org, unidade) = (request.Organization.OrganizationId, request.Organization.UnitId);
                var ids = avisos.Select(a => a.InsumoId).ToList();
                var catalogo = await insumos.TodosAsync(request, ct);
                var porDia = await consumo.PorDiaAsync(request, ids, ct);
                var aChegar = (await compras.AChegarAsync(org, unidade, ids, ct)).ToLookup(i => i.InsumoId);
                var medidas = await compras.UltimasMedidasAsync(org, unidade, ids, ct);
                var todos = await fornecedores.ListarAsync(org, ct);
                return [.. avisos
                    .Select(a => Montar(a, catalogo[a.InsumoId], porDia[a.InsumoId], [.. aChegar[a.InsumoId]], medidas, FornecedorPreferido.Resolver(a.InsumoId, todos)))
                    .OrderBy(i => i.DuraDias ?? int.MaxValue)
                    .ThenBy(i => i.Aviso.Nome, StringComparer.CurrentCultureIgnoreCase)];
            },
            cancellationToken);
    }

    private static ItemAPedir Montar(Aviso aviso, InsumoDoCatalogo insumo, decimal porDia, IReadOnlyList<ItemAChegar> aChegar, IReadOnlyDictionary<Guid, string?> medidas, FornecedorPreferido de)
    {
        var (medida, naBase) = Embalagem(insumo, medidas);
        var quantas = RegrasDeReposicao.Embalagens(aviso.Disponivel, aviso.Limite, porDia, aChegar.Sum(i => i.Falta), naBase);
        return new ItemAPedir(
            aviso,
            RegrasDeReposicao.DuraDias(aviso.Disponivel, porDia),
            quantas is { } n ? new SugestaoDeCompra(n, medida, n * naBase) : null,
            aChegar,
            de);
    }

    /// <summary>The measure of the last purchase, if the item still has it; never bought: its smallest package; without packages: the base unit.</summary>
    private static (string? Medida, decimal NaBase) Embalagem(InsumoDoCatalogo insumo, IReadOnlyDictionary<Guid, string?> medidas)
    {
        if (medidas.TryGetValue(insumo.Id, out var ultima) && insumo.NaBase(1, ultima) is { } naBase)
        {
            return (ultima, naBase);
        }

        return insumo.Embalagens.Count == 0 ? (null, 1) : insumo.Embalagens.MinBy(e => e.Quantidade);
    }
}
