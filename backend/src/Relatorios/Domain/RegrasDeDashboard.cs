namespace Flow4Tech.Relatorios.Domain;

/// <summary>The four windows of the scoreboard, in operating days (both ends inclusive).</summary>
public sealed record JanelasDoPlacar(DateOnly Hoje, DateOnly Ontem, DateOnly MesDe, DateOnly MesAnteriorDe, DateOnly MesAnteriorAte);

/// <summary>Pure rules of the dashboard (F4-0231): the widget catalog, which widgets a person ends up with, the scoreboard windows and the age of a shift.</summary>
public static class RegrasDeDashboard
{
    public const string Placar = "placar";

    public const string SaudeDoDia = "saude-do-dia";

    public const string ComandasAbertas = "comandas-abertas";

    public const string PorHora = "por-hora";

    public const string MapaDeCalor = "mapa-de-calor";

    public const string FormasDePagamento = "formas-de-pagamento";

    public const string Garcons = "garcons";

    public const string TopProdutos = "top-produtos";

    public const string EstoqueEmAtencao = "estoque-atencao";

    public const string ComprasAgendadas = "compras-agendadas";

    public const string CortesiasEPerdas = "cortesias-e-perdas";

    public const string Comissoes = "comissoes";

    public const string HistoricoDiario = "historico-diario";

    public const string ResumoAnual = "resumo-anual";

    /// <summary>Every widget, in the order the screen shows them.</summary>
    public static IReadOnlyList<string> Widgets { get; } =
    [
        Placar, SaudeDoDia, ComandasAbertas, PorHora, MapaDeCalor, FormasDePagamento, Garcons, TopProdutos, EstoqueEmAtencao, ComprasAgendadas, CortesiasEPerdas, Comissoes, HistoricoDiario, ResumoAnual,
    ];

    /// <summary>A shift open for this long (or more) is flagged on the to-do list.</summary>
    public const int CaixaAbertoHoras = 12;

    /// <summary>A bill due within this many days (today included) is "vencendo".</summary>
    public const int DiasParaVencer = 3;

    /// <summary>How many rows a ranking or a list of the dashboard carries.</summary>
    public const int LinhasDeRanking = 5;

    /// <summary>The widget keys as sent, in catalog order and without repeats; null when any key is not a widget (nothing is guessed).</summary>
    public static IReadOnlyList<string>? Normalizar(IEnumerable<string>? pedidos)
    {
        if (pedidos is null)
        {
            return null;
        }

        var lista = pedidos.ToList();
        return lista.All(p => Widgets.Contains(p)) ? [.. Widgets.Where(lista.Contains)] : null;
    }

    /// <summary>
    /// What a person is configured to see. <paramref name="perfisDaPessoa"/> is how many custom profiles they hold; a profile with no stored choice means "default: everything", so if ANY of them has no choice
    /// (or they hold none) every widget is on. Otherwise it is the union of the choices. The permission filter comes after.
    /// </summary>
    public static IReadOnlyList<string> Configurados(int perfisDaPessoa, IEnumerable<IReadOnlyList<string>> escolhas)
    {
        ArgumentNullException.ThrowIfNull(escolhas);
        var todas = escolhas.ToList();
        return perfisDaPessoa <= 0 || todas.Count < perfisDaPessoa ? Widgets : [.. Widgets.Where(w => todas.Any(c => c.Contains(w)))];
    }

    public static JanelasDoPlacar Janelas(DateOnly hoje)
    {
        var primeiro = new DateOnly(hoje.Year, hoje.Month, 1);
        var anterior = primeiro.AddMonths(-1);
        return new JanelasDoPlacar(hoje, hoje.AddDays(-1), primeiro, anterior, primeiro.AddDays(-1));
    }

    public static int Minutos(DateTimeOffset desde, DateTimeOffset agora) => (int)Math.Max(0, Math.Floor((agora - desde).TotalMinutes));

    public static bool CaixaAntigo(DateTimeOffset abertoEm, DateTimeOffset agora) => agora - abertoEm >= TimeSpan.FromHours(CaixaAbertoHoras);
}
