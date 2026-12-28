using System.Text.Json.Nodes;
using Flow4Tech.Cardapio.Application;
using Flow4Tech.Estoque.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Kernel.Authorization;
using Flow4Tech.Kernel.Settings;

namespace Flow4Tech.Estoque.Application;

[PermissionCatalog]
public static class MargemPermissions
{
    /// <summary>See what each product costs, what it leaves and which ones are below their target (sensitive: shows cost).</summary>
    public const string Ver = "margem:ver";

    /// <summary>Set the target of a product or of a category. The house's is a layered setting (<see cref="FichaSettings.MargemMinima"/>).</summary>
    public const string ConfigurarAlvo = "margem:configurar-alvo";

    /// <summary>Try prices and see what they would leave (sensitive: shows cost, sales and profit). It changes no price: that is <c>cardapio:preco-alterar</c>.</summary>
    public const string Simular = "margem:simular";
}

[AuditCatalog]
public static class MargemAuditActions
{
    public const string DefinirAlvo = "margem:definir-alvo";
}

/// <summary>The targets set in the organization, in whole percent.</summary>
public sealed record AlvosDefinidos(IReadOnlyDictionary<Guid, int> Produtos, IReadOnlyDictionary<Guid, int> Categorias);

/// <summary>Port: the target margins of the organization. Runs inside a unit of work (RLS filters).</summary>
public interface IMargemStore
{
    /// <summary>Makes two people setting a target take turns, so each audit record says what was really there before.</summary>
    Task TravarAsync(Guid organizationId, CancellationToken cancellationToken);

    Task<AlvosDefinidos> ListarAsync(Guid organizationId, CancellationToken cancellationToken);

    /// <summary><paramref name="percentual"/> null removes it.</summary>
    Task DefinirAsync(Guid organizationId, AlvoConfigurado alvo, int? percentual, Guid por, DateTimeOffset now, CancellationToken cancellationToken);
}

/// <summary>What a target is set for: a product, or a category with everything inside it.</summary>
public sealed record AlvoConfigurado(Guid Id, bool EhCategoria);

/// <summary>A product on sale in the active unit. <paramref name="Herdado"/> is the target it would have without one of its own; <paramref name="PrecoDaUnidade"/>: the price is the unit's own.</summary>
public sealed record MargemDoProduto(Guid ProdutoId, string Codigo, string Nome, Guid CategoriaId, long PrecoCentavos, AlvoDeMargem Alvo, AlvoDeMargem Herdado, AvaliacaoDaMargem Avaliacao, int Versao, bool PrecoDaUnidade);

public sealed record MargemDaCategoria(Guid Id, string Nome, Guid? CategoriaPaiId, bool Ativa, AlvoDeMargem Alvo, AlvoDeMargem Herdado);

/// <summary><paramref name="Insumos"/> names the items that weigh most in some product.</summary>
public sealed record PainelDeMargem(int AlvoDaCasa, IReadOnlyList<MargemDoProduto> Produtos, IReadOnlyList<MargemDaCategoria> Categorias, IReadOnlyDictionary<Guid, string> Insumos);

public enum ResultadoDoAlvo
{
    Ok,
    Invalido,

    /// <summary>Unknown product or category, or one of another organization (RLS makes them the same).</summary>
    NaoEncontrado,
}

