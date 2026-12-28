using System.Text.Json.Nodes;
using Flow4Tech.Cardapio.Application;
using Flow4Tech.Estoque.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Kernel.Authorization;
using Flow4Tech.Kernel.Settings;

namespace Flow4Tech.Estoque.Application;

[PermissionCatalog]
public static class FichaPermissions
{
    public const string Ver = "cardapio:ficha-ver";

    public const string Editar = "cardapio:ficha-editar";

    /// <summary>See the cost and margin of recipes (sensitive).</summary>
    public const string VerCusto = "cardapio:custo-ver";

    /// <summary>Bring the recipes of the old system by spreadsheet (F4-0253); the import also asks <see cref="Editar"/>.</summary>
    public const string Importar = "cardapio:ficha-importar";
}

[AuditCatalog]
public static class FichaAuditActions
{
    public const string Alterar = "ficha:alterar";

    public const string Remover = "ficha:remover";

    public const string Importar = "ficha:importar";

    public const string DesfazerImportacao = "ficha:desfazer-importacao";
}

[SettingsCatalog]
public static class FichaSettings
{
    public static readonly SettingDefinition MargemMinima = new(
        "estoque.margem-minima",
        SettingType.Inteiro,
        "30",
        SettingLayers.OrganizacaoEUnidade,
        "Margem-alvo da casa (%): abaixo dela o produto é avisado como de margem baixa. Vale para o que não tem alvo próprio nem da categoria.")
    {
        Minimum = 0,
        Maximum = 99,
    };
}

[SettingsCatalog]
public static class ReservaSettings
{
    /// <summary>Off (the default): selling goes on and the available stock may go negative.</summary>
    public static readonly SettingDefinition BloquearSemEstoque = new(
        "estoque.bloquear-sem-estoque",
        SettingType.Booleano,
        "false",
        SettingLayers.OrganizacaoEUnidade,
        "Recusa o lançamento quando falta estoque disponível para a ficha do item.");
}

/// <summary>Port: the recipes of the current organization. Runs inside a unit of work (RLS filters).</summary>
public interface IFichaStore
{
    /// <summary>
    /// Makes the writers of the organization's recipes take turns, so two saves cannot close a cycle together. It never queues: it tries for a short while (about a second) and answers false when sales in flight
    /// (shared holders) or another writer still hold the lock, so a waiting writer never makes the launches behind it wait (the salão has priority over management). Held until the unit of work ends.
    /// </summary>
    Task<bool> TravarAsync(Guid organizationId, CancellationToken cancellationToken);

    /// <summary>All recipes with their lines; sub-recipes by name.</summary>
    Task<IReadOnlyList<Ficha>> ListarAsync(Guid organizationId, CancellationToken cancellationToken);

    /// <summary>A sub-recipe name, ignoring case and accents.</summary>
    Task<bool> NomeEmUsoAsync(Guid organizationId, string nome, Guid exceto, CancellationToken cancellationToken);

