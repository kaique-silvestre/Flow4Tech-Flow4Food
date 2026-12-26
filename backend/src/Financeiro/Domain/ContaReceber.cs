namespace Flow4Tech.Financeiro.Domain;

/// <summary>
/// A receivable (F4-0301). <c>Repasse</c> is what an operator still owes of a card or voucher payment: gross, fee and net are frozen from the payment (the method changing its fee later touches nothing) and
/// <c>PrevistoEm</c> is the day the operator should pay. <c>BrutoCentavos</c> is what is still charged (a refund lowers it, <c>AbatidoCentavos</c> keeps what was taken off).
/// </summary>
public sealed record ContaReceber(
    Guid Id,
    Guid UnidadeId,
    string Origem,
    Guid? PagamentoId,
    string? Operadora,
    string? MetodoNome,
    long BrutoCentavos,
    long AbatidoCentavos,
    int TaxaBp,
    long TaxaFixaCentavos,
    long TaxaCentavos,
    long LiquidoCentavos,
    int PrazoDias,
    bool PrazoUtil,
    DateOnly PrevistoEm,
    string Situacao,
    DateTimeOffset CriadaEm,
    string? Descricao = null,
    Guid? CategoriaId = null,
    long RecebidoCentavos = 0,
    string? CanceladaMotivo = null,
    Guid? CriadaPor = null);

/// <summary>The receivables of one operator due the same day: what the machine statement shows as one deposit.</summary>
public sealed record RepasseAgrupado(string Operadora, DateOnly PrevistoEm, int Quantidade, long BrutoCentavos, long TaxaCentavos, long LiquidoCentavos);

/// <summary>One line of the unified list of receivables: an operator payout, a hand-entered receivable or a credit sale. <c>Situacao</c> is prevista, recebida, atrasada or cancelada.</summary>
public sealed record ItemAReceber(string Origem, Guid Id, string Descricao, DateOnly VenceEm, long ValorCentavos, long RecebidoCentavos, long SaldoCentavos, string Situacao, int DiasDeAtraso, Guid? ClienteId, string? ClienteNome);

public sealed record TotalPorSituacao(string Situacao, int Quantidade, long ValorCentavos, long SaldoCentavos);

/// <summary>Pure rules of the receivables beyond the operator payout: hand-entered receivables and the unified view (F4-0302).</summary>
public static class RegrasDeContaAReceber
{
    public const string Avulsa = "avulsa";

    public const string Fiado = "fiado";

    public const string Prevista = "prevista";

    public const string Recebida = "recebida";

    public const string Atrasada = "atrasada";

    public const string CanceladaNaLista = "cancelada";

    public const string OrigemLancamento = "conta-receber";

    public static readonly IReadOnlyList<string> Situacoes = [Prevista, Atrasada, Recebida, CanceladaNaLista];

    public static bool DescricaoValida(string? descricao) => descricao is { Length: >= 3 and <= 200 } && descricao == descricao.Trim();

    public static bool MotivoValido(string? motivo) => motivo is { Length: >= 3 and <= 200 } && motivo == motivo.Trim();

    /// <summary>What is still to come in of a receivable of which <paramref name="recebidoCentavos"/> already came in.</summary>
    public static long Saldo(long brutoCentavos, long recebidoCentavos) => Math.Max(0, brutoCentavos - recebidoCentavos);

    /// <summary>A (partial) receipt is from one cent up to what is still owed.</summary>
    public static bool RecebimentoValido(long valorCentavos, long saldoCentavos) => valorCentavos >= 1 && valorCentavos <= saldoCentavos;

    /// <summary>The situation a person reads: an open receivable past its due date is atrasada, a settled one recebida.</summary>
    public static string Situacao(string situacaoGravada, long saldoCentavos, DateOnly venceEm, DateOnly hoje) => situacaoGravada switch
    {
        RegrasDeRepasse.Cancelada => CanceladaNaLista,
        RegrasDeRepasse.Baixada => Recebida,
        _ when saldoCentavos <= 0 => Recebida,
        _ => venceEm < hoje ? Atrasada : Prevista,
    };

