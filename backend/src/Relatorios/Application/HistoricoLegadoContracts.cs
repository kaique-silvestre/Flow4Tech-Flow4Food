using Flow4Tech.Relatorios.Domain;

namespace Flow4Tech.Relatorios.Application;

/// <summary>
/// One line of the breakdown of an imported day. <c>ReferenciaId</c> is the current product, payment method or account the name matched when it was imported (null: the name stays as text);
/// <c>MetodoChave</c> is the key of the matched payment method (what the read model keeps per payment). <c>Quantidade</c> is units for a product, payments for a method, comandas for a waiter.
/// </summary>
public sealed record LinhaLegada(string Dimensao, string Nome, string NomeChave, Guid? ReferenciaId, string? MetodoChave, long Quantidade, long ValorCentavos);

/// <summary>An imported day of one unit: the total sold and, when the sheet had them, the number of comandas and the three breakdowns (separate views of the same total).</summary>
public sealed record DiaLegado(DateOnly Dia, long TotalCentavos, int? Comandas, IReadOnlyList<LinhaLegada> Linhas);

/// <summary>
/// An imported day of the period seen by a report. <c>EmConflito</c>: the new system's read model ALSO has something on that day (a late event, a rebuild, two processes at once), so the imported numbers of the day stay
/// out of every report. <c>TemProdutos</c>, <c>TemMetodos</c> and <c>TemGarcons</c>: the sheet gave lines of that view for the day; <c>GarconsSemComandas</c>: a waiter line has money and no number of comandas.
/// </summary>
public sealed record DiaLegadoDoPeriodo(DateOnly Dia, long TotalCentavos, int? Comandas, bool EmConflito, bool TemProdutos, bool TemMetodos, bool TemGarcons, bool GarconsSemComandas)
{
    public bool Tem(string dimensao) => dimensao switch
    {
        DimensoesDoLegado.Produto => TemProdutos,
        DimensoesDoLegado.Metodo => TemMetodos,
        _ => TemGarcons,
    };
}

/// <summary>
/// Port: the history imported from the old system (F4-0254), in its OWN tables of the read model (<c>relatorio_legado_*</c>): never comandas, payments, sales events or audit entries, and the rebuild of the read
/// model does not touch them. Runs inside a unit of work; RLS filters. The reads for the importer do not turn the transaction read-only (the apply writes next); the reads of the reports do.
/// </summary>
public interface IHistoricoLegadoStore
{
    /// <summary>The imported days among <paramref name="dias"/>, with their lines.</summary>
    Task<IReadOnlyList<DiaLegado>> DiasAsync(Guid organizationId, Guid unitId, IReadOnlyCollection<DateOnly> dias, CancellationToken cancellationToken);

    /// <summary>The days among <paramref name="dias"/> that already have anything in the new system's read model (a comanda opened, closed or cancelled, a payment or a refund).</summary>
    Task<IReadOnlySet<DateOnly>> DiasComVendaNovaAsync(Guid organizationId, Guid unitId, IReadOnlyCollection<DateOnly> dias, CancellationToken cancellationToken);

    /// <summary>False when the day is already there (a concurrent import): nothing is written then.</summary>
    Task<bool> GravarDiaAsync(Guid organizationId, Guid unitId, DiaLegado dia, Guid usuarioId, DateTimeOffset quando, CancellationToken cancellationToken);

    /// <summary>Deletes the days and their lines; returns how many days went.</summary>
    Task<int> ExcluirDiasAsync(Guid organizationId, Guid unitId, IReadOnlyCollection<DateOnly> dias, CancellationToken cancellationToken);

    /// <summary>The imported days of the period, oldest first, each with what it has and whether the new system also has sales on it.</summary>
    Task<IReadOnlyList<DiaLegadoDoPeriodo>> DiasDoPeriodoAsync(Guid organizationId, Guid unitId, DateOnly de, DateOnly ate, CancellationToken cancellationToken);

    /// <summary>The names of the units among <paramref name="ids"/> (a unit that is gone has no entry).</summary>
    Task<IReadOnlyDictionary<Guid, string>> NomesDeUnidadesAsync(Guid organizationId, IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>The imported day with its lines, or null.</summary>
    Task<DiaLegado?> DiaAsync(Guid organizationId, Guid unitId, DateOnly dia, CancellationToken cancellationToken);

    /// <summary>One breakdown of the period summed by what the line points to (the matched product or account, else the name as text). Days in conflict with the new system's sales are left out.</summary>
    Task<IReadOnlyList<LinhaLegada>> SomaPorDimensaoAsync(Guid organizationId, Guid unitId, DateOnly de, DateOnly ate, string dimensao, CancellationToken cancellationToken);
}

/// <summary>Why the imported figures are not (all) in a report.</summary>
public static class MotivosDeLegado
{
    /// <summary>A filter (waiter, method, operator, category) narrows the report to something the daily totals cannot be cut by.</summary>
    public const string Filtro = "filtro";

