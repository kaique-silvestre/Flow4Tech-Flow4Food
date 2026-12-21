namespace Flow4Tech.Plataforma.Domain;

/// <summary>
/// The permissions of the platform administrators (catalog 02d section 4, 35 of them). It is a catalog of its OWN, separate from the organization catalog (the app): these names are decided by the
/// platform engine for the administrator, never by the engine of an organization. The spelling is the one of the catalog document (underscores allowed), so it is deliberately not marked
/// as the organization <c>[PermissionCatalog]</c>.
/// </summary>
public static class PermissoesDaPlataforma
{
    public const string PlataformaVer = "plataforma:ver";
    public const string OrganizacaoVer = "organizacao:ver";
    public const string OrganizacaoCriar = "organizacao:criar";
    public const string OrganizacaoEditar = "organizacao:editar";
    public const string OrganizacaoExcluir = "organizacao:excluir";
    public const string UsuarioOrganizacaoGerenciar = "usuario_organizacao:gerenciar";
    public const string PlanoGerenciar = "plano:gerenciar";
    public const string CobrancaVer = "cobranca:ver";
    public const string CobrancaAjustar = "cobranca:ajustar";
    public const string AssinaturaVer = "assinatura:ver";
    public const string AssinaturaIniciarTeste = "assinatura:iniciar_teste";
    public const string AssinaturaProrrogarTeste = "assinatura:prorrogar_teste";
    public const string AssinaturaConverter = "assinatura:converter";
    public const string AssinaturaConcederCortesia = "assinatura:conceder_cortesia";
    public const string AssinaturaRegistrarPagamento = "assinatura:registrar_pagamento";
    public const string AssinaturaAgendarMudanca = "assinatura:agendar_mudanca";
    public const string AssinaturaExcecaoManual = "assinatura:excecao_manual";
    public const string AssinaturaSuspender = "assinatura:suspender";
    public const string AssinaturaBloquear = "assinatura:bloquear";
    public const string AssinaturaReativar = "assinatura:reativar";
    public const string AssinaturaCancelar = "assinatura:cancelar";
    public const string AssinaturaConfigurarPoliticas = "assinatura:configurar_politicas";
    public const string UnidadeOrganizacaoDefinirLimite = "unidade_organizacao:definir_limite";
    public const string UnidadeOrganizacaoCriar = "unidade_organizacao:criar";
    public const string FeatureFlagGerenciar = "feature_flag:gerenciar";
    public const string ComunicadoPublicar = "comunicado:publicar";
    public const string ConfiguracaoPlataformaEditar = "configuracao_plataforma:editar";
    public const string SuporteImpersonar = "suporte:impersonar";
    public const string SuporteImpersonarEscrita = "suporte:impersonar_escrita";
    public const string SuporteImpersonarPoliticaConfigurar = "suporte:impersonar_politica_configurar";
    public const string AdminPlataformaGerenciar = "admin_plataforma:gerenciar";
    public const string AuditoriaPlataformaVer = "auditoria_plataforma:ver";
    public const string OperacaoVerFilasEJobs = "operacao:ver_filas_e_jobs";
    public const string SegurancaEmergencia = "seguranca:emergencia";
    public const string ExportacaoDadosCliente = "exportacao_dados:cliente";

    /// <summary>Every permission, in catalog order.</summary>
    public static IReadOnlyList<string> Todas { get; } =
    [
        PlataformaVer, OrganizacaoVer, OrganizacaoCriar, OrganizacaoEditar, OrganizacaoExcluir, UsuarioOrganizacaoGerenciar, PlanoGerenciar, CobrancaVer, CobrancaAjustar,
        AssinaturaVer, AssinaturaIniciarTeste, AssinaturaProrrogarTeste, AssinaturaConverter, AssinaturaConcederCortesia, AssinaturaRegistrarPagamento, AssinaturaAgendarMudanca,
        AssinaturaExcecaoManual, AssinaturaSuspender, AssinaturaBloquear, AssinaturaReativar, AssinaturaCancelar, AssinaturaConfigurarPoliticas, UnidadeOrganizacaoDefinirLimite,
        UnidadeOrganizacaoCriar, FeatureFlagGerenciar, ComunicadoPublicar, ConfiguracaoPlataformaEditar, SuporteImpersonar, SuporteImpersonarEscrita, SuporteImpersonarPoliticaConfigurar,
        AdminPlataformaGerenciar, AuditoriaPlataformaVer, OperacaoVerFilasEJobs, SegurancaEmergencia, ExportacaoDadosCliente,
    ];

    private static readonly HashSet<string> SoLeitura = new(StringComparer.Ordinal)
    {
        PlataformaVer, OrganizacaoVer, CobrancaVer, AssinaturaVer, AuditoriaPlataformaVer, OperacaoVerFilasEJobs,
    };

    private static readonly HashSet<string> Limitadas = new(StringComparer.Ordinal)
    {
        CobrancaAjustar, AssinaturaProrrogarTeste, AssinaturaConcederCortesia, AssinaturaExcecaoManual,
    };

    /// <summary>The mark A of 02d section 4: the act is audited (every permission that changes something; the ones that only read are not).</summary>
    public static bool Auditada(string permissao) => !SoLeitura.Contains(permissao);

    /// <summary>The mark L of 02d section 4: the permission carries a limit per profile (decided where it is used, F4-0280 onwards).</summary>
    public static bool ComLimite(string permissao) => Limitadas.Contains(permissao);
}
