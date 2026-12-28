using Flow4Tech.Estoque.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Events;
using Flow4Tech.Kernel.Plataforma;
using Flow4Tech.Kernel.Settings;
using Flow4Tech.Notificacoes.Application;

namespace Flow4Tech.Estoque.Application;

[SettingsCatalog]
public static class AvisoDeMargemSettings
{
    public static readonly SettingDefinition VariacaoMinima = new(
        "margem.variacao-minima-percentual",
        SettingType.Inteiro,
        "3",
        SettingLayers.OrganizacaoEUnidade,
        "Aviso de lucro baixo: ignora mudanças de custo de um insumo de até esta porcentagem.")
    {
        Minimum = 0,
        Maximum = 100,
    };
}

/// <summary>
/// Something other than a movement or the menu changed what products leave, in every unit: a recipe, a target, an item that started or stopped being counted. It only says WHICH products to look at
/// (<paramref name="ProdutoIds"/> null: all of them); who hears it reads everything as it is now, so order and repetition do not matter.
/// </summary>
public sealed record MargemAReavaliar(Guid EventId, IReadOnlyList<Guid>? ProdutoIds = null) : IDomainEvent
{
    public const string Type = "estoque.margem-a-reavaliar";

    public string EventType => Type;
}

/// <summary>Port: what the watch of a unit remembers between two evaluations. Runs inside a unit of work (RLS filters).</summary>
public interface IMonitorDeMargemStore
{
    /// <summary>One evaluation of the unit at a time, until the unit of work ends.</summary>
    Task TravarAsync(Guid organizationId, Guid unitId, CancellationToken cancellationToken);

    /// <summary>The target of the house every product of the unit was last judged with; null when that never happened.</summary>
    Task<int?> AlvoDaCasaJulgadoAsync(Guid organizationId, Guid unitId, CancellationToken cancellationToken);

    Task GravarAlvoDaCasaJulgadoAsync(Guid organizationId, Guid unitId, int percentual, CancellationToken cancellationToken);

    /// <summary>What the unit holds of one item now, and the cost its products were last judged with (null: judge them whatever the change).</summary>
    Task<(EstoqueDoInsumo Atual, decimal? Referencia)> CustoDoInsumoAsync(Guid organizationId, Guid unitId, Guid insumoId, CancellationToken cancellationToken);

    /// <summary>The cost of one base unit, by item.</summary>
    Task GravarReferenciasAsync(Guid organizationId, Guid unitId, IReadOnlyDictionary<Guid, decimal> custos, CancellationToken cancellationToken);

    Task EsquecerReferenciasAsync(Guid organizationId, Guid unitId, IReadOnlyCollection<Guid> insumos, CancellationToken cancellationToken);

    /// <summary>The products in a fall.</summary>
    Task<IReadOnlySet<Guid>> QuedasAsync(Guid organizationId, Guid unitId, CancellationToken cancellationToken);

    Task MudarQuedasAsync(Guid organizationId, Guid unitId, IReadOnlyCollection<Guid> abrir, IReadOnlyCollection<Guid> fechar, DateTimeOffset now, CancellationToken cancellationToken);
}

