namespace Flow4Tech.Estoque.Domain;

public enum OrigemDoAlvo
{
    Produto,
    Categoria,
    Casa,
}

/// <summary>The margin a product should reach, in whole percent, and where it comes from; <paramref name="CategoriaId"/> only when a category set it (its own or the parent's).</summary>
public sealed record AlvoDeMargem(int Percentual, OrigemDoAlvo Origem, Guid? CategoriaId = null);

public enum SituacaoDaMargem
{
    Abaixo,
    NoAlvo,
    SemFicha,
    CustoIncompleto,

    /// <summary>The product has no price (zero), so there is no margin to speak of.</summary>
    SemPreco,
}

/// <summary>The item that takes the largest part of the cost of one portion.</summary>
public sealed record InsumoQueMaisPesa(Guid InsumoId, long Centavos);

/// <summary>What one portion costs and leaves. <paramref name="Margem"/> is null unless the cost is complete and there is a price: an incomplete cost is never shown as a margin.</summary>
public sealed record AvaliacaoDaMargem(SituacaoDaMargem Situacao, CustoDaFicha? Custo, decimal? Margem, InsumoQueMaisPesa? MaisPesa);

/// <summary>The pure rules of the target margin (F4-0356, ADR-040).</summary>
public static class RegrasDeMargem
{
    public const int AlvoMaximo = 99;

    public static bool AlvoValido(int percentual) => percentual is >= 0 and <= AlvoMaximo;

    /// <summary>The closest target wins: the product's, its category's, then each category above it, then the house's. <paramref name="pais"/> maps a category to its parent.</summary>
    public static AlvoDeMargem Resolver(int? doProduto, Guid? categoriaId, IReadOnlyDictionary<Guid, int> dasCategorias, IReadOnlyDictionary<Guid, Guid?> pais, int daCasa)
    {
        ArgumentNullException.ThrowIfNull(dasCategorias);
        ArgumentNullException.ThrowIfNull(pais);
        if (doProduto is { } proprio)
        {
            return new AlvoDeMargem(proprio, OrigemDoAlvo.Produto);
        }

        var vistas = new HashSet<Guid>();
        for (var atual = categoriaId; atual is { } id && vistas.Add(id); atual = pais.GetValueOrDefault(id))
        {
            if (dasCategorias.TryGetValue(id, out var daCategoria))
            {
                return new AlvoDeMargem(daCategoria, OrigemDoAlvo.Categoria, id);
            }
        }

        return new AlvoDeMargem(daCasa, OrigemDoAlvo.Casa);
    }

    /// <summary>
    /// <paramref name="consumos"/> is what one portion takes, null when the product has no recipe. The margin compared is the one shown (one decimal), so a product shown at its target is never called below it.
    /// </summary>
    public static AvaliacaoDaMargem Avaliar(long precoCentavos, IReadOnlyDictionary<Guid, decimal>? consumos, IReadOnlyDictionary<Guid, EstoqueDoInsumo> estoque, int alvo)
    {
        ArgumentNullException.ThrowIfNull(estoque);
        if (consumos is null || consumos.Count == 0)
        {
            return new AvaliacaoDaMargem(SituacaoDaMargem.SemFicha, null, null, null);
        }

        var custo = RegrasDeFicha.Custo(consumos, estoque);
        if (!custo.Completo)
        {
            return new AvaliacaoDaMargem(SituacaoDaMargem.CustoIncompleto, custo, null, null);
        }

        var maisPesa = MaisPesa(consumos, estoque);
        return RegrasDeFicha.Margem(precoCentavos, custo.Centavos) is { } margem
            ? new AvaliacaoDaMargem(margem < alvo ? SituacaoDaMargem.Abaixo : SituacaoDaMargem.NoAlvo, custo, margem, maisPesa)
            : new AvaliacaoDaMargem(SituacaoDaMargem.SemPreco, custo, null, maisPesa);
    }

    /// <summary>
    /// Whether the cost of an item moved enough since the products that use it were last judged. <paramref name="referencia"/> is the cost of one base unit then, null when nobody judged them with it. The balance is kept in
    /// whole cents, so a difference of up to one cent in all that is in stock is rounding, never a price.
    /// </summary>
    public static bool CustoMudou(decimal? referencia, EstoqueDoInsumo atual, int limitePercentual)
    {
        ArgumentNullException.ThrowIfNull(atual);
        if (RegrasDeFicha.CustoDoInsumo(1, atual) is not { } custo)
        {
            return false;
        }

        if (referencia is not { } antes)
        {
            return true;
        }

        var diferenca = Math.Abs(custo - antes);
        return diferenca * 100 > antes * limitePercentual && (!atual.Controla || diferenca * atual.Quantidade > 1);
    }

    /// <summary>
    /// Whether the product is in a fall after being judged. A cost that became unknown (the item ran out) says nothing new, so the fall stays as it was: the same product is not told again every time an item comes back.
    /// </summary>
    public static bool EmQueda(bool antes, SituacaoDaMargem agora) => agora switch
    {
        SituacaoDaMargem.Abaixo => true,
        SituacaoDaMargem.CustoIncompleto => antes,
        _ => false,
    };

    /// <summary>Null when no item costs anything. A tie goes to the smaller id, so the answer does not change between two reads.</summary>
    private static InsumoQueMaisPesa? MaisPesa(IReadOnlyDictionary<Guid, decimal> consumos, IReadOnlyDictionary<Guid, EstoqueDoInsumo> estoque) =>
        consumos
            .Select(c => (Id: c.Key, Custo: RegrasDeFicha.CustoDoInsumo(c.Value, estoque.GetValueOrDefault(c.Key)) ?? 0))
            .Where(c => c.Custo > 0)
            .OrderByDescending(c => c.Custo)
            .ThenBy(c => c.Id)
            .Select(c => new InsumoQueMaisPesa(c.Id, (long)Math.Round(c.Custo, MidpointRounding.AwayFromZero)))
            .FirstOrDefault();
}
