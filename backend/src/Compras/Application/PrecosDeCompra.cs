using System.Globalization;
using Flow4Tech.Compras.Domain;
using Flow4Tech.Estoque.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Settings;
using Flow4Tech.Notificacoes.Application;

namespace Flow4Tech.Compras.Application;

[SettingsCatalog]
public static class ComprasSettings
{
    public static readonly SettingDefinition AumentoPercentual = new(
        "compras.aumento-percentual",
        SettingType.Inteiro,
        "10",
        SettingLayers.OrganizacaoEUnidade,
        "Preço de compra: avisar quando o insumo subir mais que esta porcentagem sobre a média das compras anteriores do mesmo fornecedor.")
    {
        Minimum = 1,
        Maximum = 100,
    };
}

/// <summary>One item at one supplier, compared.</summary>
public sealed record PrecoComparado(InsumoDoCatalogo Insumo, string Fornecedor, ComparacaoDePreco Comparacao);

/// <summary>What rose beyond <paramref name="LimitePercentual"/>, the biggest rise first.</summary>
public sealed record AumentosDePreco(int LimitePercentual, IReadOnlyList<PrecoComparado> Itens);

/// <summary>
/// What the received purchases of a unit say about prices: what rose, who sells cheaper and the notice of a purchase that came dearer. Always in the base unit, reversed purchases left out. The comparison is computed
/// when read; nothing of it is stored but the notice.
/// </summary>
public sealed class PrecosDeCompra(
    IUnitOfWork unitOfWork,
    ICompraStore store,
    IFornecedorStore fornecedores,
    CatalogoDeInsumos insumos,
    ISettings settings,
    IAvisos avisos,
    IClock clock)
{
    private const string Link = "/gestao/compras?aba=precos";

    private const int MaximoDoTexto = 500;

    /// <summary>The active items and suppliers whose last purchase, not older than the window, rose beyond the limit of the unit.</summary>
    public Task<AumentosDePreco> AumentosAsync(IRequestContext request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var org = request.Organization;
        return unitOfWork.ExecuteAsync(
            org,
            async ct =>
            {
                var agora = clock.UtcNow;
                var limite = await LimiteAsync(org, agora, ct);
                var compras = await store.PrecosPorCompraAsync(org.OrganizationId, org.UnitId, null, null, agora - (2 * RegrasDePreco.Janela), ct);
                var comparados = await CompararAsync(org, compras, ct);
                return new AumentosDePreco(
                    limite,
                    [.. comparados
                        .Where(p => p.Insumo.Ativo && p.Comparacao.Ultima.Quando >= agora - RegrasDePreco.Janela && RegrasDePreco.Subiu(p.Comparacao, limite))
                        .OrderByDescending(p => p.Comparacao.Variacao)
                        .ThenBy(p => p.Insumo.Nome, StringComparer.Ordinal)]);
            },
            cancellationToken);
    }

    /// <summary>The active suppliers that already sold the item to the unit, by their last price, the cheapest first.</summary>
    public Task<IReadOnlyList<PrecoComparado>> RankingAsync(IRequestContext request, Guid insumoId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var org = request.Organization;
        return unitOfWork.ExecuteAsync<IReadOnlyList<PrecoComparado>>(
            org,
            async ct =>
            {
                var compras = await store.PrecosPorCompraAsync(org.OrganizationId, org.UnitId, insumoId, null, null, ct);
                return [.. (await CompararAsync(org, compras, ct)).OrderBy(p => p.Comparacao.Ultima.PorBase).ThenByDescending(p => p.Comparacao.Ultima.Quando)];
            },
            cancellationToken);
    }

    /// <summary>
    /// Goods came in: one notice for the whole purchase when any item rose. The purchase names the notice, so a redelivery or a later part of the same purchase never tells twice; a purchase reversed meanwhile tells nothing.
    /// The text carries no price in reais.
    /// </summary>
    public Task AvisarAsync(OrganizationContext organization, CompraRecebida evento, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        ArgumentNullException.ThrowIfNull(evento);
        return unitOfWork.ExecuteAsync(
            organization,
            async ct =>
            {
                var limite = await LimiteAsync(organization, clock.UtcNow, ct);
                var compras = await store.PrecosPorCompraAsync(organization.OrganizationId, organization.UnitId, null, evento.FornecedorId, null, ct);
                var subiram = compras
                    .GroupBy(c => c.InsumoId)
                    .Select(g => (InsumoId: g.Key, Comparacao: RegrasDePreco.CompararNaCompra([.. g], evento.CompraId)))
                    .Where(p => RegrasDePreco.Subiu(p.Comparacao, limite))
                    .OrderByDescending(p => p.Comparacao!.Variacao)
                    .ToList();
                if (subiram.Count == 0)
                {
                    return;
                }

                var catalogo = await insumos.TodosAsync(organization, ct);
                var fornecedor = (await fornecedores.AcharAsync(organization.OrganizationId, evento.FornecedorId, ct))!;
                var itens = subiram.Select(p => $"{catalogo[p.InsumoId].Nome} +{Percentual(p.Comparacao!.Variacao!.Value)}").ToList();
                var titulo = itens.Count == 1 ? $"{catalogo[subiram[0].InsumoId].Nome} ficou mais caro" : $"{itens.Count} insumos ficaram mais caros";
                var texto = $"Compra #{subiram[0].Comparacao!.Ultima.Numero}, {fornecedor.Nome}, contra a média das compras anteriores: {string.Join(", ", itens)}.";
                await avisos.PublicarAsync(
                    organization,
                    new PedidoDeAviso(TiposDoAviso.PrecoDeCompraSubiu, Fato(evento.CompraId), organization.UnitId, titulo, texto.Length <= MaximoDoTexto ? texto : texto[..(MaximoDoTexto - 3)] + "...", Link),
                    ct);
            },
            cancellationToken);
    }

    /// <summary>The purchase was reversed: its notice leaves the center.</summary>
    public Task EncerrarAsync(OrganizationContext organization, CompraEstornada evento, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        ArgumentNullException.ThrowIfNull(evento);
        return unitOfWork.ExecuteAsync(organization, ct => avisos.EncerrarAsync(organization, TiposDoAviso.PrecoDeCompraSubiu, Fato(evento.CompraId), ct), cancellationToken);
    }

    private static string Fato(Guid compraId) => $"compra:{compraId:D}";

    private static string Percentual(decimal variacao) => Math.Round(variacao, 1, MidpointRounding.AwayFromZero).ToString("0.#", CultureInfo.InvariantCulture).Replace('.', ',') + "%";

    private async Task<int> LimiteAsync(OrganizationContext org, DateTimeOffset agora, CancellationToken ct) =>
        (int)(await settings.ResolveAsync(ComprasSettings.AumentoPercentual, org.OrganizationId, org.UnitId, agora, ct)).AsInteger();

    private async Task<List<PrecoComparado>> CompararAsync(OrganizationContext org, IReadOnlyList<PrecoDaCompra> compras, CancellationToken ct)
    {
        var nomes = (await fornecedores.ListarAsync(org.OrganizationId, ct)).Where(f => f.Ativo).ToDictionary(f => f.Id, f => f.Nome);
        var catalogo = await insumos.TodosAsync(org, ct);
        return [.. compras
            .Where(c => nomes.ContainsKey(c.FornecedorId))
            .GroupBy(c => (c.InsumoId, c.FornecedorId))
            .Select(g => (g.Key, Comparacao: RegrasDePreco.Comparar(g)))
            .Where(p => p.Comparacao is not null)
            .Select(p => new PrecoComparado(catalogo[p.Key.InsumoId], nomes[p.Key.FornecedorId], p.Comparacao!))];
    }
}
