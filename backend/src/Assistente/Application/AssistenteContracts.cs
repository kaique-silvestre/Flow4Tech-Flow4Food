using System.Text.Json;
using System.Text.Json.Nodes;
using Flow4Tech.Assistente.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Kernel.Authorization;
using Flow4Tech.Kernel.Settings;

namespace Flow4Tech.Assistente.Application;

[PermissionCatalog]
public static class AssistentePermissions
{
    /// <summary>Register, test, replace and remove the AI key, choose the model and accept the notice.</summary>
    public const string ConfigurarChave = "ia:configurar-chave";

    /// <summary>Talk to the assistant and keep one's own conversations. Everything it does is still decided by the permission of each tool and screen.</summary>
    public const string Usar = "ia:usar";

    /// <summary>Choose which kinds of data of the house the AI may see.</summary>
    public const string ConfigurarDados = "ia:configurar-dados";

    /// <summary>Say how many questions each person may ask a day and how much the house may use in a month.</summary>
    public const string ConfigurarLimites = "ia:configurar-limites";

    /// <summary>See how much each person used, in the units they work in.</summary>
    public const string VerConsumo = "ia:ver-consumo";
}

[SettingsCatalog]
public static class AssistenteSettings
{
    public static readonly SettingDefinition RetencaoDias = new(
        "assistente.retencao-dias",
        SettingType.Inteiro,
        "90",
        SettingLayers.OrganizacaoEUnidade,
        "Por quantos dias as conversas com o assistente ficam guardadas, contados do ultimo uso.")
    {
        Minimum = 1,
        Maximum = 365,
    };

    public static readonly SettingDefinition Acoes = new(
        "assistente.acoes",
        SettingType.Booleano,
        "false",
        SettingLayers.OrganizacaoEUnidade,
        "O assistente de IA pode preparar acoes na comanda (abrir, lancar e cancelar itens e dar desconto). Nada e gravado sem a pessoa confirmar.")
    {
        Permissao = AssistentePermissions.ConfigurarDados,
    };
}

[AuditCatalog]
public static class AssistenteAuditActions
{
    public const string CadastrarChave = "ia:chave-cadastrar";

    public const string TrocarChave = "ia:chave-trocar";

    public const string TrocarModelo = "ia:modelo-trocar";

    public const string RemoverChave = "ia:chave-remover";

    public const string AceitarAviso = "ia:aviso-aceitar";

    public const string DesligarNaUnidade = "ia:unidade-desligar";

    public const string LigarNaUnidade = "ia:unidade-ligar";

    /// <summary>The assistant used a tool for the person, or was refused it. The name and the outcome, never the text of the conversation.</summary>
    public const string UsarFerramenta = "ia:ferramenta-usar";

    public const string ApagarConversa = "ia:conversa-apagar";

    public const string AlterarLimites = "ia:limites-alterar";

    /// <summary>The person said no to a card. A yes is audited by the action itself, with the mark of the assistant.</summary>
    public const string DescartarProposta = "ia:proposta-descartar";
}

public sealed record ModeloDeIa(string Id, string Nome);

/// <summary>Why a provider said no, in the few words a person can act on. The provider's own text never leaves the adapter.</summary>
public enum FalhaDoProvedor
{
    ChaveRecusada,

    SemCredito,

    /// <summary>The key works, but it may not do this.</summary>
    SemPermissao,

    /// <summary>Too many requests right now.</summary>
    MuitosPedidos,

    ModeloRecusado,

    Indisponivel,
}

public static class CodigoDaFalha
{
    /// <summary>The model declined; not a failure of the provider.</summary>
    public const string Recusou = "recusou";

    public static string De(FalhaDoProvedor falha) => falha switch
    {
        FalhaDoProvedor.ChaveRecusada => "chave-recusada",
        FalhaDoProvedor.SemCredito => "sem-credito",
        FalhaDoProvedor.SemPermissao => "sem-permissao",
        FalhaDoProvedor.MuitosPedidos => "muitos-pedidos",
        FalhaDoProvedor.ModeloRecusado => "modelo-recusado",
        _ => "provedor-fora",
    };
}

/// <summary><see cref="Falha"/> null: it worked and <see cref="Modelos"/> is what the key may use.</summary>
public sealed record ModelosDoProvedor(IReadOnlyList<ModeloDeIa> Modelos, FalhaDoProvedor? Falha = null);

/// <summary>Port: one AI provider. The address is a constant of the adapter; nobody types it. A failure is an answer, never an exception, and never carries the key.</summary>
public interface IProvedorDeIa
{
    /// <summary>The stable key of the provider ("anthropic", "openai", "google").</summary>
    string Id { get; }

    string Nome { get; }

    /// <summary>The models the key may use, as the provider lists them now. It is also the test of the key.</summary>
    Task<ModelosDoProvedor> ListarModelosAsync(string chave, CancellationToken cancellationToken);

    /// <summary>Asks the model for the shortest answer, with nothing of the house in the question: the only way to learn that there is no credit. Null: it answered.</summary>
    Task<FalhaDoProvedor?> ConferirAsync(string chave, string modelo, CancellationToken cancellationToken);

