using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Unicode;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Kernel.Plataforma;
using Flow4Tech.Kernel.Settings;

namespace Flow4Tech.Assistente.Application;

/// <summary>What one call of the model came to: what goes back to it, a screen to offer and a card to confirm.</summary>
public sealed record ResultadoDaChamada(ResultadoEnviado Enviado, TelaDoSistema? Tela = null, Proposta? Proposta = null);

/// <summary>
/// The only way a tool of the assistant runs: the permissions it declares are decided first, then the areas and the kind of data that must be on, and each use is audited by name and outcome, never with the text of the
/// conversation. What the tool answers goes to the model as data.
/// </summary>
public sealed class ExecutorDeFerramentas(IEnumerable<IFerramentaDoAssistente> ferramentas, IPropostasStore propostas, IPermissaoDoAssistente permissao, IFuncionalidades funcionalidades, ISettings settings, IUnitOfWork unitOfWork, IAuditLog audit, IClock clock)
{
    /// <summary>The longest one tool may take: the person is waiting.</summary>
    private static readonly TimeSpan Prazo = TimeSpan.FromSeconds(15);

    /// <summary>Accents go as they are; what could be markup is still escaped.</summary>
    private static readonly JsonSerializerOptions Legivel = new() { Encoder = JavaScriptEncoder.Create(UnicodeRanges.All) };

    private readonly IReadOnlyList<IFerramentaDoAssistente> _ferramentas = [.. ferramentas];

    /// <summary>The tools this person has, as the model will see them.</summary>
    public async Task<IReadOnlyList<FerramentaOferecida>> OferecerAsync(IRequestContext request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var oferecidas = new List<FerramentaOferecida>();
        var decididas = new Dictionary<string, bool>(StringComparer.Ordinal);
        var ligadas = await LigadasAsync(request, cancellationToken);
        foreach (var ferramenta in _ferramentas)
        {
            if (await RecusaAsync(request, ferramenta, decididas, ligadas, cancellationToken) is null && await ferramenta.DescreverAsync(request, cancellationToken) is { } descrita)
            {
                oferecidas.Add(descrita);
            }
        }

        return oferecidas;
    }

    /// <summary>The action by its name, and why the person cannot have it right now (null: they can). Asked again when they confirm a card: a permission, an area or the choice of the house may have changed since.</summary>
    public async Task<(IAcaoDoAssistente? Acao, string? Recusa)> AcaoAsync(IRequestContext request, string nome, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return _ferramentas.OfType<IAcaoDoAssistente>().FirstOrDefault(f => f.Nome == nome) is { } acao
            ? (acao, await RecusaAsync(request, acao, new Dictionary<string, bool>(StringComparer.Ordinal), await LigadasAsync(request, cancellationToken), cancellationToken))
            : (null, null);
    }

