using Flow4Tech.Cozinha.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Kernel.Authorization;
using Flow4Tech.Kernel.Settings;

namespace Flow4Tech.Cozinha.Application;

[PermissionCatalog]
public static class CozinhaPermissions
{
    /// <summary>Register the stations, choose the ones the unit works with and say where each product is prepared.</summary>
    public const string ConfigurarPracas = "cozinha:configurar-pracas";

    /// <summary>See what there is to prepare. It shows no money.</summary>
    public const string VerFila = "cozinha:ver-fila";

    /// <summary>Start preparing, and take that back.</summary>
    public const string MarcarPreparo = "cozinha:marcar-preparo";

    /// <summary>Say it is ready, and take that back.</summary>
    public const string MarcarPronto = "cozinha:marcar-pronto";

    /// <summary>Say it was delivered to the customer, and take that back for a few minutes.</summary>
    public const string MarcarEntregue = "cozinha:marcar-entregue";

    /// <summary>Send an order to its station again, on the screen and on paper.</summary>
    public const string ReenviarPedido = "cozinha:reenviar-pedido";

    /// <summary>Register the printers of the unit and say which stations each one serves.</summary>
    public const string GerenciarImpressoras = "impressora:gerenciar";
}

/// <summary>Port: asks the one authorization engine for the caller (adapted in Api), for a stream that has to keep checking after its route let it in.</summary>
public interface IPermissaoDaCozinha
{
    Task<bool> PodeAsync(IRequestContext request, string permission, CancellationToken cancellationToken);
}

[AuditCatalog]
public static class CozinhaAuditActions
{
    public const string PracaCriar = "praca:criar";

    public const string PracaAlterar = "praca:alterar";

    public const string PracasDaUnidade = "praca:unidade-definir";

    public const string DestinoDefinir = "praca:destino-definir";

    public const string EtapaMudar = "preparo:etapa-mudar";

    public const string CancelamentoCiente = "preparo:cancelamento-ciente";

    public const string PedidoReenviar = "preparo:pedido-reenviar";

    public const string ImpressoraCriar = "impressora:criar";

    public const string ImpressoraAlterar = "impressora:alterar";

    public const string ImpressaoPedir = "impressao:pedir";

    public const string ImpressaoRetirar = "impressao:retirar";

    public const string ImpressaoConfirmar = "impressao:confirmar";

    public const string ImpressaoFalhar = "impressao:falhar";
}

/// <summary>How the kitchen works in a unit. Every option follows the layers: the organization sets it, a unit may differ, and the organization may lock it.</summary>
[SettingsCatalog]
public static class CozinhaSettings
{
    public const string EtapasCompleta = "completa";

    public const string EtapasCurta = "curta";

    public const string ImpressaoAutomatica = "automatica";

    public const string ImpressaoManual = "manual";

    public const string ImpressaoNao = "nao";

    public static readonly SettingDefinition FilaDePreparo = new(
        "cozinha.fila-de-preparo",
        SettingType.Booleano,
        "false",
        SettingLayers.OrganizacaoEUnidade,
        "Usar a fila de preparo: a rodada enviada aparece na tela da cozinha e do bar.");

    public static readonly SettingDefinition TempoAlvoMinutos = new(
        "cozinha.tempo-alvo-minutos",
        SettingType.Inteiro,
        "15",
        SettingLayers.OrganizacaoEUnidade,
        "Tempo-alvo de preparo, em minutos: passou disso, o pedido aparece como atrasado.")
    {
        Minimum = 1,
        Maximum = 120,
    };

    public static readonly SettingDefinition Etapas = new(
        "cozinha.etapas",
        SettingType.Texto,
        EtapasCompleta,
        SettingLayers.OrganizacaoEUnidade,
        "Etapas do item: completa (novo, em preparo, pronto, entregue) ou curta (novo, pronto, entregue).")
    {
        Validator = texto => texto is EtapasCompleta or EtapasCurta,
    };

    public static readonly SettingDefinition Impressao = new(
        "cozinha.impressao",
        SettingType.Texto,
        ImpressaoNao,
        SettingLayers.OrganizacaoEUnidade,
        "Imprimir o pedido na praca: automatica, manual (so quando alguem pede) ou nao.")
    {
        Validator = texto => texto is ImpressaoAutomatica or ImpressaoManual or ImpressaoNao,
    };

    public static readonly SettingDefinition ConfirmacaoDaImpressaoSegundos = new(
        "cozinha.confirmacao-impressao-segundos",
        SettingType.Inteiro,
        "60",
        SettingLayers.OrganizacaoEUnidade,
        "Tempo, em segundos, para a impressora confirmar o papel antes de virar alerta.")
    {
        Minimum = 15,
        Maximum = 600,
    };
}

/// <summary>What was set for one product or category.</summary>
public sealed record AlvoDoDestino(Guid Id, bool EhCategoria);

/// <summary>Port: the stations and destinations of the current organization. Runs inside a unit of work (RLS filters; nothing here names the organization in a filter).</summary>
public interface IPracasStore
{
    /// <summary>Makes the writers of the organization's stations wait for each other until the unit of work ends. Call it before reading what the write depends on, and before any audit record.</summary>
    Task TravarAsync(Guid organizationId, CancellationToken cancellationToken);

    /// <summary>Every station of the organization, retired ones too, by order and name.</summary>
    Task<IReadOnlyList<Praca>> ListarAsync(Guid organizationId, CancellationToken cancellationToken);

    /// <summary>The stations the unit works with that are not retired, and its default.</summary>
    Task<PracasDaUnidade> DaUnidadeAsync(Guid organizationId, Guid unitId, CancellationToken cancellationToken);

    /// <summary>True when some unit has the station as its default.</summary>
    Task<bool> EhPadraoAsync(Guid organizationId, Guid pracaId, CancellationToken cancellationToken);

    Task InserirAsync(Guid organizationId, Praca praca, DateTimeOffset now, CancellationToken cancellationToken);

    Task AlterarAsync(Guid organizationId, Praca praca, CancellationToken cancellationToken);

    /// <summary>Replaces the stations of the unit; the default is one of them (null only when there are none).</summary>
    Task DefinirDaUnidadeAsync(Guid organizationId, Guid unitId, IReadOnlyCollection<Guid> pracas, Guid? padrao, CancellationToken cancellationToken);

    /// <summary>What was set for each of the given targets; a target with nothing set is absent (it inherits).</summary>
    Task<IReadOnlyDictionary<AlvoDoDestino, DestinoDefinido>> DestinosAsync(Guid organizationId, IReadOnlyCollection<AlvoDoDestino> alvos, CancellationToken cancellationToken);

    /// <summary>Sets where the target is prepared; <paramref name="destino"/> null removes the setting (it inherits again).</summary>
    Task DefinirDestinoAsync(Guid organizationId, AlvoDoDestino alvo, DestinoDefinido? destino, Guid por, DateTimeOffset now, CancellationToken cancellationToken);
}
