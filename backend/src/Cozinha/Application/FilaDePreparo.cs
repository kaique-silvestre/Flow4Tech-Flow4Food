using Flow4Tech.Cardapio.Application;
using Flow4Tech.Comandas.Application;
using Flow4Tech.Cozinha.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Settings;

namespace Flow4Tech.Cozinha.Application;

/// <summary>An item to store in the kitchen. <c>PracaId</c> null with <c>Passa</c>: the unit has no station, and the order shows without one.</summary>
public sealed record NovoItemDePreparo(ItemParaPreparo Item, bool Passa, Guid? PracaId);

/// <summary>An item on the queue. <c>Ciente</c> is only set for a cancelled one, <c>Recusa</c> for a refused one.</summary>
public sealed record ItemNaFila(Guid ItemId, Guid PedidoId, Guid ProdutoId, string ProdutoNome, int Quantidade, IReadOnlyList<string> Opcoes, string? Observacao, int? Assento, EtapaDoItem Etapa, DateTimeOffset EtapaEm, bool Alterado, bool? Ciente, Recusa? Recusa);

/// <summary>An order: the items of one round for one station. <c>Versao</c> is the queue version of its last change; <c>ReenviadoEm</c>, the last time it was sent again.</summary>
public sealed record PedidoNaFila(Guid Id, long Versao, Guid ComandaId, Guid RodadaId, Guid? PracaId, DateTimeOffset EnviadoEm, DateTimeOffset? ReenviadoEm, IReadOnlyList<ItemNaFila> Itens);

/// <summary>An order and its version; a client that holds a lower one reloads it.</summary>
public sealed record VersaoDoPedido(Guid PedidoId, long Versao, Guid ComandaId);

/// <summary>The queue at one version: everything up to <c>Versao</c> is in it.</summary>
public sealed record FilaDaUnidade(bool UsaFila, long Versao, int TempoAlvoMinutos, string Etapas, DateTimeOffset Agora, IReadOnlyList<Praca> Pracas, IReadOnlyList<PedidoNaFila> Pedidos, bool TemMais, IReadOnlyDictionary<Guid, ComandaIdentificada> Comandas);

/// <summary>Port: the orders of the kitchen. Runs inside a unit of work (RLS filters; nothing here names the organization in a filter).</summary>
public interface IFilaDePreparoStore
{
    /// <summary>The version of the queue; 0 when the unit never had one.</summary>
    Task<long> VersaoAsync(Guid organizationId, Guid unitId, CancellationToken cancellationToken);

    /// <summary>Locks the queue of the unit until the unit of work ends (creating it) and returns its version: changes of one queue commit one at a time, in the order of their versions.</summary>
    Task<long> TravarAsync(Guid organizationId, Guid unitId, CancellationToken cancellationToken);

    /// <summary>What the kitchen holds of these items, and of every other item of the rounds they are in.</summary>
    Task<IReadOnlyList<ItemNaCozinha>> NaCozinhaAsync(Guid organizationId, IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken);

    /// <summary>Gives the orders of <paramref name="rodadaId"/> to a copy of that round in another comanda, keeping their ids (all their items went together).</summary>
    Task LevarPedidosAsync(Guid organizationId, Guid rodadaId, Guid paraRodadaId, Guid comandaId, long versao, CancellationToken cancellationToken);

    /// <summary>Moves one item to the order of its new round for the same station, creating that order when it is the first. An item that does not pass by a station only changes comanda.</summary>
    Task LevarItemAsync(Guid organizationId, Guid unitId, Guid itemId, Guid rodadaId, Guid comandaId, long versao, CancellationToken cancellationToken);

    Task InserirAsync(Guid organizationId, Guid unitId, Guid comandaId, NovoItemDePreparo novo, long versao, CancellationToken cancellationToken);

    Task AlterarConteudoAsync(Guid organizationId, Guid itemId, int quantidade, string? observacao, long versao, CancellationToken cancellationToken);

