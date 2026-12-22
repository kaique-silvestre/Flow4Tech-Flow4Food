namespace Flow4Tech.Plataforma.Domain;

/// <summary>
/// The five factory profiles of the platform administrators (catalog 02d section 4) as data: profile key -> permissions. The key is what is stored in <c>plataforma_administradores.perfil</c>.
/// Nothing branches on a key: the platform engine (<c>AutorizacaoDaPlataforma</c>) reads this table and answers allow or deny. The super admin has EVERY permission (no restriction, protected).
/// </summary>
public static class PerfisDaPlataforma
{
    public const string Super = "super";
    public const string Suporte = "suporte";
    public const string Financeiro = "financeiro";
    public const string Operacoes = "operacoes";
    public const string Leitura = "leitura";

    private static readonly Dictionary<string, IReadOnlySet<string>> Fabrica = new(StringComparer.Ordinal)
    {
        [Super] = new HashSet<string>(PermissoesDaPlataforma.Todas, StringComparer.Ordinal),
        [Suporte] = Set(
            PermissoesDaPlataforma.PlataformaVer, PermissoesDaPlataforma.OrganizacaoVer, PermissoesDaPlataforma.OrganizacaoEditar, PermissoesDaPlataforma.UsuarioOrganizacaoGerenciar,
            PermissoesDaPlataforma.AssinaturaVer, PermissoesDaPlataforma.UnidadeOrganizacaoCriar, PermissoesDaPlataforma.SuporteImpersonar, PermissoesDaPlataforma.AuditoriaPlataformaVer),
        [Financeiro] = Set(
            PermissoesDaPlataforma.PlataformaVer, PermissoesDaPlataforma.OrganizacaoVer, PermissoesDaPlataforma.PlanoGerenciar, PermissoesDaPlataforma.CobrancaVer, PermissoesDaPlataforma.CobrancaAjustar,
            PermissoesDaPlataforma.AssinaturaVer, PermissoesDaPlataforma.AssinaturaIniciarTeste, PermissoesDaPlataforma.AssinaturaProrrogarTeste, PermissoesDaPlataforma.AssinaturaConverter,
            PermissoesDaPlataforma.AssinaturaConcederCortesia, PermissoesDaPlataforma.AssinaturaRegistrarPagamento, PermissoesDaPlataforma.AssinaturaAgendarMudanca,
            PermissoesDaPlataforma.AssinaturaExcecaoManual, PermissoesDaPlataforma.AssinaturaSuspender, PermissoesDaPlataforma.AssinaturaReativar, PermissoesDaPlataforma.AssinaturaCancelar,
            PermissoesDaPlataforma.UnidadeOrganizacaoDefinirLimite, PermissoesDaPlataforma.AuditoriaPlataformaVer),
        [Operacoes] = Set(
            PermissoesDaPlataforma.PlataformaVer, PermissoesDaPlataforma.OrganizacaoVer, PermissoesDaPlataforma.OrganizacaoCriar, PermissoesDaPlataforma.OrganizacaoEditar,
            PermissoesDaPlataforma.AssinaturaVer, PermissoesDaPlataforma.AssinaturaIniciarTeste, PermissoesDaPlataforma.AssinaturaProrrogarTeste, PermissoesDaPlataforma.AssinaturaSuspender,
            PermissoesDaPlataforma.AssinaturaBloquear, PermissoesDaPlataforma.AssinaturaReativar, PermissoesDaPlataforma.UnidadeOrganizacaoCriar, PermissoesDaPlataforma.FeatureFlagGerenciar,
            PermissoesDaPlataforma.ComunicadoPublicar, PermissoesDaPlataforma.AuditoriaPlataformaVer, PermissoesDaPlataforma.OperacaoVerFilasEJobs),
        [Leitura] = Set(
            PermissoesDaPlataforma.PlataformaVer, PermissoesDaPlataforma.OrganizacaoVer, PermissoesDaPlataforma.CobrancaVer, PermissoesDaPlataforma.AssinaturaVer,
            PermissoesDaPlataforma.AuditoriaPlataformaVer),
    };

    /// <summary>The profile keys, factory order.</summary>
    public static IReadOnlyList<string> Chaves { get; } = [Super, Suporte, Financeiro, Operacoes, Leitura];

    /// <summary>The profiles a delegated administrator can have (every factory profile but the super admin, which only the console creates).</summary>
    public static IReadOnlyList<string> Delegados { get; } = [Suporte, Financeiro, Operacoes, Leitura];

    public static bool Existe(string? chave) => chave is not null && Fabrica.ContainsKey(chave);

    /// <summary>The permissions of the profile (empty for an unknown key: deny by default), in catalog order.</summary>
    public static IReadOnlyList<string> PermissoesDe(string? chave) =>
        chave is not null && Fabrica.TryGetValue(chave, out var permissoes) ? [.. PermissoesDaPlataforma.Todas.Where(permissoes.Contains)] : [];

    public static bool Concede(string? chave, string permissao) => chave is not null && Fabrica.TryGetValue(chave, out var permissoes) && permissoes.Contains(permissao);

    private static HashSet<string> Set(params string[] permissoes) => new(permissoes, StringComparer.Ordinal);
}