    /// <summary>One step of the model, as it is written. The last part is always a <see cref="FimDoPasso"/>, also when the provider refuses, goes silent or drops the connection.</summary>
    IAsyncEnumerable<ParteDoPasso> ConversarAsync(string chave, PassoPedido pedido, CancellationToken cancellationToken);
}

/// <summary>A tool as the model sees it. <c>Entrada</c>: the JSON schema of what it takes.</summary>
public sealed record FerramentaOferecida(string Nome, string Descricao, JsonElement Entrada);

public abstract record MensagemDoPasso;

public sealed record FalaDaPessoa(string Texto) : MensagemDoPasso;

public sealed record FalaDoAssistente(string Texto) : MensagemDoPasso;

/// <summary>What the model wrote in an earlier step of the SAME question, exactly as the provider gave it. Only its own adapter reads it.</summary>
public sealed record PassoAnterior(JsonElement Conteudo) : MensagemDoPasso;

public sealed record ResultadosDeFerramentas(IReadOnlyList<ResultadoEnviado> Resultados) : MensagemDoPasso;

public sealed record ResultadoEnviado(string ChamadaId, string Conteudo, bool Erro);

/// <summary><c>UsarFerramentas</c> false: the tools are still described (the steps before mention them), but this step must answer in words.</summary>
public sealed record PassoPedido(string Modelo, string Instrucoes, IReadOnlyList<FerramentaOferecida> Ferramentas, bool UsarFerramentas, IReadOnlyList<MensagemDoPasso> Mensagens);

public abstract record ParteDoPasso;

public sealed record PedacoDeTexto(string Texto) : ParteDoPasso;

/// <summary>The provider is alive and still thinking: nothing to show, but the connection to the person must not look dead.</summary>
public sealed record SinalDeVida : ParteDoPasso;

/// <summary>What the provider has said so far that this step cost, as soon as it says it: whoever stops in the middle never sees the <see cref="FimDoPasso"/>. A provider that only says it at the end does not send this.</summary>
public sealed record ConsumoParcial(ConsumoDoPasso Consumo) : ParteDoPasso;

/// <summary>In tokens, as the provider counts them. <c>Entrada</c> includes what came from its cache, <c>Saida</c> includes the thinking.</summary>
public sealed record ConsumoDoPasso(long Entrada, long Saida)
{
    public long Total => Entrada + Saida;
}

public enum MotivoDoFim
{
    Terminou,

    /// <summary>It asks for tools and waits for their results.</summary>
    PedeFerramentas,

    /// <summary>It reached the size limit of an answer.</summary>
    Cortado,

    /// <summary>The model declined to answer.</summary>
    Recusou,

    Falhou,
}

public sealed record ChamadaDeFerramenta(string Id, string Nome, JsonElement Entrada);

/// <summary><c>Conteudo</c>: what to send back in <see cref="PassoAnterior"/> when tools were asked for. <c>Falha</c>: only when it failed.</summary>
public sealed record FimDoPasso(MotivoDoFim Motivo, JsonElement Conteudo, IReadOnlyList<ChamadaDeFerramenta> Chamadas, FalhaDoProvedor? Falha = null) : ParteDoPasso
{
    /// <summary>What the step cost, also when it was cut, refused or dropped after the provider had said it. Null: it did not say.</summary>
    public ConsumoDoPasso? Consumo { get; init; }

    public static FimDoPasso PorFalha(FalhaDoProvedor falha) => new(MotivoDoFim.Falhou, default, [], falha);
}

/// <summary>Port: keeps the keys encrypted. The scope (organization and unit) is part of what is sealed: a row copied to another one does not open.</summary>
public interface ICofreDeChaves
{
    /// <summary>False when the server has no valid master key: nothing can be registered.</summary>
    bool Disponivel { get; }

    byte[] Guardar(Guid organizationId, Guid? unitId, string chave);

    /// <summary>Null when it does not open: another scope, a changed master key or altered bytes.</summary>
    string? Abrir(Guid organizationId, Guid? unitId, ReadOnlyMemory<byte> cifrada);
}

/// <summary>Port: the stored configuration. Every call joins the caller's unit of work.</summary>
public interface IChavesDeIaStore
{
    /// <summary>Two people changing it at once take turns.</summary>
    Task TravarAsync(Guid organizationId, CancellationToken cancellationToken);

    /// <summary>The organization's (<paramref name="unitId"/> null) or the unit's own.</summary>
    Task<ConfiguracaoDeIa?> LerAsync(Guid organizationId, Guid? unitId, CancellationToken cancellationToken);

    Task GravarAsync(Guid organizationId, ConfiguracaoDeIa configuracao, Guid por, DateTimeOffset now, CancellationToken cancellationToken);

    Task RemoverAsync(Guid organizationId, Guid? unitId, CancellationToken cancellationToken);
}

/// <summary>A permission that opens a screen. <c>Area</c>: it only counts while this area is on.</summary>
public sealed record AberturaDaTela(string Permissao, string? Area = null);

