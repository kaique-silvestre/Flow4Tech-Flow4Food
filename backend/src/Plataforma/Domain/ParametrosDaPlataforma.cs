namespace Flow4Tech.Plataforma.Domain;

/// <summary>
/// The global parameters of the platform (F4-0280): ONE document, versioned as a whole. The defaults are the approved ones (decision 2 of the spec): 30 days of trial, 5 of tolerance, the end of
/// the trial makes the subscription suspended read-only, 90 days of reading after it ends; the limits of the profiles ([L]) are 30/15 days to extend a trial, 60 of courtesy, 15 of exception and 20% of adjustment.
/// Later tickets (subscription) read it through <c>ILeitorDeParametros</c>; nothing here depends on how it is stored.
/// </summary>
public sealed record ParametrosDaPlataforma
{
    public ParametrosDeAssinatura Assinaturas { get; init; } = new();

    public ParametrosDaPlataformaGeral Plataforma { get; init; } = new();

    public ParametrosDeAcesso Acesso { get; init; } = new();

    public ParametrosDeRetencao Retencao { get; init; } = new();

    /// <summary>The parameters as they are before anyone saves: the defaults, and the allow list the host was started with (the seed, see <c>OpcoesDoControl</c>).</summary>
    public static ParametrosDaPlataforma Padrao(IEnumerable<string> ipsIniciais)
    {
        ArgumentNullException.ThrowIfNull(ipsIniciais);
        return new ParametrosDaPlataforma
        {
            Acesso = new ParametrosDeAcesso { Ips = [.. ipsIniciais.Select(ip => new IpPermitido { Endereco = ip, Descricao = "Configuração do host" })] },
        };
    }
}

public static class OpcoesFimDoTeste
{
    public const string Suspensa = "suspensa";
    public const string AtivaComTolerancia = "ativa-com-tolerancia";
}

public static class OpcoesAcessoDaSuspensa
{
    public const string SomenteLeitura = "somente-leitura";
    public const string Nenhum = "nenhum";
}

public sealed record ParametrosDeAssinatura
{
    public int TesteDias { get; init; } = 30;

    public int ToleranciaDias { get; init; } = 5;

    public string FimDoTeste { get; init; } = OpcoesFimDoTeste.Suspensa;

    public string AcessoDaSuspensa { get; init; } = OpcoesAcessoDaSuspensa.SomenteLeitura;

    public int JanelaDeLeituraDias { get; init; } = 90;

    public int RetencaoMeses { get; init; } = 12;

    public LimitesDosPerfis Limites { get; init; } = new();
}

/// <summary>The limits [L] of the profiles that are not the super admin (who has none): how far each may go on its own.</summary>
public sealed record LimitesDosPerfis
{
    public int ProrrogarTesteFinanceiroDias { get; init; } = 30;

    public int ProrrogarTesteOperacoesDias { get; init; } = 15;

    public int CortesiaDias { get; init; } = 60;

    public int ExcecaoDias { get; init; } = 15;

    public int AjustePercentual { get; init; } = 20;

    /// <summary>
    /// The limit [L] of <paramref name="permissao"/> for <paramref name="perfil"/>, in days: null = no limit (the super admin), 0 = the profile has none to give. The profile only picks a row of this table
    /// (data), nothing else branches on its name; the permission itself is still decided by the engine before this is asked.
    /// </summary>
    public int? DiasDoLimite(string permissao, string? perfil)
    {
        if (string.Equals(perfil, PerfisDaPlataforma.Super, StringComparison.Ordinal))
        {
            return null;
        }

        return permissao switch
        {
            PermissoesDaPlataforma.AssinaturaProrrogarTeste => ProrrogarTestePorPerfil.GetValueOrDefault(perfil ?? ""),
            PermissoesDaPlataforma.AssinaturaConcederCortesia => CortesiaDias,
            PermissoesDaPlataforma.AssinaturaExcecaoManual => ExcecaoDias,
            _ => 0,
        };
    }

    /// <summary>The largest discount, in percent of the plan price, <paramref name="perfil"/> may give on one charge (F4-0287); null = no limit (the super admin).</summary>
    public int? PercentualDoAjuste(string? perfil) => string.Equals(perfil, PerfisDaPlataforma.Super, StringComparison.Ordinal) ? null : AjustePercentual;

    private IReadOnlyDictionary<string, int> ProrrogarTestePorPerfil => new Dictionary<string, int>(StringComparer.Ordinal)
    {
        [PerfisDaPlataforma.Financeiro] = ProrrogarTesteFinanceiroDias,
        [PerfisDaPlataforma.Operacoes] = ProrrogarTesteOperacoesDias,
    };
}

public sealed record ParametrosDaPlataformaGeral
{
    public string ContatoEmail { get; init; } = "suporte@flow4tech.com.br";

    public string ContatoTelefone { get; init; } = "";

    public int LimiteUsuarios { get; init; } = 15;

    public int LimiteUnidades { get; init; } = 1;

    public string TextoSuspensa { get; init; } = "O acesso da sua organização está em pausa. Regularize o pagamento ou fale com o suporte para voltar a usar o sistema.";

    public string TextoBloqueada { get; init; } = "O acesso da sua organização foi bloqueado. Fale com o suporte.";

    public string TextoEncerrada { get; init; } = "A assinatura da sua organização foi encerrada. Fale com o suporte para exportar seus dados.";
}

public sealed record ParametrosDeAcesso
{
    public IReadOnlyList<IpPermitido> Ips { get; init; } = [];
}

public sealed record IpPermitido
{
    public string Endereco { get; init; } = "";

    public string Descricao { get; init; } = "";
}

/// <summary>
/// Retention periods per category (F4-0317, decision 3 of the spec). <see cref="QuenteMeses"/> is the default hot period (the plan may override it); the others are how long the data is kept at all.
/// <see cref="AvisoDias"/> is how many days before a month is archived the owner is told. The definitive deletion is NOT a parameter: it is off in code (<see cref="RegrasDeRetencao.ExclusaoDefinitivaLigada"/>)
/// and nothing in the app turns it on.
/// </summary>
public sealed record ParametrosDeRetencao
{
    public int QuenteMeses { get; init; } = 24;

    public int FinanceiroMeses { get; init; } = 60;

    public int VendasMeses { get; init; } = 60;

    public int AuditoriaMeses { get; init; } = 60;

    public int AnexosMeses { get; init; } = 60;

    public int NotificacoesDias { get; init; } = 90;

    public int LogTecnicoDias { get; init; } = 30;

    public int AvisoDias { get; init; } = 15;
}
