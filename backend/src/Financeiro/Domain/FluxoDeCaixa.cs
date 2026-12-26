namespace Flow4Tech.Financeiro.Domain;

/// <summary>One line of the cash flow: a ledger posting (realized) or an open bill or receivable (projected). <c>ValorCentavos</c> is signed (in positive, out negative).</summary>
public sealed record MovimentoDoFluxo(DateOnly Data, long ValorCentavos, string Origem, Guid? OrigemId, string Descricao, bool Projetado);

/// <summary>One week or month of the flow. Entries and exits are positive magnitudes; <c>DiaNegativo</c> is true when some day of it, today or later, ends with a projected balance below zero.</summary>
public sealed record PeriodoDoFluxo(DateOnly Inicio, DateOnly Fim, long SaldoInicialCentavos, long RealizadoEntradasCentavos, long RealizadoSaidasCentavos, long ProjetadoEntradasCentavos, long ProjetadoSaidasCentavos, long SaldoFinalCentavos, bool DiaNegativo);

/// <summary>A day, today or later, whose closing projected balance is negative.</summary>
public sealed record DiaNegativoDoFluxo(DateOnly Data, long SaldoCentavos);

public sealed record FluxoDeCaixa(DateOnly De, DateOnly Ate, long SaldoInicialCentavos, long SaldoFinalCentavos, IReadOnlyList<PeriodoDoFluxo> Periodos, IReadOnlyList<DiaNegativoDoFluxo> DiasNegativos);

public static class RegrasDeFluxoDeCaixa
{
    public const string Semana = "semana";

    public const string Mes = "mes";

    public const int DiasMaximos = 366;

    public static bool AgrupamentoValido(string? agrupar) => agrupar is Semana or Mes;

    /// <summary>First day of the week (Monday) or of the month that holds the date.</summary>
    public static DateOnly InicioDoPeriodo(DateOnly data, string agrupar) =>
        agrupar == Mes ? new DateOnly(data.Year, data.Month, 1) : data.AddDays(-(((int)data.DayOfWeek + 6) % 7));

    /// <summary>
    /// A bill or receivable due before today is expected today (it is late, not gone). Realized lines stay on their cash date.
    /// </summary>
    public static DateOnly DataProjetada(DateOnly venceEm, DateOnly hoje) => venceEm < hoje ? hoje : venceEm;

    /// <summary>
    /// Builds the flow of [de, ate]. <c>saldoInicialCentavos</c> is the balance of the accounts before <c>de</c>. Projected lines dated before <c>de</c> (only when the period starts after today) roll into the opening balance.
    /// The balance walks day by day (realized and projected alike); a day from today on that closes negative is listed and marks its period.
    /// </summary>
    public static FluxoDeCaixa Montar(DateOnly de, DateOnly ate, string agrupar, long saldoInicialCentavos, IEnumerable<MovimentoDoFluxo> movimentos, DateOnly hoje)
    {
        ArgumentNullException.ThrowIfNull(movimentos);
        var todos = movimentos.ToList();
        var abertura = saldoInicialCentavos + todos.Where(m => m.Projetado && m.Data < de).Sum(m => m.ValorCentavos);
        var dentro = todos.Where(m => m.Data >= de && m.Data <= ate).ToList();
        var periodos = new List<PeriodoDoFluxo>();
        var negativos = new List<DiaNegativoDoFluxo>();
        var saldo = abertura;
        var inicio = de;
        while (inicio <= ate)
        {
            var fim = agrupar == Mes ? new DateOnly(inicio.Year, inicio.Month, 1).AddMonths(1).AddDays(-1) : InicioDoPeriodo(inicio, Semana).AddDays(6);
            if (fim > ate)
            {
                fim = ate;
            }

            var doPeriodo = dentro.Where(m => m.Data >= inicio && m.Data <= fim).ToList();
            var saldoInicial = saldo;
            var dia = false;
            for (var d = inicio; d <= fim; d = d.AddDays(1))
            {
                saldo += doPeriodo.Where(m => m.Data == d).Sum(m => m.ValorCentavos);
                if (d >= hoje && saldo < 0)
                {
                    negativos.Add(new DiaNegativoDoFluxo(d, saldo));
                    dia = true;
                }
            }

            periodos.Add(new PeriodoDoFluxo(
                inicio,
                fim,
                saldoInicial,
                doPeriodo.Where(m => !m.Projetado && m.ValorCentavos > 0).Sum(m => m.ValorCentavos),
                -doPeriodo.Where(m => !m.Projetado && m.ValorCentavos < 0).Sum(m => m.ValorCentavos),
                doPeriodo.Where(m => m.Projetado && m.ValorCentavos > 0).Sum(m => m.ValorCentavos),
                -doPeriodo.Where(m => m.Projetado && m.ValorCentavos < 0).Sum(m => m.ValorCentavos),
                saldo,
                dia));
            inicio = fim.AddDays(1);
        }

        return new FluxoDeCaixa(de, ate, abertura, saldo, periodos, negativos);
    }
}