/// <summary>A screen of the system: its name on the menu, its address in the app, the area it belongs to and what opens it (any one). <c>Tambem</c>: other words for what is inside.</summary>
public sealed record TelaDoSistema(string Nome, string Caminho, IReadOnlyList<AberturaDaTela> Aberturas, string? Area = null, string? Tambem = null);

public sealed record GuiaDoSistema(string Titulo, string Texto);

/// <summary>What the assistant knows of the system itself: a closed set, generated from the app's own screen registry and the team's guides and shipped with the server.</summary>
public sealed record ConhecimentoDoSistema(IReadOnlyList<TelaDoSistema> Telas, IReadOnlyList<GuiaDoSistema> Guias);

/// <summary>Port: the registered screens this person may open now, in this unit.</summary>
public interface ITelasDaPessoa
{
    Task<IReadOnlyList<TelaDoSistema>> ListarAsync(IRequestContext request, CancellationToken cancellationToken);
}

/// <summary>Port: may this person do it now? Answered by the one authorization engine.</summary>
public interface IPermissaoDoAssistente
{
    Task<bool> PodeAsync(IRequestContext request, string permission, CancellationToken cancellationToken);
}

/// <summary>
/// Port: one thing the assistant may do for the person. It declares the permissions of the route that does the same (ALL are required) and the executor decides them BEFORE calling it. The organization, the unit and the
/// person come from <see cref="IRequestContext"/>; a tool never takes them from the model.
/// </summary>
public interface IFerramentaDoAssistente
{
    string Nome { get; }

    IReadOnlyList<string> Permissoes { get; }

    /// <summary>The areas of the system it reads: with one of them off the tool does not exist, like the route that does the same.</summary>
    IReadOnlyList<string> Areas => [];

    /// <summary>The kind of data it takes to the AI; null when it takes none.</summary>
    CategoriaDeDados? Categoria => null;

    /// <summary>How it is described to the model for this person, or null when there is nothing in it for them.</summary>
    Task<FerramentaOferecida?> DescreverAsync(IRequestContext request, CancellationToken cancellationToken);

    Task<ResultadoDaFerramenta> ExecutarAsync(IRequestContext request, JsonElement entrada, CancellationToken cancellationToken);
}

/// <summary><c>Texto</c>: what the model reads, always as data; <c>Dados</c> goes in its place when there is any. <c>Permitida</c> false: refused, for the person may not have it or the model asked wrongly. <c>Tela</c>: a screen to offer with a button.</summary>
public sealed record ResultadoDaFerramenta(string Texto, bool Permitida = true, TelaDoSistema? Tela = null, JsonObject? Dados = null)
{
    /// <summary>The card an action asks the person to confirm. Only an <see cref="IAcaoDoAssistente"/> has one.</summary>
    public PropostaNova? Proposta { get; init; }
}

/// <summary>Port: the stored conversations. Every call joins the caller's unit of work and names the person: there is no way to ask for somebody else's.</summary>
public interface IConversasStore
{
    /// <summary>The latest used first, from <paramref name="desde"/> on.</summary>
    Task<IReadOnlyList<Conversa>> ListarAsync(DonoDaConversa dono, DateTimeOffset desde, int maximo, CancellationToken cancellationToken);

    Task<Conversa?> LerAsync(DonoDaConversa dono, Guid conversaId, DateTimeOffset desde, CancellationToken cancellationToken);

    /// <summary>The latest exchanges, oldest first.</summary>
    Task<IReadOnlyList<Troca>> TrocasAsync(DonoDaConversa dono, Guid conversaId, int maximo, CancellationToken cancellationToken);

    Task CriarAsync(DonoDaConversa dono, Conversa conversa, CancellationToken cancellationToken);

    /// <summary>Opens a new exchange. One still being written in the same conversation becomes interrupted: the person moved on.</summary>
    Task PerguntarAsync(DonoDaConversa dono, Guid conversaId, Guid trocaId, string pergunta, DateTimeOffset agora, CancellationToken cancellationToken);

    /// <summary>Closes the exchange with what was written. One the person already moved on from keeps the text and stays interrupted; a deleted one stays deleted.</summary>
    Task EncerrarAsync(DonoDaConversa dono, Guid trocaId, string resposta, IReadOnlyList<string> telas, EstadoDaTroca estado, string? falha, CancellationToken cancellationToken);

    Task<bool> ApagarAsync(DonoDaConversa dono, Guid conversaId, CancellationToken cancellationToken);

    /// <summary>Deletes the conversations of every person of the unit last used before <paramref name="limite"/>.</summary>
    Task<int> ApagarVencidasAsync(OrganizationContext unidade, DateTimeOffset limite, CancellationToken cancellationToken);
}

public sealed record DonoDaConversa(Guid OrganizationId, Guid UnitId, Guid ContaId)
{
    public static DonoDaConversa De(IRequestContext request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new DonoDaConversa(request.Organization.OrganizationId, request.Organization.UnitId, request.UserId);
    }
}

/// <summary>Port: the units that have (or had) conversations, to visit each one under its own context.</summary>
public interface IUnidadesComConversas
{
    Task<IReadOnlyList<OrganizationContext>> ListarAsync(CancellationToken cancellationToken);
}
