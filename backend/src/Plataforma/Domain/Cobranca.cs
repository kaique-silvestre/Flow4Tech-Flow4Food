using Flow4Tech.Kernel.Plataforma;

namespace Flow4Tech.Plataforma.Domain;

/// <summary>Stable refusal codes of the billing (F4-0287; the screens translate them, never rename one).</summary>
public static class RecusasDaCobranca
{
    public const string ValorInvalido = "valor-invalido";
    public const string DataInvalida = "data-invalida";
    public const string ReferenciaInvalida = "referencia-invalida";
    public const string ReferenciaJaRegistrada = "referencia-ja-registrada";
    public const string AcimaDoLimite = "acima-do-limite";
    public const string SemPreco = "sem-preco";
    public const string SemVencimento = "sem-vencimento";
    public const string JaAjustada = "ja-ajustada";
}

/// <summary>What the panel needs of ONE organization: its subscription, the monthly price of its plan (null = no price) and the adjusted value of the charge now due (null = none).</summary>
public sealed record CobrancaDaOrganizacao(Guid OrganizacaoId, string Nome, AssinaturaDaOrganizacao Assinatura, long? PrecoEmCentavos, long? AjusteEmCentavos, string? PlanoNome = null)
{
    /// <summary>The value of the charge due at the paid-until date: the adjustment when there is one, else the plan price.</summary>
    public long? ValorEmCentavos => AjusteEmCentavos ?? PrecoEmCentavos;
}

/// <summary>A line of the panel: an organization in delay (<see cref="DiasDeAtraso"/>, <see cref="ToleranciaRestanteDias"/>) or with a due date ahead (<see cref="DiasParaVencer"/>).</summary>
public sealed record LinhaDeCobranca(
    Guid OrganizacaoId,
    string Nome,
    string? PlanoNome,
    long? PrecoEmCentavos,
    long? ValorEmCentavos,
    DateTimeOffset Vencimento,
    int DiasDeAtraso,
    int ToleranciaRestanteDias,
    DateTimeOffset? FimDaTolerancia,
    int DiasParaVencer);

/// <summary>The billing panel (story 44), in cents of BRL.</summary>
public sealed record PainelDeCobranca(
    long MrrEmCentavos,
    int AssinaturasAtivas,
    long AReceberEmCentavos,
    long EmAtrasoEmCentavos,
    int Suspensas,
    long SuspensasEmCentavos,
    IReadOnlyList<LinhaDeCobranca> Atrasadas,
    IReadOnlyList<LinhaDeCobranca> Proximos);

/// <summary>
/// The pure rules of the manual billing (F4-0287, decision 4: manual now, behind a port a provider implements later). Amounts are integer cents. The payment itself is a change of the subscription and lives in
/// <see cref="MaquinaDaAssinatura.RegistrarPagamento"/>.
/// </summary>
public static class RegrasDeCobranca
{
    /// <summary>The window of the "next due dates" (prototype: 15 days).</summary>
    public const int DiasDosProximosVencimentos = 15;

    public const int MaximoReferencia = 120;

    public const int MaximoObservacao = 500;

    /// <summary>The largest payment accepted, as a sanity bound (the plans cap their price at the same order).</summary>
    public const long MaximoEmCentavos = 100_000_000_000;

    /// <summary>How far in the past the date of a payment may be (a late conciliation still fits; a typo of the year does not).</summary>
    public const int DiasNoPassado = 400;

    /// <summary>The date of a payment: today (in the platform's day, a day of slack for the zone) or before, not older than <see cref="DiasNoPassado"/>.</summary>
    public static bool DataValida(DateOnly pagoEm, DateTimeOffset agora)
    {
        var hoje = DateOnly.FromDateTime(agora.UtcDateTime);
        return pagoEm <= hoje.AddDays(1) && pagoEm >= hoje.AddDays(-DiasNoPassado);
    }

    public static bool ValorValido(long centavos) => centavos is > 0 and <= MaximoEmCentavos;