    /// <summary>Inserts or replaces the recipes and their lines, in a few statements however many there are.</summary>
    Task GravarVariasAsync(Guid organizationId, IReadOnlyList<Ficha> fichas, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Removes the recipes and keeps the last version of each, so a recipe created again for the same target goes on from there instead of starting over (F4-0270).</summary>
    Task RemoverVariasAsync(Guid organizationId, IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>The last version of each of these targets whose recipe was removed; a target never removed is absent.</summary>
    Task<IReadOnlyDictionary<Guid, int>> VersoesRemovidasAsync(Guid organizationId, IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>Shared mode of the same lock: a sale reads the recipes while holding it until its commit, so an import or an undo (exclusive) waits for the sales in flight and no sale freezes a recipe the undo has not seen.</summary>
    Task TravarParaVendaAsync(Guid organizationId, CancellationToken cancellationToken);
}

/// <summary>What one product takes per portion, item by item (base unit): the recipe an import wrote.</summary>
public sealed record ReceitaDoProduto(Guid ProdutoId, IReadOnlyDictionary<Guid, decimal> Consumos);

/// <summary>Port owned by Estoque, implemented by the module that holds the sales: which products were sold with their recipe frozen on the line.</summary>
public interface IVendasDeFichas
{
    /// <summary>The products among <paramref name="receitas"/> with a launched line whose frozen consumption covers that recipe (every item at least the quantity times the line's portions): the line used it.</summary>
    Task<IReadOnlyCollection<Guid>> ProdutosVendidosComAsync(Guid organizationId, IReadOnlyCollection<ReceitaDoProduto> receitas, CancellationToken cancellationToken);
}

/// <summary>No lines removes the recipe. <paramref name="Versao"/> is the one read; 0 when there was none. Name and unit only for a sub-recipe.</summary>
public sealed record DadosDaFicha(string? Nome, string? Unidade, decimal Rendimento, int Versao, IReadOnlyList<Componente> Itens);

public enum ResultadoDaFicha
{
    Ok,
    Removida,
    NaoEncontrado,
    Invalido,
    Ciclo,
    NomeEmUso,
    ReceitaEmUso,
    VersaoDesatualizada,

    /// <summary>The recipes lock stayed busy (sales in flight or another writer): nothing was written, try again.</summary>
    Ocupado,
}

/// <summary>One product recipe of a batch: its id, the version read (0 when it had none) and its lines (none removes it).</summary>
public sealed record FichaDeProduto(Guid ProdutoId, int Versao, IReadOnlyList<Componente> Itens);

/// <summary><paramref name="Versoes"/> are the new versions in the order given (0 for a removed one).</summary>
public sealed record RespostaDoLote(ResultadoDaFicha Resultado, int? Posicao = null, IReadOnlyList<int>? Versoes = null);

public sealed record RespostaDaFicha(ResultadoDaFicha Resultado, Guid Id = default, int Versao = 0);

/// <summary>
/// A recipe with what it means in the unit. The costs (<paramref name="Custo"/>, <paramref name="CustoDasLinhas"/>, <paramref name="Margem"/>) are null without the permission; a sub-recipe shows the
/// cost of its whole yield and no production.
/// </summary>
public sealed record FichaNaUnidade(Ficha Ficha, int? Producao, CustoDaFicha? Custo, IReadOnlyList<long>? CustoDasLinhas, decimal? Margem, bool? MargemBaixa);

public sealed record InsumoParaFicha(Insumo Insumo, decimal Disponivel);

public sealed record PainelDeFichas(IReadOnlyList<FichaNaUnidade> Fichas, IReadOnlyList<InsumoParaFicha> Insumos);

public sealed record ProducaoDoProduto(Guid ProdutoId, int? Quantidade);

/// <summary>A product being sold, with the options chosen.</summary>
public sealed record ItemVendido(Guid ProdutoId, IReadOnlyList<Guid> OpcaoIds, int Quantidade);

/// <summary><paramref name="Quantidade"/> in the item's base unit, six decimals. Only a controlled item is reserved.</summary>
public sealed record ConsumoDeInsumo(Guid InsumoId, decimal Quantidade, bool ControlaEstoque);

/// <summary>What one sold item takes and costs now: what the comanda freezes. <paramref name="TemFicha"/> false: nothing to take.</summary>
public sealed record ConsumoDaVenda(bool TemFicha, IReadOnlyList<ConsumoDeInsumo> Consumos, long CustoCentavos, bool CustoCompleto);

/// <summary>Recipes, and what they say about cost and production. Who may call is the route's job; each change and its audit record are ONE unit of work.</summary>
public sealed class GestaoDeFichas(
    IUnitOfWork unitOfWork,
    IFichaStore store,
    IInsumoStore insumos,
    ICardapioStore cardapio,
    IOpcoesStore opcoes,
    IAuditLog audit,
    IPermissaoDoEstoque permissoes,
    ISettings settings,
    IMargemStore margens,
    DisponibilidadeDosProdutos disponibilidade,
    IEventosDoEstoque eventos,
    IClock clock)
{
    public Task<PainelDeFichas> PainelAsync(IRequestContext request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var (org, unit) = (request.Organization.OrganizationId, request.Organization.UnitId);
                var fichas = (await store.ListarAsync(org, ct)).ToDictionary(f => f.Id);
                var (lista, estoque) = await EstoqueAsync(org, unit, ct);
                var veCusto = await permissoes.PodeAsync(request, FichaPermissions.VerCusto, ct);
                var (precos, alvos) = veCusto ? await PrecosEAlvosAsync(org, unit, ct) : ([], []);
                return new PainelDeFichas(
                    [.. fichas.Values.Select(f => NaUnidade(f, fichas, estoque, veCusto, precos, alvos))],
                    [.. lista.Select(i => new InsumoParaFicha(i, estoque[i.Id].Quantidade - estoque[i.Id].Reservado))]);
            },
            cancellationToken);
    }

    /// <summary>Only products with a recipe; the others are "sem ficha".</summary>
    public Task<IReadOnlyList<ProducaoDoProduto>> ProducaoAsync(IRequestContext request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync<IReadOnlyList<ProducaoDoProduto>>(
            request,
            async ct =>
            {
                var org = request.Organization.OrganizationId;
                var fichas = (await store.ListarAsync(org, ct)).ToDictionary(f => f.Id);
                var (_, estoque) = await EstoqueAsync(org, request.Organization.UnitId, ct);
                return [.. fichas.Values
                    .Where(f => f.Tipo == TiposDeFicha.Produto)
                    .Select(f => new ProducaoDoProduto(f.Id, RegrasDeFicha.Producao(RegrasDeFicha.Explodir(f, fichas), estoque)))];
            },
            cancellationToken);
    }

    public Task<bool> ProdutoExisteAsync(IRequestContext request, Guid produtoId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct => await cardapio.AcharProdutoAsync(request.Organization.OrganizationId, request.Organization.UnitId, produtoId, ct) is not null,
            cancellationToken);
    }

