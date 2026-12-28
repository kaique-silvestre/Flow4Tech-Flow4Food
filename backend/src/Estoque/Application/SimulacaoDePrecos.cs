using Flow4Tech.Estoque.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Settings;

namespace Flow4Tech.Estoque.Application;

[SettingsCatalog]
public static class SimulacaoSettings
{
    public static readonly SettingDefinition TerminacaoDoPreco = new(
        "margem.terminacao-do-preco",
        SettingType.Texto,
        "90",
        SettingLayers.OrganizacaoEUnidade,
        "Como terminam os preços sugeridos: 00, 50, 90, 99 ou livre (sem arredondar).")
    {
        Validator = TerminacoesDoPreco.Valida,
    };
}

/// <summary>What a simulation does to the price of each product.</summary>
public static class ModosDeSimulacao
{
    /// <summary>Whoever is below the target goes to the price that reaches it; the others keep theirs.</summary>
    public const string Alvo = "alvo";

    public const string Percentual = "percentual";

    /// <summary>The same typed price for all, without rounding.</summary>
    public const string Preco = "preco";
}

/// <summary>Which products (a list OR a category with what is under it) and what to do to their prices. <paramref name="Terminacao"/> null: the one of the house.</summary>
public sealed record PedidoDePrecos(IReadOnlyList<Guid>? ProdutoIds, Guid? CategoriaId, string? Modo, decimal? Percentual, long? PrecoCentavos, string? Terminacao);

/// <summary>A product with its price now and in the simulation. Cost and margins are null while the cost is not known in full. <paramref name="Versao"/> goes back with the price to apply.</summary>
public sealed record PrecoSimulado(Guid ProdutoId, string Codigo, string Nome, int AlvoPercentual, long PrecoAntesCentavos, long PrecoDepoisCentavos, long? CustoCentavos, decimal? MargemAntes, decimal? MargemDepois, int Versao, bool PrecoDaUnidade);

public enum ResultadoDaSimulacao
{
    Ok,
    Invalido,

    /// <summary>Unknown category, or a product that is not on sale here (RLS makes another organization's the same).</summary>
    NaoEncontrado,
}

public sealed record PrecosSimulados(ResultadoDaSimulacao Resultado, string Terminacao, string TerminacaoDaCasa, IReadOnlyList<PrecoSimulado> Produtos);

/// <summary>The prices of a simulation (F4-0358): reads the same margins as the screen and applies the pure rule. Writes nothing. Runs inside the caller's unit of work.</summary>
public sealed class SimulacaoDePrecos(GestaoDeMargem margem, ISettings settings, IClock clock)
{
    public const int MaximoDeProdutos = 1000;

    /// <summary>The highest price the menu accepts.</summary>
    private const long PrecoMaximoCentavos = 100_000_000;

    public async Task<PrecosSimulados> SimularAsync(OrganizationContext organization, PedidoDePrecos pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        ArgumentNullException.ThrowIfNull(pedido);
        if (!Valido(pedido))
        {
            return Recusado(ResultadoDaSimulacao.Invalido);
        }

        var daCasa = (await settings.ResolveAsync(SimulacaoSettings.TerminacaoDoPreco, organization.OrganizationId, organization.UnitId, clock.UtcNow, cancellationToken)).Value;
        var terminacao = pedido.Terminacao ?? daCasa;
        var painel = await margem.LerAsync(organization, cancellationToken);
        return Escolher(painel, pedido) is { } escolhidos
            ? new PrecosSimulados(ResultadoDaSimulacao.Ok, terminacao, daCasa, [.. escolhidos.Select(p => Simular(p, pedido, terminacao))])
            : Recusado(ResultadoDaSimulacao.NaoEncontrado);
    }

    private static PrecosSimulados Recusado(ResultadoDaSimulacao resultado) => new(resultado, "", "", []);

    private static bool Valido(PedidoDePrecos pedido) =>
        (pedido.CategoriaId is null ? pedido.ProdutoIds is { Count: > 0 and <= MaximoDeProdutos } : pedido.ProdutoIds is null)
        && (pedido.Terminacao is null || TerminacoesDoPreco.Valida(pedido.Terminacao))
        && pedido.Modo switch
        {
            ModosDeSimulacao.Alvo => true,
            ModosDeSimulacao.Percentual => pedido.Percentual is { } p && RegrasDePrecoSimulado.AumentoValido(p),
            ModosDeSimulacao.Preco => pedido.PrecoCentavos is > 0 and <= PrecoMaximoCentavos,
            _ => false,
        };

    /// <summary>Null when something asked for is not there: a simulation that left a product out in silence would give a wrong total.</summary>
    private static List<MargemDoProduto>? Escolher(PainelDeMargem painel, PedidoDePrecos pedido)
    {
        if (pedido.CategoriaId is { } categoria)
        {
            var dentro = painel.Categorias.Where(c => c.Id == categoria || c.CategoriaPaiId == categoria).Select(c => c.Id).ToHashSet();
            return dentro.Contains(categoria) ? [.. painel.Produtos.Where(p => dentro.Contains(p.CategoriaId))] : null;
        }

        var ids = pedido.ProdutoIds!.ToHashSet();
        var achados = painel.Produtos.Where(p => ids.Contains(p.ProdutoId)).ToList();
        return achados.Count == ids.Count ? achados : null;
    }

    private static PrecoSimulado Simular(MargemDoProduto produto, PedidoDePrecos pedido, string terminacao)
    {
        var antes = produto.PrecoCentavos;
        long? custo = produto.Avaliacao.Custo is { Completo: true } completo ? completo.Centavos : null;
        var depois = pedido.Modo switch
        {
            ModosDeSimulacao.Percentual => RegrasDePrecoSimulado.ComAumento(antes, pedido.Percentual!.Value, terminacao),
            ModosDeSimulacao.Preco => pedido.PrecoCentavos!.Value,
            _ when custo is { } c && produto.Avaliacao.Situacao is SituacaoDaMargem.Abaixo or SituacaoDaMargem.SemPreco => RegrasDePrecoSimulado.PrecoParaOAlvo(c, produto.Alvo.Percentual, terminacao) ?? antes,
            _ => antes,
        };
        return new PrecoSimulado(produto.ProdutoId, produto.Codigo, produto.Nome, produto.Alvo.Percentual, antes, depois, custo, produto.Avaliacao.Margem, custo is { } x ? RegrasDeFicha.Margem(depois, x) : null, produto.Versao, produto.PrecoDaUnidade);
    }
}