    /// <summary>Marks the item cancelled; one already delivered or refused, or that does not pass by a station, asks nobody to acknowledge it.</summary>
    Task CancelarAsync(Guid organizationId, Guid itemId, DateTimeOffset now, long versao, CancellationToken cancellationToken);

    /// <summary>The station saw that the item was cancelled.</summary>
    Task MarcarCienteAsync(Guid organizationId, Guid itemId, long versao, CancellationToken cancellationToken);

    Task RetirarAsync(Guid organizationId, Guid itemId, long versao, CancellationToken cancellationToken);

    /// <summary>Marks every order of the comanda as changed (its table changed, not its items).</summary>
    Task<int> TocarAsync(Guid organizationId, Guid comandaId, long versao, CancellationToken cancellationToken);

    Task GravarVersaoAsync(Guid organizationId, Guid unitId, long versao, CancellationToken cancellationToken);

    /// <summary>The orders with something left to do or to acknowledge, the ones sent again first and then the oldest; of one station when <paramref name="pracaId"/> is given.</summary>
    Task<IReadOnlyList<PedidoNaFila>> NaFilaAsync(Guid organizationId, Guid unitId, Guid? pracaId, int limite, CancellationToken cancellationToken);

    /// <summary>One order of the unit with all its items, on the queue or not: by its id, or the one that holds the item.</summary>
    Task<PedidoNaFila?> AcharPedidoAsync(Guid organizationId, Guid unitId, Guid? pedidoId, Guid? itemId, CancellationToken cancellationToken);

    /// <summary>A transition an action already recorded, or null when its id is new.</summary>
    Task<TransicaoDePreparo?> AcharAcaoAsync(Guid organizationId, Guid acaoId, CancellationToken cancellationToken);

    /// <summary>The order an action already sent again, or null when its id is new.</summary>
    Task<Guid?> AcharReenvioAsync(Guid organizationId, Guid acaoId, CancellationToken cancellationToken);

    /// <summary>Records that the order was sent again and marks it.</summary>
    Task ReenviarAsync(Guid organizationId, Guid unitId, Guid pedidoId, Guid acaoId, Guid usuarioId, DateTimeOffset em, long versao, CancellationToken cancellationToken);

    /// <summary>Records the transitions (all of one order) and moves the items.</summary>
    Task TransitarAsync(Guid organizationId, Guid unitId, IReadOnlyList<TransicaoDePreparo> transicoes, long versao, CancellationToken cancellationToken);

    /// <summary>The orders on the queue, by version alone.</summary>
    Task<IReadOnlyList<VersaoDoPedido>> VersoesNaFilaAsync(Guid organizationId, Guid unitId, Guid? pracaId, int limite, CancellationToken cancellationToken);

    /// <summary>The orders changed after a version, in the order of the changes, also the ones that left the queue.</summary>
    Task<IReadOnlyList<VersaoDoPedido>> MudadosAsync(Guid organizationId, Guid unitId, Guid? pracaId, long depoisDe, CancellationToken cancellationToken);

    /// <summary>The step of every item of the orders on the queue and of these comandas, whatever it is; an item that does not pass by a station is absent.</summary>
    Task<IReadOnlyList<EtapaNoResumo>> EtapasAsync(Guid organizationId, Guid unitId, IReadOnlyCollection<Guid> comandaIds, CancellationToken cancellationToken);
}

/// <summary>
/// The kitchen queue of a unit (ADR 039). Every comanda event leads to the same operation, <see cref="ReconciliarAsync"/>: read the comanda as it is now and bring the kitchen up to it. Nothing depends on
/// which event came, in which order or how many times, so late, repeated and reordered deliveries are all harmless.
/// </summary>
public sealed class FilaDePreparo(IUnitOfWork unitOfWork, IFilaDePreparoStore store, ILeituraParaPreparo comandas, IPracasStore pracas, ICardapioStore cardapio, AvisosDaCozinha avisos, ImpressaoDePreparo impressao, ISettings settings, IClock clock)
{
    public const int LimiteDePedidos = 300;