    /// <summary>One answer per item, in the order given, at the session's unit. No permission is checked and nothing is written: that is the caller's (the sale's) job.</summary>
    public Task<IReadOnlyList<ConsumoDaVenda>> ConsumosAsync(IRequestContext request, IReadOnlyList<ItemVendido> itens, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(itens);
        return unitOfWork.ExecuteAsync<IReadOnlyList<ConsumoDaVenda>>(
            request,
            async ct =>
            {
                var org = request.Organization.OrganizationId;
                await store.TravarParaVendaAsync(org, ct);
                var fichas = (await store.ListarAsync(org, ct)).ToDictionary(f => f.Id);
                var (_, estoque) = await EstoqueAsync(org, request.Organization.UnitId, ct);
                return [.. itens.Select(item => Consumo(item, fichas, estoque))];
            },
            cancellationToken);
    }

    /// <summary>
    /// Many product recipes in ONE unit of work, with the same rules as <see cref="SalvarAsync"/> (version, validity, known items, cycles, quantity limit, in use) applied to every one BEFORE anything is written:
    /// one stale or invalid recipe refuses the whole set and writes nothing. The recipes, their lines and the menu availability are written in a few statements however many there are. No audit record
    /// per recipe: the caller (the import) records what changed. No lines removes the recipe. <see cref="RespostaDoLote.Posicao"/> is the index of the one that refused.
    /// </summary>
    public Task<RespostaDoLote> SalvarProdutosAsync(IRequestContext request, IReadOnlyList<FichaDeProduto> produtos, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(produtos);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var org = request.Organization.OrganizationId;
                var vistos = new HashSet<Guid>();
                for (var posicao = 0; posicao < produtos.Count; posicao++)
                {
                    // The same product twice has no single answer (and would collide in the upsert): refused as invalid, naming the repeat.
                    if (!vistos.Add(produtos[posicao].ProdutoId))
                    {
                        return new RespostaDoLote(ResultadoDaFicha.Invalido, posicao);
                    }
                }

                if (!await store.TravarAsync(org, ct))
                {
                    return new RespostaDoLote(ResultadoDaFicha.Ocupado);
                }

                var fichas = (await store.ListarAsync(org, ct)).ToDictionary(f => f.Id);
                var removidasAntes = await store.VersoesRemovidasAsync(org, [.. produtos.Select(p => p.ProdutoId)], ct);
                var existentes = (await cardapio.ListarProdutosAsync(org, request.Organization.UnitId, true, ct)).Select(p => p.Id).ToHashSet();
                var conhecidos = (await insumos.ListarAsync(org, ct)).Select(i => i.Id).ToHashSet();
                var novas = new List<Ficha>();
                var removidas = new List<Ficha>();
                for (var posicao = 0; posicao < produtos.Count; posicao++)
                {
                    var (id, versao, itens) = produtos[posicao];
                    var atual = fichas.GetValueOrDefault(id) is { Tipo: TiposDeFicha.Produto } achada ? achada : null;
                    if (!existentes.Contains(id))
                    {
                        return new RespostaDoLote(ResultadoDaFicha.NaoEncontrado, posicao);
                    }

                    if (versao != (atual?.Versao ?? 0))
                    {
                        return new RespostaDoLote(ResultadoDaFicha.VersaoDesatualizada, posicao);
                    }

                    if (itens.Count == 0)
                    {
                        if (atual is not null)
                        {
                            removidas.Add(atual);
                        }

                        continue;
                    }

                    var nova = new Ficha(id, TiposDeFicha.Produto, null, null, 1, Math.Max(versao, removidasAntes.GetValueOrDefault(id)) + 1, itens);
                    if (!RegrasDeFicha.Valida(nova.Rendimento, itens) || !ReferenciasConhecidas(nova, false, conhecidos, fichas))
                    {
                        return new RespostaDoLote(ResultadoDaFicha.Invalido, posicao);
                    }

                    novas.Add(nova);
                }

                foreach (var removida in removidas)
                {
                    if (EmUsoPorOutra(removida, fichas))
                    {
                        return new RespostaDoLote(ResultadoDaFicha.ReceitaEmUso, produtos.ToList().FindIndex(p => p.ProdutoId == removida.Id));
                    }

                    _ = fichas.Remove(removida.Id);
                }

                foreach (var nova in novas)
                {
                    fichas[nova.Id] = nova;
                }

                if (ConjuntoInvalido(fichas) is { } recusa)
                {
                    return new RespostaDoLote(recusa);
                }

                if (novas.Count > 0)
                {
                    await store.GravarVariasAsync(org, novas, clock.UtcNow, ct);
                }

                if (removidas.Count > 0)
                {
                    await store.RemoverVariasAsync(org, [.. removidas.Select(f => f.Id)], ct);
                }

                await RevisarCardapioAsync(request.Organization, [.. novas, .. removidas], ct);
                return new RespostaDoLote(ResultadoDaFicha.Ok, Versoes: [.. produtos.Select(p => p.Itens.Count == 0 ? 0 : novas.Single(n => n.Id == p.ProdutoId).Versao)]);
            },
            cancellationToken);
    }

    /// <summary><paramref name="id"/> is the product's or the option's; for a sub-recipe, its own, or null to create one.</summary>
    public Task<RespostaDaFicha> SalvarAsync(IRequestContext request, string tipo, Guid? id, DadosDaFicha dados, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(dados);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var org = request.Organization.OrganizationId;
                if (!await store.TravarAsync(org, ct))
                {
                    return new RespostaDaFicha(ResultadoDaFicha.Ocupado);
                }

                var fichas = (await store.ListarAsync(org, ct)).ToDictionary(f => f.Id);
                var atual = id is { } existente && fichas.GetValueOrDefault(existente) is { } achada && achada.Tipo == tipo ? achada : null;
                var existe = tipo switch
                {
                    TiposDeFicha.Produto => await cardapio.AcharProdutoAsync(org, request.Organization.UnitId, id!.Value, ct) is not null,
                    TiposDeFicha.Opcao => (await opcoes.ListarGruposAsync(org, true, ct)).Any(g => g.Opcoes.Any(o => o.Id == id)),
                    _ => id is null || atual is not null,
                };
                if (!existe)
                {
                    return new RespostaDaFicha(ResultadoDaFicha.NaoEncontrado);
                }

                if (dados.Versao != (atual?.Versao ?? 0))
                {
                    return new RespostaDaFicha(ResultadoDaFicha.VersaoDesatualizada);
                }

                if (dados.Itens.Count == 0)
                {
                    return await RemoverAsync(request, atual, fichas, ct);
                }

                var receita = tipo == TiposDeFicha.Receita;
                var nome = receita ? RegrasDeInsumo.Nome(dados.Nome) : null;
                var unidade = receita ? dados.Unidade : null;
                if ((receita && (nome is null || !RegrasDeInsumo.UnidadeValida(unidade))) || !RegrasDeFicha.Valida(dados.Rendimento, dados.Itens))
                {
                    return new RespostaDaFicha(ResultadoDaFicha.Invalido);
                }

                var alvo = id ?? EntityId.New().Value;
                var anterior = id is null ? 0 : (await store.VersoesRemovidasAsync(org, [alvo], ct)).GetValueOrDefault(alvo);
                var nova = new Ficha(alvo, tipo, nome, unidade, dados.Rendimento, Math.Max(dados.Versao, anterior) + 1, dados.Itens);
                var conhecidos = (await insumos.ListarAsync(org, ct)).Select(i => i.Id).ToHashSet();
                if (!ReferenciasConhecidas(nova, receita, conhecidos, fichas))
                {
                    return new RespostaDaFicha(ResultadoDaFicha.Invalido);
                }

                fichas[nova.Id] = nova;
                if (ConjuntoInvalido(fichas) is { } recusa)
                {
                    return new RespostaDaFicha(recusa);
                }

                if (nome is not null && await store.NomeEmUsoAsync(org, nome, nova.Id, ct))
                {
                    return new RespostaDaFicha(ResultadoDaFicha.NomeEmUso);
                }

                await GravarERevisarAsync(request.Organization, [nova], ct);
                await RegistrarAsync(request, FichaAuditActions.Alterar, nova.Id, atual, nova, ct);
                return new RespostaDaFicha(ResultadoDaFicha.Ok, nova.Id, nova.Versao);
            },
            cancellationToken);
    }

    private static ConsumoDaVenda Consumo(ItemVendido item, Dictionary<Guid, Ficha> fichas, Dictionary<Guid, EstoqueDoInsumo> estoque)
    {
        var total = new Dictionary<Guid, decimal>();
        var temFicha = false;
        foreach (var id in item.OpcaoIds.Prepend(item.ProdutoId))
        {
            if (!fichas.TryGetValue(id, out var ficha))
            {
                continue;
            }

            temFicha = true;
            foreach (var (insumo, quantidade) in RegrasDeFicha.Explodir(ficha, fichas))
            {
                total[insumo] = total.GetValueOrDefault(insumo) + (quantidade * item.Quantidade);
            }
        }

        var consumos = total
            .Select(c => new ConsumoDeInsumo(c.Key, Math.Round(c.Value, 6, MidpointRounding.AwayFromZero), estoque[c.Key].Controla))
            .Where(c => c.Quantidade > 0)
            .ToList();
        var custo = RegrasDeFicha.Custo(total, estoque);
        return new ConsumoDaVenda(temFicha, consumos, custo.Centavos, custo.Completo);
    }

    /// <summary>No recipe may take more of an item than one stock movement holds (nested yields multiply).</summary>
    private static bool CabeNoEstoque(Dictionary<Guid, Ficha> fichas)
    {
        try
        {
            return fichas.Values.All(f => RegrasDeFicha.Explodir(f, fichas).Values.All(q => q <= LivroDeEstoque.MaximoPorMovimento));
        }
        catch (OverflowException)
        {
            return false;
        }
    }

    private static FichaNaUnidade NaUnidade(Ficha ficha, Dictionary<Guid, Ficha> fichas, Dictionary<Guid, EstoqueDoInsumo> estoque, bool veCusto, Dictionary<Guid, long> precos, Dictionary<Guid, int> alvos)
    {
        var consumos = RegrasDeFicha.Explodir(ficha, fichas);
        var receita = ficha.Tipo == TiposDeFicha.Receita;
        var producao = receita ? null : RegrasDeFicha.Producao(consumos, estoque);
        if (!veCusto)
        {
            return new FichaNaUnidade(ficha, producao, null, null, null, null);
        }

        // A sub-recipe is costed by what it makes; a product or an option by one portion.
        var vezes = receita ? ficha.Rendimento : 1;
        var custo = RegrasDeFicha.Custo(consumos.ToDictionary(c => c.Key, c => c.Value * vezes), estoque);
        var linhas = ficha.Itens
            .Select(i => ficha with { Id = Guid.Empty, Rendimento = receita ? 1 : ficha.Rendimento, Itens = [i] })
            .Select(linha => RegrasDeFicha.Custo(RegrasDeFicha.Explodir(linha, fichas), estoque).Centavos)
            .ToList();
        var margem = !receita && custo.Completo && precos.TryGetValue(ficha.Id, out var preco) ? RegrasDeFicha.Margem(preco, custo.Centavos) : null;
        return new FichaNaUnidade(ficha, producao, custo, linhas, margem, margem is null ? null : margem < alvos[ficha.Id]);
    }

    private async Task<(IReadOnlyList<Insumo> Lista, Dictionary<Guid, EstoqueDoInsumo> Estoque)> EstoqueAsync(Guid org, Guid unit, CancellationToken ct)
    {
        var lista = await insumos.ListarAsync(org, ct);
        return (lista, EstoqueParaFichas.De(lista, await insumos.SaldosAsync(org, unit, ct)));
    }

    /// <summary>
    /// The price of each product in the unit (a timed promotion is not counted) and of each option, and the target margin each is measured against (F4-0356), the same of the tab "Lucro por produto". An option has no
    /// target of its own: it follows the house's.
    /// </summary>
    private async Task<(Dictionary<Guid, long> Precos, Dictionary<Guid, int> Alvos)> PrecosEAlvosAsync(Guid org, Guid unit, CancellationToken ct)
    {
        var daCasa = (int)(await settings.ResolveAsync(FichaSettings.MargemMinima, org, unit, clock.UtcNow, ct)).AsDecimal();
        var definidos = await margens.ListarAsync(org, ct);
        var pais = (await cardapio.ListarCategoriasAsync(org, ct)).ToDictionary(c => c.Id, c => c.CategoriaPaiId);
        Dictionary<Guid, long> precos = [];
        Dictionary<Guid, int> alvos = [];
        foreach (var produto in await cardapio.ListarProdutosAsync(org, unit, true, ct))
        {
            int? proprio = definidos.Produtos.TryGetValue(produto.Id, out var definido) ? definido : null;
            precos[produto.Id] = produto.PrecoDaUnidadeCentavos ?? produto.PrecoCentavos;
            alvos[produto.Id] = RegrasDeMargem.Resolver(proprio, produto.CategoriaId, definidos.Categorias, pais, daCasa).Percentual;
        }

        foreach (var opcao in (await opcoes.ListarGruposAsync(org, true, ct)).SelectMany(g => g.Opcoes))
        {
            precos[opcao.Id] = opcao.PrecoCentavos;
            alvos[opcao.Id] = daCasa;
        }

        return (precos, alvos);
    }

    private async Task<RespostaDaFicha> RemoverAsync(IRequestContext request, Ficha? atual, Dictionary<Guid, Ficha> fichas, CancellationToken ct)
    {
        if (atual is null)
        {
            return new RespostaDaFicha(ResultadoDaFicha.Removida);
        }

        if (EmUsoPorOutra(atual, fichas))
        {
            return new RespostaDaFicha(ResultadoDaFicha.ReceitaEmUso);
        }

        await RemoverERevisarAsync(request.Organization, [atual], ct);
        await RegistrarAsync(request, FichaAuditActions.Remover, atual.Id, atual, null, ct);
        return new RespostaDaFicha(ResultadoDaFicha.Removida, atual.Id);
    }

    /// <summary>An add-on's recipe takes no product off and has no margin of its own to watch; a sub-recipe may be inside any. One revision for the whole set.</summary>
    private async Task RevisarCardapioAsync(OrganizationContext organization, IReadOnlyList<Ficha> mudadas, CancellationToken ct)
    {
        var produtos = mudadas.Any(f => f.Tipo == TiposDeFicha.Receita) ? null : mudadas.Where(f => f.Tipo == TiposDeFicha.Produto).Select(f => f.Id).ToList();
        if (produtos is { Count: 0 })
        {
            return;
        }

        await disponibilidade.AposMudancaNasFichasAsync(organization.OrganizationId, produtos, ct);
        await eventos.PublicarAsync(organization, new MargemAReavaliar(EntityId.New().Value, produtos), ct);
    }

    private async Task GravarERevisarAsync(OrganizationContext organization, IReadOnlyList<Ficha> fichas, CancellationToken ct)
    {
        await store.GravarVariasAsync(organization.OrganizationId, fichas, clock.UtcNow, ct);
        await RevisarCardapioAsync(organization, fichas, ct);
    }

    private async Task RemoverERevisarAsync(OrganizationContext organization, IReadOnlyList<Ficha> fichas, CancellationToken ct)
    {
        await store.RemoverVariasAsync(organization.OrganizationId, [.. fichas.Select(f => f.Id)], ct);
        await RevisarCardapioAsync(organization, fichas, ct);
    }

    /// <summary>The items and sub-recipes a recipe names exist (a sub-recipe may be the recipe itself only while being created).</summary>
    private static bool ReferenciasConhecidas(Ficha nova, bool receita, HashSet<Guid> conhecidos, Dictionary<Guid, Ficha> fichas) =>
        !nova.Itens.Any(i => i.InsumoId is { } insumo
            ? !conhecidos.Contains(insumo)
            : !(receita && i.ReceitaId == nova.Id) && fichas.GetValueOrDefault(i.ReceitaId!.Value)?.Tipo != TiposDeFicha.Receita);

    /// <summary>The refusal of a whole set of recipes (a cycle, a quantity that does not fit one stock movement); null when it holds.</summary>
    private static ResultadoDaFicha? ConjuntoInvalido(Dictionary<Guid, Ficha> fichas) =>
        RegrasDeFicha.TemCiclo(fichas) ? ResultadoDaFicha.Ciclo : CabeNoEstoque(fichas) ? null : ResultadoDaFicha.Invalido;

    private static bool EmUsoPorOutra(Ficha atual, Dictionary<Guid, Ficha> fichas) => fichas.Values.Any(f => f.Itens.Any(i => i.ReceitaId == atual.Id));

    private Task RegistrarAsync(IRequestContext request, string acao, Guid id, Ficha? antes, Ficha? depois, CancellationToken ct) =>
        audit.RecordAsync(request, new AuditEntry { Action = acao, ObjectType = "ficha", ObjectId = id.ToString("D"), Before = Retrato(antes), After = Retrato(depois) }, ct);

    private static JsonObject? Retrato(Ficha? ficha) => ficha is null ? null : new()
    {
        ["tipo"] = ficha.Tipo,
        ["nome"] = ficha.Nome,
        ["unidade"] = ficha.Unidade,
        ["rendimento"] = ficha.Rendimento,
        ["versao"] = ficha.Versao,
        ["itens"] = new JsonArray([.. ficha.Itens.Select(i => (JsonNode)new JsonObject
        {
            ["insumoId"] = i.InsumoId?.ToString("D"),
            ["receitaId"] = i.ReceitaId?.ToString("D"),
            ["quantidade"] = i.Quantidade,
            ["perdaPercentual"] = i.PerdaPercentual,
        })]),
    };
}
