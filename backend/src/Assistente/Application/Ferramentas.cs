using System.Text.Json;
using System.Text.Json.Nodes;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;

namespace Flow4Tech.Assistente.Application;

/// <summary>
/// The only way a tool of the assistant runs: the permissions it declares are decided first, and each use is audited by name and outcome, never with the text of the conversation. What the tool answers goes to the
/// model as data.
/// </summary>
public sealed class ExecutorDeFerramentas(IEnumerable<IFerramentaDoAssistente> ferramentas, IPermissaoDoAssistente permissao, IUnitOfWork unitOfWork, IAuditLog audit)
{
    private readonly IReadOnlyList<IFerramentaDoAssistente> _ferramentas = [.. ferramentas];

    /// <summary>The tools this person has, as the model will see them.</summary>
    public async Task<IReadOnlyList<FerramentaOferecida>> OferecerAsync(IRequestContext request, CancellationToken cancellationToken)
    {
        var oferecidas = new List<FerramentaOferecida>();
        foreach (var ferramenta in _ferramentas)
        {
            if (await PodeAsync(request, ferramenta, cancellationToken) && await ferramenta.DescreverAsync(request, cancellationToken) is { } descrita)
            {
                oferecidas.Add(descrita);
            }
        }

        return oferecidas;
    }

    public async Task<(ResultadoEnviado Enviado, TelaDoSistema? Tela)> ExecutarAsync(IRequestContext request, ChamadaDeFerramenta chamada, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(chamada);

        // A name the model made up is not a tool: nothing runs and nothing of what it wrote is kept.
        if (_ferramentas.FirstOrDefault(f => f.Nome == chamada.Nome) is not { } ferramenta)
        {
            return (Dados(chamada.Id, "Ferramenta desconhecida.", erro: true), null);
        }

        var resultado = await PodeAsync(request, ferramenta, cancellationToken)
            ? await ferramenta.ExecutarAsync(request, chamada.Entrada, cancellationToken)
            : new ResultadoDaFerramenta("Esta pessoa não tem permissão para isso.", Permitida: false);
        await unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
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
                return true;
            },
            cancellationToken);
        return (Dados(chamada.Id, resultado.Texto, !resultado.Permitida), resultado.Permitida ? resultado.Tela : null);
    }

    private static ResultadoEnviado Dados(string id, string texto, bool erro) => new(id, new JsonObject { ["dados"] = texto }.ToJsonString(JsonSerializerOptions.Web), erro);

    private async Task<bool> PodeAsync(IRequestContext request, IFerramentaDoAssistente ferramenta, CancellationToken cancellationToken)
    {
        // Nothing declared, nothing allowed.
        if (ferramenta.Permissoes.Count == 0)
        {
            return false;
        }

        foreach (var necessaria in ferramenta.Permissoes)
        {
            if (!await permissao.PodeAsync(request, necessaria, cancellationToken))
            {
                return false;
            }
        }

        return true;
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
