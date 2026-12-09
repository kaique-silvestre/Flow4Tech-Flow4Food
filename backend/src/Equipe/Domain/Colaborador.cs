namespace Flow4Tech.Equipe.Domain;

/// <summary>
/// A person who works in the house. <paramref name="UsuarioId"/> is the account when the person has access to the system (the comanda's waiter is an account, so it reaches the
/// collaborator through it). <paramref name="ComissaoExcecaoPercentual"/> is this person's own commission percentage; null follows the layered rule.
/// </summary>
public sealed record Colaborador(
    Guid Id,
    string Nome,
    string Funcao,
    string? Telefone,
    Guid? UsuarioId,
    decimal? ComissaoExcecaoPercentual,
    bool Ativo,
    int Versao,
    IReadOnlyList<Guid> UnidadeIds);

public static class RegrasDeColaborador
{
    public const int MaximoDeUnidades = 100;

    public const string Garcom = "garcom";

    public static readonly IReadOnlyList<string> Funcoes = [Garcom, "caixa", "cozinha", "gerente", "outro"];

    public static string? Nome(string? nome) => nome?.Trim() is { Length: >= 2 and <= 80 } limpo ? limpo : null;

    /// <summary>One of <see cref="Funcoes"/>, ignoring case; null otherwise.</summary>
    public static string? Funcao(string? funcao) => Funcoes.FirstOrDefault(f => string.Equals(f, funcao?.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>A blank text is no value; otherwise at most <paramref name="maximo"/> characters.</summary>
    public static bool Opcional(string? entrada, int maximo, out string? texto)
    {
        var limpo = entrada?.Trim() ?? string.Empty;
        texto = limpo.Length > 0 && limpo.Length <= maximo ? limpo : null;
        return limpo.Length <= maximo;
    }
}

/// <summary>The commission rule: a percentage of a base. Pure, so the rule that is applied can be stored with each sale (spec decision 52).</summary>
public static class RegrasDeComissao
{
    public const decimal Maximo = 100m;

    /// <summary>0 to 100 with at most two decimals (what the database stores).</summary>
    public static bool PercentualValido(decimal percentual) => percentual is >= 0m and <= Maximo && decimal.Round(percentual, 2) == percentual;

    /// <summary>The waiter's own percentage wins over the layered one.</summary>
    public static decimal Aplicavel(decimal? excecao, decimal daRegra) => excecao ?? daRegra;

    /// <summary>
    /// The base the percentage applies to, in cents. The consumption already leaves out courtesy and gift (their line is zero), so they never earn a commission. The discounts come off unless the
    /// rule says not to abate them; the service fee is added only when the rule includes it.
    /// </summary>
    public static long Base(long consumoCentavos, long descontoCentavos, long taxaServicoCentavos, bool incluirTaxaDeServico, bool abaterDescontos)
    {
        var liquido = consumoCentavos - (abaterDescontos ? Math.Max(0, descontoCentavos) : 0);
        return Math.Max(0, liquido + (incluirTaxaDeServico ? Math.Max(0, taxaServicoCentavos) : 0));
    }

    /// <summary><paramref name="percentual"/> of <paramref name="baseCentavos"/>, half up (the same rounding as every percentage of the bill).</summary>
    public static long Valor(long baseCentavos, decimal percentual) =>
        (long)Math.Round(Math.Max(0, baseCentavos) * percentual / 100m, 0, MidpointRounding.AwayFromZero);

    /// <summary>
    /// What a refund of <paramref name="estornadoCentavos"/> out of the <paramref name="totalDaComandaCentavos"/> paid takes off the commission, in proportion, never more than what is still
    /// standing of <paramref name="valorOriginalCentavos"/> (the sum of the reductions of a commission never passes its original value).
    /// </summary>
    public static long Reducao(long valorOriginalCentavos, long jaRevertidoCentavos, long estornadoCentavos, long totalDaComandaCentavos)
    {
        if (totalDaComandaCentavos <= 0 || estornadoCentavos <= 0)
        {
            return 0;
        }

        var proporcional = (long)Math.Round(valorOriginalCentavos * (decimal)Math.Min(estornadoCentavos, totalDaComandaCentavos) / totalDaComandaCentavos, 0, MidpointRounding.AwayFromZero);
        return Math.Clamp(proporcional, 0, Math.Max(0, valorOriginalCentavos - jaRevertidoCentavos));
    }

    /// <summary>A bound so a typo cannot book a commission larger than any bill (R$ 1.000.000,00).</summary>
    public const long MaximoDoValor = 100_000_000;

    public const int MaximoDeLancamentosNoPagamento = 500;

    /// <summary>A due date from one year back to five years ahead of today (civil day of the platform zone): anything else is a typo.</summary>
    public static bool VencimentoValido(DateOnly venceEm, DateTimeOffset agora)
    {
        var hoje = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(agora, TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo")).DateTime);
        return venceEm >= hoje.AddYears(-1) && venceEm <= hoje.AddYears(5);
    }

    public const int MotivoMinimo = 3;

    public const int MotivoMaximo = 200;

    public static string? Motivo(string? texto) => texto?.Trim() is { } limpo && limpo.Length is >= MotivoMinimo and <= MotivoMaximo ? limpo : null;

    /// <summary>The first instant (UTC) of the civil day in the platform time zone (ADR-013: unit zones are not persisted yet).</summary>
    public static DateTimeOffset InicioDoDia(DateOnly dia)
    {
        var local = dia.ToDateTime(TimeOnly.MinValue);
        var zona = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
        return new DateTimeOffset(local, zona.GetUtcOffset(local)).ToUniversalTime();
    }
}

/// <summary>The kind and the state of a commission entry. A sale entry is born open; a refund after payment adds a negative entry.</summary>
public static class LancamentoDeComissaoTipo
{
    public const string Venda = "venda";

    public const string Estorno = "estorno";

    /// <summary>An open commission brought from the old system (F4-0235): no comanda, no rule applied; it is owed and paid like the others.</summary>
    public const string Legado = "legado";
}

public static class LancamentoDeComissaoSituacao
{
    /// <summary>Owed to the waiter and not yet sent to the bills to pay.</summary>
    public const string Aberta = "aberta";

    /// <summary>Sent to the bills to pay (<c>ContaPagarId</c>).</summary>
    public const string Paga = "paga";

    /// <summary>Fully undone by a refund or a cancellation.</summary>
    public const string Revertida = "revertida";

    /// <summary>Removed by a manager, with a reason.</summary>
    public const string Excluida = "excluida";
}

/// <summary>
/// The commission of one closed comanda, with the rule that was applied (percentage, base and the two options), so changing the rule later never rewrites it. <c>GarcomId</c> is the account of the
/// comanda's waiter; <c>ColaboradorId</c> the collaborator linked to it, when there is one.
/// </summary>
public sealed record LancamentoDeComissao(
    Guid Id,
    Guid UnidadeId,
    Guid ComandaId,
    int ComandaNumero,
    Guid GarcomId,
    Guid? ColaboradorId,
    string Tipo,
    long TotalCentavos,
    long BaseCentavos,
    decimal Percentual,
    bool IncluiTaxaDeServico,
    bool AbateDescontos,
    long ValorOriginalCentavos,
    long ValorCentavos,
    long RevertidoCentavos,
    string Situacao,
    string? Motivo,
    Guid? ContaPagarId,
    DateTimeOffset FechadaEm,
    DateTimeOffset? PagaEm,
    int Versao);
