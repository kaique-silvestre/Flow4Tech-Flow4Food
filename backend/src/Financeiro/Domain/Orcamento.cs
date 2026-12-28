namespace Flow4Tech.Financeiro.Domain;

/// <summary>One line of the budget of a month: the ceiling (null = the category has none) and what was already spent, both in cents.</summary>
public sealed record LinhaDoOrcamento(Guid CategoriaId, string Categoria, string Grupo, bool Ativa, long? OrcadoCentavos, long GastoCentavos)
{
    /// <summary>What is left; negative when the spending went over. Null without a budget.</summary>
    public long? FaltaCentavos => OrcadoCentavos - GastoCentavos;

    /// <summary>How much of the budget was used, whole and rounded down (it never says 100 before getting there). Null without a budget.</summary>
    public int? Percentual => OrcadoCentavos is { } orcado ? RegrasDeOrcamento.Percentual(GastoCentavos, orcado) : null;

    public int Faixa => OrcadoCentavos is { } orcado ? RegrasDeOrcamento.Faixa(GastoCentavos, orcado) : 0;
}

/// <summary>Pure rules of the budget by expense category (F4-0370).</summary>
public static class RegrasDeOrcamento
{
    /// <summary>The bands the owner is told about: 80% and 100%.</summary>
    public const int FaixaDeAtencao = 80;

    public const int FaixaDoLimite = 100;

    /// <summary>The first day of the month of <paramref name="dia"/>: how a month is named and stored.</summary>
    public static DateOnly Mes(DateOnly dia) => new(dia.Year, dia.Month, 1);

    public static DateOnly UltimoDia(DateOnly mes) => Mes(mes).AddMonths(1).AddDays(-1);

    public static bool MesValido(DateOnly mes) => mes.Year is >= 2000 and <= 2100;

    /// <summary>Only what the DRE counts as an operating expense takes a budget: the cost of what was sold and the deductions of the revenue stay out.</summary>
    public static bool GrupoOrcavel(string tipo, string grupo) => tipo == PlanoDeContas.Despesa && grupo is not ("cmv" or "deducoes");

    /// <summary>The highest band reached: 0, 80 or 100. A band counts from the exact cent that reaches it.</summary>
    public static int Faixa(long gastoCentavos, long orcadoCentavos) =>
        gastoCentavos >= orcadoCentavos ? FaixaDoLimite : gastoCentavos * 100 >= orcadoCentavos * FaixaDeAtencao ? FaixaDeAtencao : 0;

    public static int Percentual(long gastoCentavos, long orcadoCentavos) => (int)Math.Min(int.MaxValue, gastoCentavos * 100 / orcadoCentavos);
}