/// <summary>
/// Tells who sees the margin that products started to leave less than their target (F4-0357): ONE notice per unit with how many, told again only when another product falls, and gone when all of them are back. It runs
/// from the outbox, never in the transaction of the sale or of the purchase, and reads everything as it is now under a lock per unit, so a late, repeated or reordered event ends in the same place. A unit with the area
/// switched off is not judged; the first event after it is switched on judges every product.
/// </summary>
public sealed class AvisosDeMargem(
    IUnitOfWork unitOfWork,
    IMonitorDeMargemStore store,
    CalculoDeMargem calculo,
    IMovimentoStore movimentos,
    ISettings settings,
    IAvisos avisos,
    IFuncionalidades funcionalidades,
    IClock clock)
{
    /// <summary>The key of the area in the platform's catalog.</summary>
    public const string Area = "margem";

    public const string Link = "/salao/cardapio?aba=lucro";

    public const string Titulo = "Lucro abaixo do alvo";

    /// <summary>
    /// After a movement of one item in <paramref name="unidade"/>: nothing more than one short read unless its cost moved beyond <see cref="AvisoDeMargemSettings.VariacaoMinima"/> since its products were last judged.
    /// </summary>
    public Task AposMovimentoAsync(OrganizationContext unidade, Guid insumoId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(unidade);
        var (org, unit) = (unidade.OrganizationId, unidade.UnitId);
        return NaUnidadeAsync(
            unidade,
            async ct =>
            {
                var (atual, referencia) = await store.CustoDoInsumoAsync(org, unit, insumoId, ct);
                var limite = (int)(await settings.ResolveAsync(AvisoDeMargemSettings.VariacaoMinima, org, unit, clock.UtcNow, ct)).AsInteger();
                if (RegrasDeMargem.CustoMudou(referencia, atual, limite))
                {
                    var foto = await calculo.LerAsync(org, unit, ct);
                    await JulgarAsync(unidade, foto, produto => foto.Consumos.GetValueOrDefault(produto)?.ContainsKey(insumoId) == true, ct);
                    await GravarReferenciasAsync(unidade, foto, insumo => insumo == insumoId, ct);
                }
            },
            cancellationToken);
    }

    /// <summary>After a price, a recipe or a target changed. <paramref name="produtos"/> null: every product of the unit.</summary>
    public Task ReavaliarAsync(OrganizationContext unidade, IReadOnlyCollection<Guid>? produtos, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(unidade);
        return NaUnidadeAsync(
            unidade,
            async ct => await JulgarAsync(unidade, await calculo.LerAsync(unidade.OrganizationId, unidade.UnitId, ct), produto => produtos?.Contains(produto) ?? true, ct),
            cancellationToken);
    }

    /// <summary>The units with something to watch, always in the same order: one that never had stock knows no cost.</summary>
    public async Task<IReadOnlyList<Guid>> UnidadesAsync(OrganizationContext organization, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        return [.. (await unitOfWork.ExecuteAsync(organization, ct => movimentos.UnidadesComMovimentoAsync(organization.OrganizationId, ct), cancellationToken)).Order()];
    }

    /// <summary>
    /// Opens the evaluation of one unit. The house's target is a layered setting, which may be scheduled or inherited and announces nothing: when it is not the one the unit was last judged with (or the unit never was),
    /// everything is judged again and <paramref name="avaliar"/> has nothing left to do.
    /// </summary>
    private async Task NaUnidadeAsync(OrganizationContext unidade, Func<CancellationToken, Task> avaliar, CancellationToken cancellationToken)
    {
        var (org, unit) = (unidade.OrganizationId, unidade.UnitId);
        if (!(await funcionalidades.LigadasAsync(org, unit, cancellationToken)).Contains(Area))
        {
            return;
        }

        await unitOfWork.ExecuteAsync(
            unidade,
            async ct =>
            {
                // Lock first, read second: of two deliveries at once, the later one sees what the earlier one saw or something newer.
                await store.TravarAsync(org, unit, ct);
                if (await store.AlvoDaCasaJulgadoAsync(org, unit, ct) == await calculo.AlvoDaCasaAsync(org, unit, ct))
                {
                    await avaliar(ct);
                    return true;
                }

                var foto = await calculo.LerAsync(org, unit, ct);
                await GravarReferenciasAsync(unidade, foto, _ => true, ct);
                await JulgarAsync(unidade, foto, _ => true, ct);
                await store.GravarAlvoDaCasaJulgadoAsync(org, unit, foto.Painel.AlvoDaCasa, ct);
                return true;
            },
            cancellationToken);
    }

    /// <summary>Remembers the cost of these items, as the one their products are judged with; one without a known cost keeps what it had.</summary>
    private Task GravarReferenciasAsync(OrganizationContext unidade, FotoDaMargem foto, Func<Guid, bool> quais, CancellationToken ct)
    {
        var custos = foto.Estoque
            .Where(e => quais(e.Key))
            .Select(e => (e.Key, Custo: RegrasDeFicha.CustoDoInsumo(1, e.Value)))
            .Where(e => e.Custo is not null)
            .ToDictionary(e => e.Key, e => e.Custo!.Value);
        return store.GravarReferenciasAsync(unidade.OrganizationId, unidade.UnitId, custos, ct);
    }

    private async Task JulgarAsync(OrganizationContext unidade, FotoDaMargem foto, Func<Guid, bool> quais, CancellationToken ct)
    {
        var (org, unit) = (unidade.OrganizationId, unidade.UnitId);
        var quedas = await store.QuedasAsync(org, unit, ct);
        var julgados = foto.Painel.Produtos.Where(p => quais(p.ProdutoId)).ToList();
        var emQueda = julgados.Where(p => RegrasDeMargem.EmQueda(quedas.Contains(p.ProdutoId), p.Avaliacao.Situacao)).Select(p => p.ProdutoId).ToHashSet();
        var abrir = emQueda.Except(quedas).ToList();

        // A product off the menu is not in the panel, and leaves the falls too.
        var foraDoCardapio = quedas.Except(foto.Painel.Produtos.Select(p => p.ProdutoId));
        var fechar = julgados.Select(p => p.ProdutoId).Where(id => quedas.Contains(id) && !emQueda.Contains(id)).Concat(foraDoCardapio).ToList();
        await store.MudarQuedasAsync(org, unit, abrir, fechar, clock.UtcNow, ct);

        // These products could not be judged for lack of the cost of some item: forgetting its reference makes its return judge them, whatever the size of the change.
        var semCusto = julgados
            .Where(p => p.Avaliacao.Situacao == SituacaoDaMargem.CustoIncompleto)
            .SelectMany(p => foto.Consumos[p.ProdutoId].Keys)
            .Where(insumo => RegrasDeFicha.CustoDoInsumo(1, foto.Estoque.GetValueOrDefault(insumo)) is null)
            .Distinct()
            .ToList();
        await store.EsquecerReferenciasAsync(org, unit, semCusto, ct);

        await AvisarAsync(unidade, foto, [.. quedas.Except(fechar), .. abrir], abrir.Count > 0, fechar.Count > 0, ct);
    }

    private async Task AvisarAsync(OrganizationContext unidade, FotoDaMargem foto, IReadOnlyList<Guid> quedas, bool caiuOutro, bool voltouAlgum, CancellationToken ct)
    {
        var fato = $"margem:{unidade.UnitId:D}";
        if (quedas.Count == 0)
        {
            if (voltouAlgum)
            {
                await avisos.EncerrarAsync(unidade, TiposDoAviso.ProdutoAbaixoDaMargem, fato, ct);
            }

            return;
        }

        var texto = quedas.Count == 1
            ? $"{foto.Painel.Produtos.Single(p => p.ProdutoId == quedas[0]).Nome} passou a dar pouco lucro."
            : $"{quedas.Count} produtos passaram a dar pouco lucro.";
        if (caiuOutro)
        {
            // Ended first, so that it comes back as new to who had already read it.
            await avisos.EncerrarAsync(unidade, TiposDoAviso.ProdutoAbaixoDaMargem, fato, ct);
            await avisos.PublicarAsync(unidade, new PedidoDeAviso(TiposDoAviso.ProdutoAbaixoDaMargem, fato, unidade.UnitId, Titulo, texto, Link, PodeRepetir: true), ct);
        }
        else if (voltouAlgum)
        {
            await avisos.AtualizarTextoAsync(unidade, TiposDoAviso.ProdutoAbaixoDaMargem, fato, texto, ct);
        }
    }
}
