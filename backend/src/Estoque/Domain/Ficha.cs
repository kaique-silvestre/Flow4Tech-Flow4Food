namespace Flow4Tech.Estoque.Domain;

public static class TiposDeFicha
{
    public const string Produto = "produto";

    public const string Opcao = "opcao";

    /// <summary>A preparation (sauce, dough) used inside other recipes.</summary>
    public const string Receita = "receita";
}

/// <summary>One line of a recipe: an item (quantity in its base unit) or a sub-recipe (quantity in its measure), and the percent lost in preparation.</summary>
public sealed record Componente(Guid? InsumoId, Guid? ReceitaId, decimal Quantidade, decimal PerdaPercentual);

/// <summary>
/// The recipe of a product or of an option (<paramref name="Id"/> is theirs), or a sub-recipe. <paramref name="Rendimento"/> is how many portions, or how much of <paramref name="Unidade"/>, the
/// lines make.
/// </summary>
public sealed record Ficha(Guid Id, string Tipo, string? Nome, string? Unidade, decimal Rendimento, int Versao, IReadOnlyList<Componente> Itens);

/// <summary>What the unit holds of an item, as the recipe rules need it.</summary>
public sealed record EstoqueDoInsumo(bool Controla, decimal Quantidade, long ValorCentavos, decimal Reservado);

/// <summary><paramref name="Completo"/> false: some controlled item has no average cost, so <paramref name="Centavos"/> is only the part that is known.</summary>
public sealed record CustoDaFicha(long Centavos, bool Completo);

public static class RegrasDeFicha
{
    public const int MaximoDeLinhas = 50;

    public const decimal PerdaMaxima = 90;

    public const int MaximoDeProducao = 999_999;

    public static bool Valida(decimal rendimento, IReadOnlyList<Componente> itens)
    {
        ArgumentNullException.ThrowIfNull(itens);
        return Conversoes.Valida(rendimento)
            && itens.Count <= MaximoDeLinhas
            && itens.All(i => (i.InsumoId is null) != (i.ReceitaId is null)
                && Conversoes.Valida(i.Quantidade)
                && i.PerdaPercentual is >= 0 and <= PerdaMaxima
                && decimal.Round(i.PerdaPercentual, 2) == i.PerdaPercentual)
            && itens.Select(i => (i.InsumoId, i.ReceitaId)).Distinct().Count() == itens.Count;
    }

    /// <summary>Does any recipe end up inside itself?</summary>
    public static bool TemCiclo(IReadOnlyDictionary<Guid, Ficha> fichas)
    {
        ArgumentNullException.ThrowIfNull(fichas);
        var prontas = new HashSet<Guid>();
        var abertas = new HashSet<Guid>();
        return fichas.Keys.Any(Volta);

        bool Volta(Guid id)
        {
            if (prontas.Contains(id) || !fichas.TryGetValue(id, out var ficha))
            {
                return false;
            }

            if (!abertas.Add(id) || ficha.Itens.Any(i => i.ReceitaId is { } receita && Volta(receita)))
            {
                return true;
            }

            abertas.Remove(id);
            prontas.Add(id);
            return false;
        }
    }

    /// <summary>The items one portion (or one unit of a sub-recipe's measure) takes, going through the sub-recipes. Needs a set without cycles.</summary>
    public static IReadOnlyDictionary<Guid, decimal> Explodir(Ficha ficha, IReadOnlyDictionary<Guid, Ficha> fichas)
    {
        ArgumentNullException.ThrowIfNull(ficha);
        ArgumentNullException.ThrowIfNull(fichas);
        var feitas = new Dictionary<Guid, Dictionary<Guid, decimal>>();
        return De(ficha);

        Dictionary<Guid, decimal> De(Ficha atual)
        {
            if (feitas.TryGetValue(atual.Id, out var pronta))
            {
                return pronta;
            }

            var total = new Dictionary<Guid, decimal>();
            foreach (var item in atual.Itens)
            {
                var quantidade = item.Quantidade * (1 + (item.PerdaPercentual / 100));
                if (item.InsumoId is { } insumo)
                {
                    total[insumo] = total.GetValueOrDefault(insumo) + quantidade;
                    continue;
                }

                foreach (var (dentro, porUnidade) in De(fichas[item.ReceitaId!.Value]))
                {
                    total[dentro] = total.GetValueOrDefault(dentro) + (porUnidade * quantidade);
                }
            }

            foreach (var insumo in total.Keys.ToList())
            {
                total[insumo] /= atual.Rendimento;
            }

            return feitas[atual.Id] = total;
        }
    }

    /// <summary>How many portions the available stock makes: the smallest among the controlled items; null when none is controlled.</summary>
    public static int? Producao(IReadOnlyDictionary<Guid, decimal> consumos, IReadOnlyDictionary<Guid, EstoqueDoInsumo> estoque)
    {
        ArgumentNullException.ThrowIfNull(consumos);
        ArgumentNullException.ThrowIfNull(estoque);
        int? menor = null;
        foreach (var (insumo, porPorcao) in consumos)
        {
            var tem = estoque.GetValueOrDefault(insumo) ?? new EstoqueDoInsumo(true, 0, 0, 0);
            if (!tem.Controla)
            {
                continue;
            }

            var disponivel = Math.Max(0, tem.Quantidade - tem.Reservado);
            // Rounded before the floor: a third of an item must still make three out of one.
            var cabem = (int)Math.Min(MaximoDeProducao, Math.Floor(Math.Round(disponivel / porPorcao, 6)));
            menor = Math.Min(menor ?? cabem, cabem);
        }

        return menor;
    }

    /// <summary>At the average cost of each item in the unit, rounded once. An item without stock control costs nothing.</summary>
    public static CustoDaFicha Custo(IReadOnlyDictionary<Guid, decimal> consumos, IReadOnlyDictionary<Guid, EstoqueDoInsumo> estoque)
    {
        ArgumentNullException.ThrowIfNull(consumos);
        ArgumentNullException.ThrowIfNull(estoque);
        var total = 0m;
        var completo = true;
        foreach (var (insumo, quantidade) in consumos)
        {
            if (CustoDoInsumo(quantidade, estoque.GetValueOrDefault(insumo)) is { } custo)
            {
                total += custo;
            }
            else
            {
                completo = false;
            }
        }

        return new CustoDaFicha((long)Math.Round(total, MidpointRounding.AwayFromZero), completo);
    }

    /// <summary>What <paramref name="quantidade"/> of an item costs at its average, not rounded; null when a controlled item has no average (nothing in stock). An item without stock control costs nothing.</summary>
    public static decimal? CustoDoInsumo(decimal quantidade, EstoqueDoInsumo? estoque) => estoque switch
    {
        null => null,
        { Controla: false } => 0,
        { Quantidade: > 0 } => estoque.ValorCentavos * quantidade / estoque.Quantidade,
        _ => null,
    };

    /// <summary>Percent of the price left after the cost, one decimal; null without a price.</summary>
    public static decimal? Margem(long precoCentavos, long custoCentavos) =>
        precoCentavos > 0 ? Math.Round((precoCentavos - custoCentavos) * 100m / precoCentavos, 1, MidpointRounding.AwayFromZero) : null;
}