/// <summary>
/// How much each product leaves in the active unit, computed on every read from the recipe, the average cost and the price of that unit, against its target. Who may call is the route's job; a change of target and its
/// audit record are ONE unit of work.
/// </summary>
public sealed class GestaoDeMargem(
    IUnitOfWork unitOfWork,
    IMargemStore store,
    IFichaStore fichas,
    IInsumoStore insumos,
    ICardapioStore cardapio,
    IAuditLog audit,
    ISettings settings,
    IClock clock)
{
    public Task<PainelDeMargem> PainelAsync(IRequestContext request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(request, ct => LerAsync(request.Organization, ct), cancellationToken);
    }

    /// <summary>The same reading inside the caller's unit of work.</summary>
    internal async Task<PainelDeMargem> LerAsync(OrganizationContext organization, CancellationToken ct)
    {
        var (org, unit) = (organization.OrganizationId, organization.UnitId);
        var receitas = (await fichas.ListarAsync(org, ct)).ToDictionary(f => f.Id);
        var lista = await insumos.ListarAsync(org, ct);
        var estoque = EstoqueParaFichas.De(lista, await insumos.SaldosAsync(org, unit, ct));
        var produtos = await cardapio.ListarProdutosAsync(org, unit, false, ct);
        var categorias = await cardapio.ListarCategoriasAsync(org, ct);
        var definidos = await store.ListarAsync(org, ct);
        var daCasa = (int)(await settings.ResolveAsync(FichaSettings.MargemMinima, org, unit, clock.UtcNow, ct)).AsDecimal();
        var pais = categorias.ToDictionary(c => c.Id, c => c.CategoriaPaiId);

        var linhas = produtos.Select(p => DoProduto(p.Id, p.Codigo, p.Nome, p.CategoriaId, p.PrecoDaUnidadeCentavos ?? p.PrecoCentavos, p.Versao, p.PrecoDaUnidadeCentavos is not null)).ToList();
        var nomes = lista.ToDictionary(i => i.Id, i => i.Nome);
        return new PainelDeMargem(
            daCasa,
            linhas,
            [.. categorias.Select(c => new MargemDaCategoria(c.Id, c.Nome, c.CategoriaPaiId, c.Ativa, Resolver(null, c.Id), Resolver(null, c.CategoriaPaiId)))],
            linhas.Select(l => l.Avaliacao.MaisPesa?.InsumoId).OfType<Guid>().Distinct().ToDictionary(id => id, id => nomes[id]));

        AlvoDeMargem Resolver(int? doProduto, Guid? categoria) => RegrasDeMargem.Resolver(doProduto, categoria, definidos.Categorias, pais, daCasa);

        // The price is the unit's; a promotion is a choice for some days and does not count.
        MargemDoProduto DoProduto(Guid id, string codigo, string nome, Guid categoria, long preco, int versao, bool daUnidade)
        {
            var herdado = Resolver(null, categoria);
            var alvo = definidos.Produtos.TryGetValue(id, out var proprio) ? Resolver(proprio, categoria) : herdado;
            var consumos = receitas.TryGetValue(id, out var ficha) ? RegrasDeFicha.Explodir(ficha, receitas) : null;
            return new MargemDoProduto(id, codigo, nome, categoria, preco, alvo, herdado, RegrasDeMargem.Avaliar(preco, consumos, estoque, alvo.Percentual), versao, daUnidade);
        }
    }

    /// <summary>Sets the target of a product or category for the whole organization. <paramref name="percentual"/> null: inherit again. The same answer again changes nothing and is not audited.</summary>
    public Task<ResultadoDoAlvo> DefinirAlvoAsync(IRequestContext request, AlvoConfigurado alvo, int? percentual, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(alvo);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (percentual is { } p && !RegrasDeMargem.AlvoValido(p))
                {
                    return ResultadoDoAlvo.Invalido;
                }

                var org = request.Organization.OrganizationId;
                await store.TravarAsync(org, ct);
                var nome = alvo.EhCategoria
                    ? (await cardapio.AcharCategoriaAsync(org, alvo.Id, ct))?.Nome
                    : (await cardapio.AcharProdutoAsync(org, request.Organization.UnitId, alvo.Id, ct))?.Nome;
                if (nome is null)
                {
                    return ResultadoDoAlvo.NaoEncontrado;
                }

                var definidos = await store.ListarAsync(org, ct);
                int? antes = (alvo.EhCategoria ? definidos.Categorias : definidos.Produtos).TryGetValue(alvo.Id, out var atual) ? atual : null;
                if (antes != percentual)
                {
                    await store.DefinirAsync(org, alvo, percentual, request.UserId, clock.UtcNow, ct);
                    var entrada = new AuditEntry
                    {
                        Action = MargemAuditActions.DefinirAlvo,
                        ObjectType = alvo.EhCategoria ? "categoria" : "produto",
                        ObjectId = alvo.Id.ToString("D"),
                        Before = new JsonObject { ["nome"] = nome, ["percentual"] = antes },
                        After = new JsonObject { ["nome"] = nome, ["percentual"] = percentual },
                    };
                    await audit.RecordAsync(request, entrada, ct);
                }

                return ResultadoDoAlvo.Ok;
            },
            cancellationToken);
    }
}

/// <summary>What the unit holds of each item, as the recipe rules need it: an item that never moved there counts as empty.</summary>
internal static class EstoqueParaFichas
{
    public static Dictionary<Guid, EstoqueDoInsumo> De(IReadOnlyList<Insumo> insumos, IReadOnlyDictionary<Guid, Saldo> saldos) =>
        insumos.ToDictionary(
            i => i.Id,
            i => saldos.GetValueOrDefault(i.Id) is { } s
                ? new EstoqueDoInsumo(i.ControlaEstoque, s.Quantidade, s.ValorCentavos, s.Reservado)
                : new EstoqueDoInsumo(i.ControlaEstoque, 0, 0, 0));
}
