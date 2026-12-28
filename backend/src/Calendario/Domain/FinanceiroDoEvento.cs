using System.Globalization;

namespace Flow4Tech.Calendario.Domain;

/// <summary>One cost of an event in cents. <paramref name="Id"/> is stable across the inheritance: an occurrence that gets its own values keeps the ids it had in the series.</summary>
public sealed record CustoDoEvento(Guid Id, string Descricao, long? PrevistoCentavos, long? RealCentavos)
{
    /// <summary>What is owed for it: what was really spent once it is known, the plan until then; null when that is nothing.</summary>
    public long? APagarCentavos => (RealCentavos ?? PrevistoCentavos) is > 0 and var valor ? valor : null;
}

/// <summary>The bill generated from one cost on one occurrence (<paramref name="DataOriginal"/> null = the plain event).</summary>
public sealed record ContaDoCusto(Guid CustoId, DateOnly? DataOriginal, Guid ContaId);

/// <summary>
/// The money side of an event (F4-0361). <paramref name="DataOriginal"/> null = the plain event, or the default of the whole series; otherwise the values of that one occurrence (the date the series
/// produced). <paramref name="ConsumacaoMinimaCentavos"/> is informative.
/// </summary>
public sealed record FinanceiroDoEvento(
    Guid Id,
    Guid ItemId,
    DateOnly? DataOriginal,
    string? Tipo,
    string? Atracao,
    long? CouvertCentavos,
    Guid? CouvertProdutoId,
    long? ConsumacaoMinimaCentavos,
    IReadOnlyList<CustoDoEvento> Custos,
    int Versao)
{
    public long PrevistoCentavos => Custos.Sum(c => c.PrevistoCentavos ?? 0);

    /// <summary>What was really spent so far; null while no cost has a real value.</summary>
    public long? RealCentavos => Custos.Any(c => c.RealCentavos is not null) ? Custos.Sum(c => c.RealCentavos ?? 0) : null;
}

public static class RegrasDoFinanceiroDoEvento
{
    public const string NaoEEvento = "nao-e-evento";

    public const string SemUnidade = "sem-unidade";

    public const string OutraUnidade = "outra-unidade";

    public const string SemHorario = "sem-horario";

    public const int TipoMaximo = 40;

    public const int AtracaoMaxima = 80;

    public const int DescricaoMaxima = 80;

    public const int CustosMaximo = 20;

    public const long ValorMaximoCentavos = 100_000_000;

    /// <summary>The longest description a bill takes.</summary>
    public const int DescricaoDaContaMaxima = 120;

    /// <summary>
    /// Why this event (or this occurrence, when it was edited alone) cannot carry money, or null when it can: only an event of the active unit with a start and an end can be matched to what was sold.
    /// </summary>
    public static string? Motivo(ItemDoCalendario item, ExcecaoDoCalendario? excecao, Guid? unidadeAtiva)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.Tipo != RegrasDoCalendario.Evento)
        {
            return NaoEEvento;
        }

        if (item.UnidadeId is not { } unidade)
        {
            return SemUnidade;
        }

        if (unidade != unidadeAtiva)
        {
            return OutraUnidade;
        }

        var (inicio, fim) = excecao is { Editada: true } ? (excecao.HoraInicio, excecao.HoraFim) : (item.HoraInicio, item.HoraFim);
        return inicio is null || fim is null ? SemHorario : null;
    }

    /// <summary>A blank text is no value; otherwise at most <paramref name="maximo"/> characters.</summary>
    public static bool Texto(string? entrada, int maximo, out string? texto)
    {
        var limpo = entrada?.Trim() ?? string.Empty;
        texto = limpo.Length > 0 ? limpo : null;
        return limpo.Length <= maximo;
    }

    public static bool Valor(long? centavos) => centavos is null or (>= 0 and <= ValorMaximoCentavos);

    /// <summary>The values an occurrence uses: its own when it has them (even empty), otherwise the ones of the series.</summary>
    public static FinanceiroDoEvento? Efetivo(IReadOnlyCollection<FinanceiroDoEvento> gravados, DateOnly? data)
    {
        ArgumentNullException.ThrowIfNull(gravados);
        return gravados.FirstOrDefault(f => f.DataOriginal == data) ?? gravados.FirstOrDefault(f => f.DataOriginal is null);
    }

    /// <summary>
    /// The costs as they will be stored, or null when they are not valid. A cost that names an id must name one of <paramref name="conhecidos"/> (what the person was looking at); one without gets a new
    /// one. Each needs a description and at least one value; <paramref name="aceitaReal"/> is false for a series, where a real value would belong to no date.
    /// </summary>
    public static IReadOnlyList<CustoDoEvento>? Custos(IReadOnlyList<(Guid? Id, string? Descricao, long? Previsto, long? Real)> entrada, IReadOnlyCollection<Guid> conhecidos, bool aceitaReal, Func<Guid> novoId)
    {
        ArgumentNullException.ThrowIfNull(entrada);
        ArgumentNullException.ThrowIfNull(conhecidos);
        ArgumentNullException.ThrowIfNull(novoId);
        if (entrada.Count > CustosMaximo)
        {
            return null;
        }

        var usados = new HashSet<Guid>();
        var custos = new List<CustoDoEvento>(entrada.Count);
        foreach (var (id, descricao, previsto, real) in entrada)
        {
            if (!Texto(descricao, DescricaoMaxima, out var texto) || texto is null
                || !Valor(previsto) || !Valor(real)
                || (previsto is null && real is null)
                || (real is not null && !aceitaReal)
                || (id is { } conhecido && (!conhecidos.Contains(conhecido) || !usados.Add(conhecido))))
            {
                return null;
            }

            custos.Add(new CustoDoEvento(id ?? novoId(), texto, previsto, real));
        }

        return custos;
    }

    /// <summary>How the bill of a cost is named in Financeiro: what, of which event and when. A long title is cut, never the day.</summary>
    public static string DescricaoDaConta(string custo, string titulo, DateOnly dia)
    {
        ArgumentNullException.ThrowIfNull(custo);
        ArgumentNullException.ThrowIfNull(titulo);
        var quando = dia.ToString(" (dd/MM/yyyy)", CultureInfo.InvariantCulture);
        var nome = $"{custo}: {titulo}";
        var cabe = DescricaoDaContaMaxima - quando.Length;
        if (nome.Length > cabe)
        {
            nome = nome[..(char.IsHighSurrogate(nome[cabe - 1]) ? cabe - 1 : cabe)];
        }

        return nome.TrimEnd() + quando;
    }

    /// <summary>The default a series may carry: the same costs without what was really spent (a cost that only had a real value belongs to one date and goes away).</summary>
    public static IReadOnlyList<CustoDoEvento> SemReais(IReadOnlyList<CustoDoEvento> custos)
    {
        ArgumentNullException.ThrowIfNull(custos);
        return [.. custos.Where(c => c.PrevistoCentavos is not null).Select(c => c with { RealCentavos = null })];
    }
}
