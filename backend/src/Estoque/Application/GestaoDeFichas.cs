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
}

[AuditCatalog]
public static class FichaAuditActions
{
    public const string Alterar = "ficha:alterar";

    public const string Remover = "ficha:remover";
}

[SettingsCatalog]
public static class FichaSettings
{
    public static readonly SettingDefinition MargemMinima = new(
        "estoque.margem-minima",
        SettingType.Inteiro,
        "30",
        SettingLayers.OrganizacaoEUnidade,
        "Margem (%) abaixo da qual o produto é avisado como de margem baixa.")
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
    /// <summary>Makes the writers of the organization's recipes wait for each other, so two saves cannot close a cycle together.</summary>
    Task TravarAsync(Guid organizationId, CancellationToken cancellationToken);

    /// <summary>All recipes with their lines; sub-recipes by name.</summary>
    Task<IReadOnlyList<Ficha>> ListarAsync(Guid organizationId, CancellationToken cancellationToken);

    /// <summary>A sub-recipe name, ignoring case and accents.</summary>
    Task<bool> NomeEmUsoAsync(Guid organizationId, string nome, Guid exceto, CancellationToken cancellationToken);

    /// <summary>Inserts or replaces the recipe and its lines.</summary>
    Task GravarAsync(Guid organizationId, Ficha ficha, DateTimeOffset now, CancellationToken cancellationToken);

    Task RemoverAsync(Guid organizationId, Guid id, CancellationToken cancellationToken);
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
}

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
    DisponibilidadeDosProdutos disponibilidade,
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
                var precos = veCusto ? await PrecosAsync(org, unit, ct) : [];
                var minima = veCusto ? (await settings.ResolveAsync(FichaSettings.MargemMinima, org, unit, clock.UtcNow, ct)).AsDecimal() : 0;
                return new PainelDeFichas(
                    [.. fichas.Values.Select(f => NaUnidade(f, fichas, estoque, veCusto, precos, minima))],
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
                var fichas = (await store.ListarAsync(org, ct)).ToDictionary(f => f.Id);
                var (_, estoque) = await EstoqueAsync(org, request.Organization.UnitId, ct);
                return [.. itens.Select(item => Consumo(item, fichas, estoque))];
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
                await store.TravarAsync(org, ct);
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

                var nova = new Ficha(id ?? EntityId.New().Value, tipo, nome, unidade, dados.Rendimento, dados.Versao + 1, dados.Itens);
                var conhecidos = (await insumos.ListarAsync(org, ct)).Select(i => i.Id).ToHashSet();
                if (nova.Itens.Any(i => i.InsumoId is { } insumo
                    ? !conhecidos.Contains(insumo)
                    : !(receita && i.ReceitaId == nova.Id) && fichas.GetValueOrDefault(i.ReceitaId!.Value)?.Tipo != TiposDeFicha.Receita))
                {
                    return new RespostaDaFicha(ResultadoDaFicha.Invalido);
                }

                fichas[nova.Id] = nova;
                if (RegrasDeFicha.TemCiclo(fichas))
                {
                    return new RespostaDaFicha(ResultadoDaFicha.Ciclo);
                }

                if (!CabeNoEstoque(fichas))
                {
                    return new RespostaDaFicha(ResultadoDaFicha.Invalido);
                }

                if (nome is not null && await store.NomeEmUsoAsync(org, nome, nova.Id, ct))
                {
                    return new RespostaDaFicha(ResultadoDaFicha.NomeEmUso);
                }

                await store.GravarAsync(org, nova, clock.UtcNow, ct);
                await RevisarCardapioAsync(org, nova, ct);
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

    private static FichaNaUnidade NaUnidade(Ficha ficha, Dictionary<Guid, Ficha> fichas, Dictionary<Guid, EstoqueDoInsumo> estoque, bool veCusto, Dictionary<Guid, long> precos, decimal minima)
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
        return new FichaNaUnidade(ficha, producao, custo, linhas, margem, margem is null ? null : margem < minima);
    }

    private async Task<(IReadOnlyList<Insumo> Lista, Dictionary<Guid, EstoqueDoInsumo> Estoque)> EstoqueAsync(Guid org, Guid unit, CancellationToken ct)
    {
        var lista = await insumos.ListarAsync(org, ct);
        var saldos = await insumos.SaldosAsync(org, unit, ct);
        return (lista, lista.ToDictionary(
            i => i.Id,
            i => saldos.GetValueOrDefault(i.Id) is { } s
                ? new EstoqueDoInsumo(i.ControlaEstoque, s.Quantidade, s.ValorCentavos, s.Reservado)
                : new EstoqueDoInsumo(i.ControlaEstoque, 0, 0, 0)));
    }

    /// <summary>The price of each product in the unit (a timed promotion is not counted) and of each option.</summary>
    private async Task<Dictionary<Guid, long>> PrecosAsync(Guid org, Guid unit, CancellationToken ct)
    {
        var precos = (await cardapio.ListarProdutosAsync(org, unit, true, ct)).ToDictionary(p => p.Id, p => p.PrecoDaUnidadeCentavos ?? p.PrecoCentavos);
        foreach (var opcao in (await opcoes.ListarGruposAsync(org, true, ct)).SelectMany(g => g.Opcoes))
        {
            precos[opcao.Id] = opcao.PrecoCentavos;
        }

        return precos;
    }

    private async Task<RespostaDaFicha> RemoverAsync(IRequestContext request, Ficha? atual, Dictionary<Guid, Ficha> fichas, CancellationToken ct)
    {
        if (atual is null)
        {
            return new RespostaDaFicha(ResultadoDaFicha.Removida);
        }

        if (fichas.Values.Any(f => f.Itens.Any(i => i.ReceitaId == atual.Id)))
        {
            return new RespostaDaFicha(ResultadoDaFicha.ReceitaEmUso);
        }

        await store.RemoverAsync(request.Organization.OrganizationId, atual.Id, ct);
        await RevisarCardapioAsync(request.Organization.OrganizationId, atual, ct);
        await RegistrarAsync(request, FichaAuditActions.Remover, atual.Id, atual, null, ct);
        return new RespostaDaFicha(ResultadoDaFicha.Removida, atual.Id);
    }

    /// <summary>An add-on's recipe takes no product off; a sub-recipe may be inside any.</summary>
    private Task RevisarCardapioAsync(Guid org, Ficha ficha, CancellationToken ct) => ficha.Tipo == TiposDeFicha.Opcao
        ? Task.CompletedTask
        : disponibilidade.AposMudancaNaFichaAsync(org, ficha.Tipo == TiposDeFicha.Produto ? ficha.Id : null, ct);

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