    /// <summary>
    /// Brings the kitchen up to date with a comanda, inside the caller's transaction. <paramref name="mudouDeLugar"/>: its table changed, which its items do not show. An item is prepared when the unit used
    /// the queue AT THE MOMENT it was sent, so turning the queue on never brings old rounds in, and nothing is written for a unit that never used it.
    /// </summary>
    public async Task ReconciliarAsync(OrganizationContext organization, Guid comandaId, bool mudouDeLugar, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        var (organizationId, unitId) = (organization.OrganizationId, organization.UnitId);
        if (await comandas.DaComandaAsync(organizationId, unitId, comandaId, cancellationToken) is not { } vista)
        {
            return;
        }

        var usava = new Dictionary<DateTimeOffset, bool>();
        foreach (var quando in vista.Itens.Select(i => i.EnviadaEm).Distinct())
        {
            usava[quando] = await UsaFilaAsync(organizationId, unitId, quando, cancellationToken);
        }

        if (!usava.ContainsValue(true) && await store.VersaoAsync(organizationId, unitId, cancellationToken) == 0)
        {
            return;
        }

        // Read again under the lock: another delivery may have worked on this same comanda meanwhile.
        var versao = await store.TravarAsync(organizationId, unitId, cancellationToken) + 1;
        var comanda = (await comandas.DaComandaAsync(organizationId, unitId, comandaId, cancellationToken))!;
        var naCozinha = (await store.NaCozinhaAsync(organizationId, [.. comanda.Itens.Select(i => i.Id)], cancellationToken)).ToDictionary(i => i.Id);
        var itens = comanda.Itens.Select(i => (Item: i, Pedido: new ItemPedido(i.Id, i.RodadaId, i.Quantidade, i.Observacao, i.Cancelado, i.Desfeito), Atual: naCozinha.GetValueOrDefault(i.Id))).ToList();
        var levados = itens.Where(x => x.Atual is not null && ReconciliacaoDePreparo.MudouDeLugar(comandaId, x.Pedido, x.Atual)).Select(x => (x.Pedido, x.Atual!)).ToList();
        var decisoes = itens
            .Select(x => (x.Item, Acao: ReconciliacaoDePreparo.Decidir(x.Pedido, x.Atual)))
            .Where(x => x.Acao != AcaoNoItem.Nada && (x.Acao != AcaoNoItem.Criar || (usava.TryGetValue(x.Item.EnviadaEm, out var usa) && usa)))
            .ToList();

        // Only an item that leaves its order (cancelled, undone or moved) can settle or raise a notice here.
        Guid[] saem = [.. decisoes.Where(d => d.Acao is AcaoNoItem.Cancelar or AcaoNoItem.Retirar).Select(d => d.Item.Id), .. levados.Select(l => l.Pedido.Id)];
        var antes = await PedidosDosItensAsync(organizationId, unitId, saem, cancellationToken);

        await LevarAsync(organizationId, unitId, comanda, naCozinha, levados, versao, cancellationToken);
        await impressao.AoCancelarAsync(organizationId, unitId, comanda, [.. decisoes.Where(d => d.Acao is AcaoNoItem.Cancelar or AcaoNoItem.Retirar).Select(d => d.Item.Id)], cancellationToken);
        var destinos = decisoes.Exists(d => d.Acao == AcaoNoItem.Criar) ? await DestinosAsync(organizationId, unitId, [.. decisoes.Where(d => d.Acao == AcaoNoItem.Criar).Select(d => d.Item.ProdutoId).Distinct()], cancellationToken) : [];
        foreach (var (item, acao) in decisoes)
        {
            switch (acao)
            {
                case AcaoNoItem.Criar:
                    var destino = destinos[item.ProdutoId];
                    await store.InserirAsync(organizationId, unitId, comandaId, new NovoItemDePreparo(item, destino.Tipo != TipoDeDestino.NaoPassa, destino.PracaId), versao, cancellationToken);
                    break;
                case AcaoNoItem.Atualizar:
                    await store.AlterarConteudoAsync(organizationId, item.Id, item.Quantidade, item.Observacao, versao, cancellationToken);
                    break;
                case AcaoNoItem.Cancelar:
                    await store.CancelarAsync(organizationId, item.Id, clock.UtcNow, versao, cancellationToken);
                    break;
                case AcaoNoItem.Retirar:
                    await store.RetirarAsync(organizationId, item.Id, versao, cancellationToken);
                    break;
            }
        }

        if (saem.Length > 0)
        {
            var depois = await PedidosDosItensAsync(organizationId, unitId, saem, cancellationToken);
            foreach (var id in antes.Keys.Where(id => !depois.ContainsKey(id)))
            {
                depois[id] = (await store.AcharPedidoAsync(organizationId, unitId, id, null, cancellationToken))!;
            }

            await avisos.AtualizarAsync(organization, [.. antes.Values], [.. depois.Values], cancellationToken);
        }

        await impressao.AoNascerAsync(organizationId, unitId, comanda, [.. decisoes.Where(d => d.Acao == AcaoNoItem.Criar).Select(d => d.Item.Id)], cancellationToken);
        var tocados = mudouDeLugar ? await store.TocarAsync(organizationId, comandaId, versao, cancellationToken) : 0;
        if (decisoes.Count > 0 || levados.Count > 0 || tocados > 0)
        {
            await store.GravarVersaoAsync(organizationId, unitId, versao, cancellationToken);
        }
    }