    public static int DiasDeAtraso(string situacao, DateOnly venceEm, DateOnly hoje) => situacao == Atrasada ? hoje.DayNumber - venceEm.DayNumber : 0;

    /// <summary>Adds the totals of the settled and cancelled receivables, by stored situation, to those of the list.</summary>
    public static IReadOnlyList<TotalPorSituacao> Somar(IReadOnlyList<TotalPorSituacao> totais, IReadOnlyList<TotalPorSituacao> encerradas)
    {
        ArgumentNullException.ThrowIfNull(totais);
        ArgumentNullException.ThrowIfNull(encerradas);
        return [.. totais.Select(t => encerradas.Where(e => Situacao(e.Situacao, 0, default, default) == t.Situacao).Aggregate(t, (a, e) => a with { Quantidade = a.Quantidade + e.Quantidade, ValorCentavos = a.ValorCentavos + e.ValorCentavos }))];
    }

    /// <summary>The count and the sums of each situation (the four of them, always, in a fixed order).</summary>
    public static IReadOnlyList<TotalPorSituacao> Totais(IEnumerable<ItemAReceber> itens)
    {
        ArgumentNullException.ThrowIfNull(itens);
        var lista = itens.ToList();
        return [.. Situacoes.Select(s => new TotalPorSituacao(s, lista.Count(i => i.Situacao == s), lista.Where(i => i.Situacao == s).Sum(i => i.ValorCentavos), lista.Where(i => i.Situacao == s).Sum(i => i.SaldoCentavos)))];
    }
}

/// <summary>Pure rules of the settlement of operators (F4-0301).</summary>
public static class RegrasDeRepasse
{
    public const string Repasse = "repasse";

    public const string Aberta = "aberta";

    public const string Baixada = "baixada";

    public const string Cancelada = "cancelada";

    public const string OrigemLancamento = "repasse";

    public const string OrigemLancamentoDoAjuste = "repasse-ajuste";

    /// <summary>The fee of a gross amount: the percentage rounded once, half away from zero, plus the fixed fee, never above the gross (the net is never negative).</summary>
    public static long Taxa(long brutoCentavos, int taxaBp, long taxaFixaCentavos)
    {
        if (brutoCentavos <= 0)
        {
            return 0;
        }

        var percentual = (long)Math.Round((decimal)brutoCentavos * taxaBp / 10_000m, 0, MidpointRounding.AwayFromZero);
        return Math.Min(brutoCentavos, percentual + taxaFixaCentavos);
    }

    /// <summary>What the operator pays: gross minus <see cref="Taxa"/>, so net plus fee is always the gross.</summary>
    public static long Liquido(long brutoCentavos, int taxaBp, long taxaFixaCentavos) => Math.Max(brutoCentavos, 0) - Taxa(brutoCentavos, taxaBp, taxaFixaCentavos);

    /// <summary>The due date: <paramref name="dias"/> calendar days after the sale, or business days (Monday to Friday, no holidays in this version) when <paramref name="util"/>. A business term always lands on a weekday, even D+0 on a Saturday.</summary>
    public static DateOnly Vencimento(DateOnly venda, int dias, bool util)
    {
        if (!util)
        {
            return venda.AddDays(dias);
        }

        var data = venda;
        for (var restantes = dias; restantes > 0; restantes--)
        {
            data = data.AddDays(1);
            while (FimDeSemana(data))
            {
                data = data.AddDays(1);
            }
        }

        while (FimDeSemana(data))
        {
            data = data.AddDays(1);
        }

        return data;
    }

    /// <summary>The gross left after a refund of <paramref name="estornoCentavos"/> (positive), never below zero.</summary>
    public static long BrutoApos(long brutoCentavos, long estornoCentavos) => Math.Max(brutoCentavos - Math.Abs(estornoCentavos), 0);

    /// <summary>The settlement difference: received minus expected (negative: the operator paid less).</summary>
    public static long Diferenca(long recebidoCentavos, long previstoCentavos) => recebidoCentavos - previstoCentavos;

    private static bool FimDeSemana(DateOnly data) => data.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
}
