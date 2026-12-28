namespace Flow4Tech.Plataforma.Domain;

/// <summary>One closed catalog entry: the areas of the app that can be switched, in code. <paramref name="LigadaPorPadrao"/> is its state while no rule names it (the optional areas of phase 8 are born off).</summary>
public sealed record FuncionalidadeDoCatalogo(string Chave, string Nome, string Grupo, bool LigadaPorPadrao = true);

/// <summary>The switchable areas of the app (closed list, F4-0283). A rule may aim at all organizations, at a plan (F4-0287), at one organization or at one unit.</summary>
public static class CatalogoDeFuncionalidades
{
    public const string Comandas = "comandas";
    public const string Mesas = "mesas";
    public const string Caixa = "caixa";
    public const string Cardapio = "cardapio";
    public const string Clientes = "clientes";
    public const string Reservas = "reservas";
    public const string Estoque = "estoque";
    public const string Compras = "compras";
    public const string Financeiro = "financeiro";
    public const string Relatorios = "relatorios";
    public const string Dashboard = "dashboard";
    public const string PainelAoVivo = "painel-ao-vivo";
    public const string Promocoes = "promocoes";
    public const string Equipe = "equipe";
    public const string Calendario = "calendario";
    public const string Cozinha = "cozinha";
    public const string Orcamento = "orcamento";
    public const string Margem = "margem";
    public const string ResultadoDeEvento = "resultado-de-evento";
    public const string Assistente = "assistente";

    public static IReadOnlyList<FuncionalidadeDoCatalogo> Todas { get; } =
    [
        new(Dashboard, "Dashboard", "Operação"),
        new(PainelAoVivo, "Painel ao vivo", "Operação"),
        new(Comandas, "Comandas", "Operação"),
        new(Mesas, "Mesas", "Operação"),
        new(Cozinha, "Cozinha e bar", "Operação"),
        new(Cardapio, "Cardápio", "Operação"),
        new(Clientes, "Clientes", "Operação"),
        new(Reservas, "Reservas", "Operação"),
        new(Estoque, "Estoque", "Gestão"),
        new(Compras, "Compras", "Gestão"),
        new(Financeiro, "Financeiro", "Gestão"),
        new(Caixa, "Caixa", "Gestão"),
        new(Relatorios, "Relatórios e resumo do dia", "Gestão"),
        new(Promocoes, "Promoções", "Gestão"),
        new(Equipe, "Equipe e comissões", "Gestão"),
        new(Calendario, "Calendário", "Gestão"),
        new(Orcamento, "Orçamento", "Gestão", LigadaPorPadrao: false),
        new(Margem, "Lucro por produto", "Gestão", LigadaPorPadrao: false),
        new(ResultadoDeEvento, "Resultado por evento", "Gestão", LigadaPorPadrao: false),
        new(Assistente, "Assistente de IA", "Gestão", LigadaPorPadrao: false),
    ];

    /// <summary>The state of the area while no rule names it; an unknown key is on, as before the areas had a default.</summary>
    public static bool LigadaPorPadrao(string chave) => Todas.FirstOrDefault(f => f.Chave == chave)?.LigadaPorPadrao ?? true;

    public static bool Existe(string? chave) => chave is not null && Todas.Any(f => f.Chave == chave);
}

/// <summary>
/// A stored rule. <see cref="OrganizacaoId"/> and <see cref="PlanoId"/> null = all organizations; <see cref="PlanoId"/> = the organizations of that plan (F4-0287); only the organization = that organization; with the unit
/// too = the exception of that unit. A rule never names a plan and an organization at once.
/// </summary>
public sealed record RegraDeFuncionalidade(string Funcionalidade, Guid? OrganizacaoId, Guid? UnidadeId, bool Ligada, string Motivo, Guid AdministradorId, DateTimeOffset AlteradaEm, Guid? PlanoId = null)
{
    public bool ParaTodas => OrganizacaoId is null && PlanoId is null;
}

/// <summary>The pure resolution: unit exception, then the organization's rule, then the rule of its plan, then the rule for all, then the default of the area in the catalog. Nothing else decides.</summary>
public static class ResolucaoDeFuncionalidades
{
    public static bool Efetiva(string chave, IEnumerable<RegraDeFuncionalidade> regras, Guid organizacaoId, Guid? unidadeId, Guid? planoId = null)
    {
        ArgumentNullException.ThrowIfNull(regras);
        var daChave = regras.Where(r => r.Funcionalidade == chave).ToList();
        if (unidadeId is { } u && daChave.FirstOrDefault(r => r.OrganizacaoId == organizacaoId && r.UnidadeId == u) is { } daUnidade)
        {
            return daUnidade.Ligada;
        }

        if (daChave.FirstOrDefault(r => r.OrganizacaoId == organizacaoId && r.UnidadeId is null) is { } daOrganizacao)
        {
            return daOrganizacao.Ligada;
        }

        if (planoId is { } p && daChave.FirstOrDefault(r => r.PlanoId == p) is { } doPlano)
        {
            return doPlano.Ligada;
        }

        return daChave.FirstOrDefault(r => r.ParaTodas) is { } global ? global.Ligada : CatalogoDeFuncionalidades.LigadaPorPadrao(chave);
    }

    public static IReadOnlySet<string> Ligadas(IEnumerable<RegraDeFuncionalidade> regras, Guid organizacaoId, Guid? unidadeId, Guid? planoId = null)
    {
        var lista = regras.ToList();
        return CatalogoDeFuncionalidades.Todas.Where(f => Efetiva(f.Chave, lista, organizacaoId, unidadeId, planoId)).Select(f => f.Chave).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// How many organizations change their state (at organization level) when the rule at the level (<paramref name="organizacaoId"/>, <paramref name="unidadeId"/>, <paramref name="planoId"/>) becomes
    /// <paramref name="ligada"/> (null removes it). For a rule of one unit: 1 when that unit's answer changes, else 0. <paramref name="organizacoes"/> maps every organization to its plan (null = none).
    /// </summary>
    public static int Afetadas(IReadOnlyCollection<RegraDeFuncionalidade> antes, string chave, Guid? organizacaoId, Guid? unidadeId, bool? ligada, IReadOnlyDictionary<Guid, Guid?> organizacoes, Guid? planoId = null)
    {
        ArgumentNullException.ThrowIfNull(antes);
        ArgumentNullException.ThrowIfNull(organizacoes);
        var depois = antes.Where(r => !(r.Funcionalidade == chave && r.OrganizacaoId == organizacaoId && r.UnidadeId == unidadeId && r.PlanoId == planoId)).ToList();
        if (ligada is { } valor)
        {
            depois.Add(new RegraDeFuncionalidade(chave, organizacaoId, unidadeId, valor, "", Guid.Empty, DateTimeOffset.MinValue, planoId));
        }

        if (unidadeId is { } u)
        {
            var plano = organizacoes.GetValueOrDefault(organizacaoId!.Value);
            return Efetiva(chave, antes, organizacaoId.Value, u, plano) != Efetiva(chave, depois, organizacaoId.Value, u, plano) ? 1 : 0;
        }

        return organizacoes.Count(o => (organizacaoId is null || organizacaoId == o.Key) && (planoId is null || planoId == o.Value) && Efetiva(chave, antes, o.Key, null, o.Value) != Efetiva(chave, depois, o.Key, null, o.Value));
    }
}