    /// <summary>The discount in percent of <paramref name="precoEmCentavos"/>, rounded UP (a cent over the limit is over it).</summary>
    public static int Percentual(long precoEmCentavos, long novoEmCentavos) =>
        precoEmCentavos <= 0 ? 100 : (int)(((precoEmCentavos - novoEmCentavos) * 100 + precoEmCentavos - 1) / precoEmCentavos);

    /// <summary>
    /// The refusal of adjusting a charge of <paramref name="precoEmCentavos"/> to <paramref name="novoEmCentavos"/> (story 45: a one-off discount), or null. Only a discount (0 up to one cent below the price);
    /// the discount within <paramref name="limitePercentual"/> of the price (null = no limit). Compared in integers: exactly the limit passes, one cent more does not.
    /// </summary>
    public static string? Ajuste(long precoEmCentavos, long novoEmCentavos, int? limitePercentual)
    {
        if (precoEmCentavos <= 0 || novoEmCentavos < 0 || novoEmCentavos >= precoEmCentavos)
        {
            return RecusasDaCobranca.ValorInvalido;
        }

        return limitePercentual is { } limite && (precoEmCentavos - novoEmCentavos) * 100 > limite * precoEmCentavos ? RecusasDaCobranca.AcimaDoLimite : null;
    }

    /// <summary>
    /// The panel: the MRR is the plan price of every ACTIVE subscription (in delay too: it is still a customer); the delays are active ones past the due date, with the tolerance left in whole days; the next due
    /// dates are the active ones not late that fall within <see cref="DiasDosProximosVencimentos"/> days; the suspended ones count apart (money stopped). A trial, a block or an end counts for nothing.
    /// </summary>
    public static PainelDeCobranca Painel(IEnumerable<CobrancaDaOrganizacao> organizacoes, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(organizacoes);
        var lista = organizacoes.ToList();
        var ativas = lista.Where(o => o.Assinatura.Estado == EstadosDaAssinatura.Ativa).ToList();
        var atrasadas = ativas
            .Where(o => o.Assinatura.EmAtraso(agora))
            .Select(o => Linha(o, agora))
            .OrderBy(l => l.Vencimento).ThenBy(l => l.OrganizacaoId)
            .ToList();
        var proximos = ativas
            .Where(o => !o.Assinatura.EmAtraso(agora) && o.Assinatura.PeriodoPagoAte is { } v && v - agora <= TimeSpan.FromDays(DiasDosProximosVencimentos))
            .Select(o => Linha(o, agora))
            .OrderBy(l => l.Vencimento).ThenBy(l => l.OrganizacaoId)
            .ToList();
        var suspensas = lista.Where(o => o.Assinatura.Estado == EstadosDaAssinatura.Suspensa).ToList();
        return new PainelDeCobranca(
            ativas.Sum(o => o.PrecoEmCentavos ?? 0),
            ativas.Count,
            proximos.Sum(l => l.ValorEmCentavos ?? 0),
            atrasadas.Sum(l => l.ValorEmCentavos ?? 0),
            suspensas.Count,
            suspensas.Sum(o => o.PrecoEmCentavos ?? 0),
            atrasadas,
            proximos);
    }

    private static LinhaDeCobranca Linha(CobrancaDaOrganizacao o, DateTimeOffset agora)
    {
        var vencimento = o.Assinatura.PeriodoPagoAte!.Value;
        var fim = o.Assinatura.FimDaTolerancia;
        return new LinhaDeCobranca(
            o.OrganizacaoId,
            o.Nome,
            o.PlanoNome,
            o.PrecoEmCentavos,
            o.ValorEmCentavos,
            vencimento,
            vencimento <= agora ? (int)Math.Floor((agora - vencimento).TotalDays) : 0,
            fim is { } f && f > agora ? (int)Math.Ceiling((f - agora).TotalDays) : 0,
            fim,
            vencimento > agora ? (int)Math.Ceiling((vencimento - agora).TotalDays) : 0);
    }
}