    /// <summary>The queue of the active unit, without any money. A unit that does not use it answers so, with whatever is still left from when it did.</summary>
    public Task<FilaDaUnidade> LerAsync(IRequestContext request, Guid? pracaId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (org, unit) = (request.Organization.OrganizationId, request.Organization.UnitId);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var agora = clock.UtcNow;

                // The version first: a change that commits while the rest is read is then told again by the stream, never lost.
                var versao = await store.VersaoAsync(org, unit, ct);
                var pedidos = await store.NaFilaAsync(org, unit, pracaId, LimiteDePedidos + 1, ct);
                var nomes = (await comandas.IdentificarAsync(org, unit, [.. pedidos.Select(p => p.ComandaId).Distinct()], ct)).ToDictionary(c => c.Id);
                var daUnidade = await pracas.DaUnidadeAsync(org, unit, ct);
                var emUso = pedidos.Select(p => p.PracaId).OfType<Guid>().Concat(daUnidade.Ativas).ToHashSet();
                return new FilaDaUnidade(
                    await UsaFilaAsync(org, unit, agora, ct),
                    versao,
                    (int)(await settings.ResolveAsync(CozinhaSettings.TempoAlvoMinutos, org, unit, agora, ct)).AsInteger(),
                    (await settings.ResolveAsync(CozinhaSettings.Etapas, org, unit, agora, ct)).Value,
                    agora,
                    [.. (await pracas.ListarAsync(org, ct)).Where(p => emUso.Contains(p.Id))],
                    [.. pedidos.Take(LimiteDePedidos).Where(p => nomes.ContainsKey(p.ComandaId))],
                    pedidos.Count > LimiteDePedidos,
                    nomes);
            },
            cancellationToken);
    }

    /// <summary>What a stream starts from: the version of the queue and the orders on it.</summary>
    public Task<(long Versao, IReadOnlyList<VersaoDoPedido> Pedidos)> AbrirFluxoAsync(IRequestContext request, Guid? pracaId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (org, unit) = (request.Organization.OrganizationId, request.Organization.UnitId);
        return unitOfWork.ExecuteAsync(request, async ct => (await store.VersaoAsync(org, unit, ct), await store.VersoesNaFilaAsync(org, unit, pracaId, LimiteDePedidos, ct)), cancellationToken);
    }

    /// <summary>What changed after a version. Versions commit in order (the queue is locked while it changes), so the last one read is a safe place to go on from.</summary>
    public Task<IReadOnlyList<VersaoDoPedido>> MudadosAsync(IRequestContext request, Guid? pracaId, long depoisDe, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(request, ct => store.MudadosAsync(request.Organization.OrganizationId, request.Organization.UnitId, pracaId, depoisDe, ct), cancellationToken);
    }

    /// <summary>A transfer moves items to a copy of their round. When a whole round went together its orders go with their ids; otherwise each item changes orders.</summary>
    private async Task LevarAsync(Guid org, Guid unit, ComandaParaPreparo comanda, Dictionary<Guid, ItemNaCozinha> naCozinha, List<(ItemPedido Pedido, ItemNaCozinha Atual)> levados, long versao, CancellationToken ct)
    {
        var comPedidos = naCozinha.Values.Select(i => i.RodadaId).OfType<Guid>().ToHashSet();
        foreach (var grupo in levados.GroupBy(m => (De: m.Atual.RodadaId, Para: m.Pedido.RodadaId)))
        {
            var foram = grupo.Select(m => m.Pedido.Id).ToHashSet();
            if (comPedidos.Add(grupo.Key.Para) && grupo.Key.De is { } de && naCozinha.Values.Where(i => i.RodadaId == de).All(i => foram.Contains(i.Id)))
            {
                await store.LevarPedidosAsync(org, de, grupo.Key.Para, comanda.Id, versao, ct);
                continue;
            }

            foreach (var item in foram)
            {
                await store.LevarItemAsync(org, unit, item, grupo.Key.Para, comanda.Id, versao, ct);
            }
        }
    }

    private async Task<Dictionary<Guid, PedidoNaFila>> PedidosDosItensAsync(Guid org, Guid unit, IReadOnlyList<Guid> itens, CancellationToken ct)
    {
        var pedidos = new Dictionary<Guid, PedidoNaFila>();
        foreach (var item in itens)
        {
            if (!pedidos.Values.Any(p => p.Itens.Any(i => i.ItemId == item)) && await store.AcharPedidoAsync(org, unit, null, item, ct) is { } pedido)
            {
                pedidos[pedido.Id] = pedido;
            }
        }

        return pedidos;
    }

    private async Task<bool> UsaFilaAsync(Guid org, Guid unit, DateTimeOffset quando, CancellationToken ct) => (await settings.ResolveAsync(CozinhaSettings.FilaDePreparo, org, unit, quando, ct)).AsBoolean();

    private async Task<Dictionary<Guid, DestinoResolvido>> DestinosAsync(Guid org, Guid unit, IReadOnlyList<Guid> produtoIds, CancellationToken ct)
    {
        var pais = (await cardapio.ListarCategoriasAsync(org, ct)).ToDictionary(c => c.Id, c => c.CategoriaPaiId);
        var categoriaDe = new Dictionary<Guid, Guid?>();
        foreach (var id in produtoIds)
        {
            categoriaDe[id] = (await cardapio.AcharProdutoAsync(org, unit, id, ct))?.CategoriaId;
        }

        var categorias = categoriaDe.Values.OfType<Guid>().Distinct().ToList();
        var alvos = categorias.Concat(categorias.Select(c => pais.GetValueOrDefault(c)).OfType<Guid>()).Distinct().Select(c => new AlvoDoDestino(c, true));
        var definidos = await pracas.DestinosAsync(org, [.. produtoIds.Select(p => new AlvoDoDestino(p, false)), .. alvos], ct);
        var unidade = await pracas.DaUnidadeAsync(org, unit, ct);
        DestinoDefinido? Da(Guid? categoria) => categoria is { } c ? definidos.GetValueOrDefault(new AlvoDoDestino(c, true)) : null;
        return produtoIds.ToDictionary(
            p => p,
            p => RegrasDePraca.Resolver(definidos.GetValueOrDefault(new AlvoDoDestino(p, false)), Da(categoriaDe[p]), Da(categoriaDe[p] is { } c ? pais.GetValueOrDefault(c) : null), unidade));
    }
}