    /// <summary>The report is made of data the old system's summary does not carry (cash shifts, frozen cost, paid expenses, comandas, losses).</summary>
    public const string SemDados = "legado-sem-dados";

    /// <summary>An imported day of the period has no line of the view the report is about (products, methods or waiters): that view undercounts the day.</summary>
    public const string SemAbertura = "sem-abertura";

    /// <summary>Imported money without the number of comandas: an average ticket would divide it by only the new comandas, so none is given.</summary>
    public const string SemComandas = "sem-comandas";

    /// <summary>The day has an imported total AND sales of the new system: only the new ones count.</summary>
    public const string DiaEmConflito = "dia-em-conflito";

    /// <summary>Most serious first: the order <see cref="OrigemDoPeriodo.Motivo"/> picks from.</summary>
    public static IReadOnlyList<string> Prioridade { get; } = [DiaEmConflito, SemComandas, SemAbertura, Filtro, SemDados];
}

/// <summary>
/// The origin of the numbers of a period (F4-0254). <c>Origem</c> is where the figures of the report come from: <c>novo</c>, <c>legado</c> (only the old system's summary) or <c>misto</c> (both). <c>DiasImportados</c> counts the
/// days of the period that came from the old system. <c>IncluiLegado</c>: some of those days are inside the figures of this report. <c>Completo</c> is false when the figures undercount or cannot be trusted as whole;
/// <c>Motivo</c> is the most serious reason and <c>Motivos</c> all of them (<see cref="MotivosDeLegado"/>); <c>DiasEmConflito</c> lists the imported days left out because the new system also has sales on them.
/// </summary>
public sealed record OrigemDoPeriodo(string Origem, int DiasImportados, bool IncluiLegado, bool Completo, string? Motivo, IReadOnlyList<string> Motivos, IReadOnlyList<DateOnly> DiasEmConflito)
{
    public static OrigemDoPeriodo Sem { get; } = new(OrigensDeRelatorio.Novo, 0, false, true, null, [], []);

    /// <summary>The report carries the imported days (except the ones in conflict, which it lists); <paramref name="motivos"/> are the other reasons the figures are not whole.</summary>
    public static OrigemDoPeriodo Incluido(IReadOnlyList<DiaLegadoDoPeriodo> dias, bool temNovo, IEnumerable<string>? motivos = null)
    {
        ArgumentNullException.ThrowIfNull(dias);
        if (dias.Count == 0)
        {
            return Sem;
        }

        var conflitos = dias.Where(d => d.EmConflito).Select(d => d.Dia).Order().ToList();
        var lista = MotivosDeLegado.Prioridade.Where(m => (motivos ?? []).Contains(m) || (m == MotivosDeLegado.DiaEmConflito && conflitos.Count > 0)).ToList();
        var incluidos = dias.Count - conflitos.Count > 0;
        return new OrigemDoPeriodo(OrigensDeRelatorio.De(temNovo || conflitos.Count > 0, incluidos), dias.Count, incluidos, lista.Count == 0, lista.FirstOrDefault(), lista, conflitos);
    }

    /// <summary>The report cannot carry the imported days: it is incomplete when the period has any.</summary>
    public static OrigemDoPeriodo NaoCobre(IReadOnlyList<DiaLegadoDoPeriodo> dias, string motivo)
    {
        ArgumentNullException.ThrowIfNull(dias);
        return dias.Count == 0 ? Sem : new OrigemDoPeriodo(OrigensDeRelatorio.Novo, dias.Count, false, false, motivo, [motivo], []);
    }
}

/// <summary>The imported breakdown of a day, each a separate view of <c>TotalCentavos</c> (never added together). <c>SemAbertura</c> names the views the sheet gave no line for.</summary>
public sealed record VendasLegadasDoDia(long TotalCentavos, int? Comandas, IReadOnlyList<LinhaLegada> PorProduto, IReadOnlyList<LinhaLegada> PorMetodo, IReadOnlyList<LinhaLegada> PorGarcom, IReadOnlyList<string> SemAbertura);
