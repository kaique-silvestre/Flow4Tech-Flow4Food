namespace Flow4Tech.Cardapio.Domain;

/// <summary>Which price of the product changed.</summary>
public static class TiposDePreco
{
    public const string Normal = "normal";

    public const string Promocao = "promocao";

    /// <summary>The override of one unit.</summary>
    public const string Unidade = "unidade";
}

/// <summary>The path that changed a price.</summary>
public static class OrigensDoPreco
{
    /// <summary>A person, in the product form (base price, promotion and unit price).</summary>
    public const string Cadastro = "cadastro";

    public const string Planilha = "planilha";

    /// <summary>A person, applying what the price simulator showed.</summary>
    public const string Simulador = "simulador";
}

/// <summary>One change of price: from <paramref name="DeCentavos"/> to <paramref name="ParaCentavos"/> (null = there was none). <paramref name="Inicio"/> and <paramref name="Fim"/> are the window of the promotion after the change.</summary>
public sealed record MudancaDePreco(string Tipo, long? DeCentavos, long? ParaCentavos, Guid? UnidadeId = null, DateTimeOffset? Inicio = null, DateTimeOffset? Fim = null);

/// <summary>Pure rule: which prices moved between two states of a product. Nothing moved = nothing to record.</summary>
public static class RegrasDoHistoricoDePrecos
{
    /// <summary>The base price and the promotion (its price or its window); the unit price is changed by a path of its own.</summary>
    public static IReadOnlyList<MudancaDePreco> DoProduto(Produto antes, Produto depois)
    {
        ArgumentNullException.ThrowIfNull(antes);
        ArgumentNullException.ThrowIfNull(depois);
        var mudancas = new List<MudancaDePreco>(2);
        if (antes.PrecoCentavos != depois.PrecoCentavos)
        {
            mudancas.Add(new MudancaDePreco(TiposDePreco.Normal, antes.PrecoCentavos, depois.PrecoCentavos));
        }

        if (antes.Promocao != depois.Promocao)
        {
            mudancas.Add(new MudancaDePreco(TiposDePreco.Promocao, antes.Promocao?.PrecoCentavos, depois.Promocao?.PrecoCentavos, null, depois.Promocao?.Inicio, depois.Promocao?.Fim));
        }

        return mudancas;
    }

    public static IReadOnlyList<MudancaDePreco> DaUnidade(Guid unidadeId, long? antesCentavos, long? depoisCentavos) =>
        antesCentavos == depoisCentavos ? [] : [new MudancaDePreco(TiposDePreco.Unidade, antesCentavos, depoisCentavos, unidadeId)];
}
