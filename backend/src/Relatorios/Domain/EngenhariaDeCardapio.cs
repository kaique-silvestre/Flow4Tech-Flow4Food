namespace Flow4Tech.Relatorios.Domain;

/// <summary>The four quadrants of the menu engineering matrix (popularity x unit contribution margin).</summary>
public enum Quadrante
{
    /// <summary>Popular and above the average margin.</summary>
    Estrela,

    /// <summary>Popular but below the average margin.</summary>
    VacaLeiteira,

    /// <summary>Not popular but above the average margin.</summary>
    Abacaxi,

    /// <summary>Neither popular nor above the average margin.</summary>
    Cao,
}

/// <summary>What the read model knows of one product in the period: quantity, revenue and the frozen cost (complete only when every unit sold had its cost).</summary>
public sealed record EntradaDeCardapio(Guid ProdutoId, string ProdutoNome, long Quantidade, long ReceitaCentavos, long CustoCentavos, bool CustoCompleto);

/// <summary><c>ParticipacaoPontosBase</c> is the share of the matrix's units in basis points; <c>MargemUnitariaCentavos</c> is the weighted unit margin rounded to the cent.</summary>
public sealed record ProdutoClassificado(Guid ProdutoId, string ProdutoNome, long Quantidade, long ReceitaCentavos, long CustoCentavos, long MargemCentavos, long MargemUnitariaCentavos, long ParticipacaoPontosBase, Quadrante Quadrante, string Acao);

/// <summary>A product without a complete cost: it stays out of the matrix and never gets a margin.</summary>
public sealed record ProdutoSemFicha(Guid ProdutoId, string ProdutoNome, long Quantidade, long ReceitaCentavos);

/// <summary><c>MargemMediaUnitariaCentavos</c> is the weighted average unit margin of the matrix (the margin threshold); null when no product has a complete cost.</summary>
public sealed record MatrizDeCardapio(IReadOnlyList<ProdutoClassificado> Produtos, IReadOnlyList<ProdutoSemFicha> SemFicha, long? MargemMediaUnitariaCentavos);

public static class EngenhariaDeCardapio
{
    /// <summary>A product is popular when its share of the units is at least 70% of the even share 1/N (classic rule).</summary>
    private const int LimiarDePopularidadePorCento = 70;

    /// <summary>
    /// Classifies the products with a complete cost. Popular: <c>qty * N * 100 &gt;= total * 70</c> (ties count as popular). High margin: the product's weighted unit margin is at least the weighted average of the
    /// matrix (ties count as high), compared by cross multiplication so no rounding enters the decision. Integer math only.
    /// </summary>
    public static MatrizDeCardapio Classificar(IEnumerable<EntradaDeCardapio> entradas)
    {
        ArgumentNullException.ThrowIfNull(entradas);
        var lista = entradas.ToList();
        var completos = lista.Where(e => e.CustoCompleto && e.Quantidade > 0).ToList();
        var semFicha = lista.Where(e => !(e.CustoCompleto && e.Quantidade > 0)).Select(e => new ProdutoSemFicha(e.ProdutoId, e.ProdutoNome, e.Quantidade, e.ReceitaCentavos)).ToList();
        if (completos.Count == 0)
        {
            return new MatrizDeCardapio([], semFicha, null);
        }

        Int128 totalDeUnidades = completos.Sum(e => e.Quantidade);
        Int128 totalDaMargem = completos.Sum(e => e.ReceitaCentavos - e.CustoCentavos);
        var n = completos.Count;
        var produtos = completos
            .Select(e =>
            {
                Int128 margem = e.ReceitaCentavos - e.CustoCentavos;
                var popular = (Int128)e.Quantidade * n * 100 >= totalDeUnidades * LimiarDePopularidadePorCento;
                var margemAlta = margem * totalDeUnidades >= totalDaMargem * e.Quantidade;
                var quadrante = (popular, margemAlta) switch
                {
                    (true, true) => Quadrante.Estrela,
                    (true, false) => Quadrante.VacaLeiteira,
                    (false, true) => Quadrante.Abacaxi,
                    _ => Quadrante.Cao,
                };
                return new ProdutoClassificado(
                    e.ProdutoId,
                    e.ProdutoNome,
                    e.Quantidade,
                    e.ReceitaCentavos,
                    e.CustoCentavos,
                    (long)margem,
                    Arredondar(margem, e.Quantidade),
                    (long)Arredondar(e.Quantidade * 10_000, totalDeUnidades),
                    quadrante,
                    AcaoSugerida(quadrante));
            })
            .OrderByDescending(p => p.Quantidade)
            .ThenBy(p => p.ProdutoNome, StringComparer.Ordinal)
            .ThenBy(p => p.ProdutoId)
            .ToList();
        return new MatrizDeCardapio(produtos, semFicha, Arredondar(totalDaMargem, totalDeUnidades));
    }

    public static string AcaoSugerida(Quadrante quadrante) => quadrante switch
    {
        Quadrante.Estrela => "Manter a qualidade e dar destaque no cardápio",
        Quadrante.VacaLeiteira => "Reajustar o preço ou reduzir o custo sem perder o apelo",
        Quadrante.Abacaxi => "Dar visibilidade: sugerir ao garçom e destacar no cardápio",
        _ => "Rever a receita e o preço ou retirar do cardápio",
    };

    private static long Arredondar(Int128 numerador, Int128 denominador)
    {
        var q = numerador / denominador;
        var resto = numerador - (q * denominador);
        var dobro = (resto < 0 ? -resto : resto) * 2;
        return (long)(dobro >= denominador ? q + (numerador < 0 ? -1 : 1) : q);
    }
}
