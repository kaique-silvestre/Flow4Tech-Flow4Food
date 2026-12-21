namespace Flow4Tech.Plataforma.Domain;

/// <summary>One closed catalog entry: the areas of the app menu that can be switched, in code.</summary>
public sealed record FuncionalidadeDoCatalogo(string Chave, string Nome, string Grupo);

/// <summary>The switchable areas of the app (closed list, F4-0283). The plan column arrives with F4-0285.</summary>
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

    public static IReadOnlyList<FuncionalidadeDoCatalogo> Todas { get; } =
    [
        new(Dashboard, "Dashboard", "Operação"),
        new(PainelAoVivo, "Painel ao vivo", "Operação"),
        new(Comandas, "Comandas", "Operação"),
        new(Mesas, "Mesas", "Operação"),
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
    ];

    public static bool Existe(string? chave) => chave is not null && Todas.Any(f => f.Chave == chave);
}

/// <summary>A stored rule. <see cref="OrganizacaoId"/> null = all organizations; with only the organization = that organization; with the unit too = the exception of that unit.</summary>
public sealed record RegraDeFuncionalidade(string Funcionalidade, Guid? OrganizacaoId, Guid? UnidadeId, bool Ligada, string Motivo, Guid AdministradorId, DateTimeOffset AlteradaEm);

/// <summary>The pure resolution: unit exception, then the organization's rule, then the rule for all, then the default (on). Nothing else decides.</summary>
public static class ResolucaoDeFuncionalidades
{
    public static bool Efetiva(string chave, IEnumerable<RegraDeFuncionalidade> regras, Guid organizacaoId, Guid? unidadeId)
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

        return daChave.FirstOrDefault(r => r.OrganizacaoId is null) is { } global ? global.Ligada : true;
    }

    public static IReadOnlySet<string> Ligadas(IEnumerable<RegraDeFuncionalidade> regras, Guid organizacaoId, Guid? unidadeId)
    {
        var lista = regras.ToList();
        return CatalogoDeFuncionalidades.Todas.Where(f => Efetiva(f.Chave, lista, organizacaoId, unidadeId)).Select(f => f.Chave).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// How many organizations change their state (at organization level) when <paramref name="nova"/> replaces <paramref name="antes"/>. For a rule of one unit: 1 when that unit's answer changes, else 0.
    /// <paramref name="antes"/> is the full set of current rules; <paramref name="nova"/> null removes the rule at that level.
    /// </summary>
    public static int Afetadas(IReadOnlyCollection<RegraDeFuncionalidade> antes, string chave, Guid? organizacaoId, Guid? unidadeId, bool? ligada, IEnumerable<Guid> organizacoes)
    {
        ArgumentNullException.ThrowIfNull(antes);
        ArgumentNullException.ThrowIfNull(organizacoes);
        var depois = antes.Where(r => !(r.Funcionalidade == chave && r.OrganizacaoId == organizacaoId && r.UnidadeId == unidadeId)).ToList();
        if (ligada is { } valor)
        {
            depois.Add(new RegraDeFuncionalidade(chave, organizacaoId, unidadeId, valor, "", Guid.Empty, DateTimeOffset.MinValue));
        }

        if (unidadeId is { } u)
        {
            return Efetiva(chave, antes, organizacaoId!.Value, u) != Efetiva(chave, depois, organizacaoId.Value, u) ? 1 : 0;
        }

        return organizacoes.Count(o => (organizacaoId is null || organizacaoId == o) && Efetiva(chave, antes, o, null) != Efetiva(chave, depois, o, null));
    }
}