    /// <summary><paramref name="origem"/>: the question that made the model call the tool; a card is kept with it.</summary>
    public async Task<ResultadoDaChamada> ExecutarAsync(IRequestContext request, OrigemDaProposta origem, ChamadaDeFerramenta chamada, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(origem);
        ArgumentNullException.ThrowIfNull(chamada);

        // A name the model made up is not a tool: nothing runs and nothing of what it wrote is kept.
        if (_ferramentas.FirstOrDefault(f => f.Nome == chamada.Nome) is not { } ferramenta)
        {
            return new ResultadoDaChamada(Enviado(chamada.Id, new ResultadoDaFerramenta("Ferramenta desconhecida.", Permitida: false)));
        }

        var recusa = await RecusaAsync(request, ferramenta, new Dictionary<string, bool>(StringComparer.Ordinal), await LigadasAsync(request, cancellationToken), cancellationToken);
        var resultado = recusa is null ? await ExecutarNoPrazoAsync(request, origem, ferramenta, chamada.Entrada, cancellationToken) : new ResultadoDaFerramenta(recusa, Permitida: false);
        var cartao = await unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var guardada = resultado is { Permitida: true, Proposta: { } nova } ? await propostas.CriarAsync(DonoDaConversa.De(request), request.SessionId, origem, nova, clock.UtcNow, ct) : null;
                await audit.RecordAsync(
                    request,
                    new AuditEntry
                    {
                        Action = AssistenteAuditActions.UsarFerramenta,
                        ObjectType = "ferramenta-do-assistente",
                        ObjectId = ferramenta.Nome,
                        After = new JsonObject { ["permitida"] = resultado.Permitida },
                    },
                    ct);
                return guardada;
            },
            cancellationToken);
        return new ResultadoDaChamada(Enviado(chamada.Id, resultado), resultado.Permitida ? resultado.Tela : null, cartao);
    }

    private static ResultadoEnviado Enviado(string id, ResultadoDaFerramenta resultado) =>
        new(id, new JsonObject { ["dados"] = (JsonNode?)resultado.Dados ?? resultado.Texto }.ToJsonString(Legivel), !resultado.Permitida);

    private async Task<ResultadoDaFerramenta> ExecutarNoPrazoAsync(IRequestContext request, OrigemDaProposta origem, IFerramentaDoAssistente ferramenta, JsonElement entrada, CancellationToken cancellationToken)
    {
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limite.CancelAfter(Prazo);
        try
        {
            if (ferramenta is not IAcaoDoAssistente acao)
            {
                return await ferramenta.ExecutarAsync(request, entrada, limite.Token);
            }

            var daConversa = await unitOfWork.ExecuteAsync(request, ct => propostas.DaConversaAsync(DonoDaConversa.De(request), origem.ConversaId, ct), limite.Token);
            return await acao.ProporAsync(request, entrada, [.. daConversa.Where(p => p.SessaoId == request.SessionId)], limite.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new ResultadoDaFerramenta("A consulta demorou demais e foi interrompida. Diga que não deu para consultar agora.");
        }
    }

    private Task<IReadOnlySet<string>> LigadasAsync(IRequestContext request, CancellationToken cancellationToken)
    {
        var organizacao = request.Organization;
        return funcionalidades.LigadasAsync(organizacao.OrganizationId, organizacao.UnitId == Guid.Empty ? null : organizacao.UnitId, cancellationToken);
    }

    /// <summary>Why the person cannot have the tool now, in words for the model, or null when they can.</summary>
    private async Task<string?> RecusaAsync(IRequestContext request, IFerramentaDoAssistente ferramenta, Dictionary<string, bool> decididas, IReadOnlySet<string> ligadas, CancellationToken cancellationToken)
    {
        const string SemPermissao = "Esta pessoa não tem permissão para isso.";

        // Nothing declared, nothing allowed.
        if (ferramenta.Permissoes.Count == 0)
        {
            return SemPermissao;
        }

        foreach (var necessaria in ferramenta.Permissoes)
        {
            if (!decididas.TryGetValue(necessaria, out var pode))
            {
                decididas[necessaria] = pode = await permissao.PodeAsync(request, necessaria, cancellationToken);
            }

            if (!pode)
            {
                return SemPermissao;
            }
        }

        if (!ferramenta.Areas.All(ligadas.Contains))
        {
            return "Esta parte do sistema está desligada nesta casa.";
        }

        var organizacao = request.Organization;
        if (ferramenta is IAcaoDoAssistente && !(await settings.ResolveAsync(AssistenteSettings.Acoes, organizacao.OrganizationId, organizacao.UnitId, clock.UtcNow, cancellationToken)).AsBoolean())
        {
            return "A casa escolheu que o assistente não prepare ações. A própria pessoa faz, pela tela.";
        }

        return ferramenta.Categoria is { } categoria && !(await settings.ResolveAsync(categoria.Opcao, request.Organization.OrganizationId, null, clock.UtcNow, cancellationToken)).AsBoolean()
            ? "A casa escolheu não mostrar este assunto ao assistente."
            : null;
    }
}

/// <summary>Offers a button that opens a screen. Only registered screens, only those the person may open: the model picks from their names and never writes an address. It opens nothing by itself.</summary>
public sealed class FerramentaAbrirTela(ITelasDaPessoa telas) : IFerramentaDoAssistente
{
    public string Nome => "abrir_tela";

    /// <summary>The same as asking: each screen's own permission is decided inside, screen by screen.</summary>
    public IReadOnlyList<string> Permissoes { get; } = [AssistentePermissions.Usar];

    public async Task<FerramentaOferecida?> DescreverAsync(IRequestContext request, CancellationToken cancellationToken)
    {
        var abertas = await telas.ListarAsync(request, cancellationToken);
        if (abertas.Count == 0)
        {
            return null;
        }

        var lista = string.Join("; ", abertas.Select(t => t.Tambem is null ? t.Nome : $"{t.Nome} ({t.Tambem})"));
        var entrada = new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject
            {
                ["tela"] = new JsonObject { ["type"] = "string", ["enum"] = new JsonArray([.. abertas.Select(t => (JsonNode)t.Nome)]) },
            },
            ["required"] = new JsonArray("tela"),
            ["additionalProperties"] = false,
        };
        return new FerramentaOferecida(
            Nome,
            "Mostra à pessoa um botão que abre uma tela do sistema. Use quando ela pedir para ir a um lugar e também quando a resposta se resolve em uma tela. Estas são todas as telas que esta pessoa pode abrir: " + lista + ".",
            JsonSerializer.SerializeToElement(entrada));
    }

    public async Task<ResultadoDaFerramenta> ExecutarAsync(IRequestContext request, JsonElement entrada, CancellationToken cancellationToken)
    {
        var nome = entrada.ValueKind == JsonValueKind.Object && entrada.TryGetProperty("tela", out var valor) && valor.ValueKind == JsonValueKind.String ? valor.GetString() : null;
        var tela = (await telas.ListarAsync(request, cancellationToken)).FirstOrDefault(t => t.Nome == nome);
        return tela is null
            ? new ResultadoDaFerramenta("Esta pessoa não pode abrir essa tela, ou ela não existe.", Permitida: false)
            : new ResultadoDaFerramenta($"O botão que abre a tela {tela.Nome} já está na resposta.", Tela: tela);
    }
}
