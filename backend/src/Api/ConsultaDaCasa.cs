using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Flow4Tech.Assistente.Application;
using Flow4Tech.Financeiro.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Relatorios.Application;

namespace Flow4Tech.Api;

/// <summary>Something a query may be asked: one of the <c>Opcoes</c>, or a day (<c>AAAA-MM-DD</c>) when there are none. Always optional.</summary>
internal sealed record CampoDaConsulta(string Nome, string Descricao, IReadOnlyList<string>? Opcoes = null);

/// <summary>What the model asked, already checked. <c>De</c> and <c>Ate</c> come together or not at all; <c>Hoje</c> is the operating day of the unit.</summary>
internal sealed record PedidoDaConsulta(DateOnly Hoje, DateOnly? De, DateOnly? Ate, IReadOnlyDictionary<string, string> Escolhas)
{
    public string? Escolha(string nome) => Escolhas.GetValueOrDefault(nome);
}

/// <summary>What every query needs besides the service that answers it.</summary>
internal sealed class PecasDaConsulta(ITelasDaPessoa telas, IDiaDoRelatorio dias, IClock clock)
{
    public ITelasDaPessoa Telas => telas;

    public DateTimeOffset Agora => clock.UtcNow;

    public Task<DateOnly> HojeAsync(IRequestContext request, CancellationToken cancellationToken) => dias.DoInstanteAsync(request.Organization, clock.UtcNow, cancellationToken);
}

/// <summary>
/// A tool of the assistant that reads the house's data (F4-0374). It names the routes that show the same to the person: their permissions and areas are the tool's, and an architecture test compares them. It calls the same
/// service as the route, so what each person sees is decided in one place, and it hands the model only the fields written here, in words and formatted, never a customer, the name of a comanda or a free note.
/// The unit is the session's; nothing in what the model may ask names an organization, a unit or a person.
/// </summary>
internal abstract class ConsultaDaCasa(PecasDaConsulta pecas) : IFerramentaDoAssistente
{
    /// <summary>What a list carries at most: enough for an answer, and the total goes along.</summary>
    protected const int MaximoDeLinhas = 15;

    private const int MaximoDeDias = 366;

    protected static readonly IReadOnlyList<CampoDaConsulta> Periodo =
    [
        new("de", "Primeiro dia, no formato AAAA-MM-DD."),
        new("ate", "Último dia, incluído, no formato AAAA-MM-DD. Para um dia só, repita o mesmo dia."),
    ];

    public abstract string Nome { get; }

    public abstract IReadOnlyList<string> Permissoes { get; }

    public abstract CategoriaDeDados Categoria { get; }

    /// <summary>The ones among <see cref="Permissoes"/> that no route declares because the service behind it decides them.</summary>
    public virtual IReadOnlyList<string> PermissoesDoServico => [];

    /// <summary>The GET routes that show the same data.</summary>
    public abstract IReadOnlyList<string> Rotas { get; }

    /// <summary>The address, in the app, of the screen the data comes from.</summary>
    public abstract string Caminho { get; }

    public IReadOnlyList<string> Areas => [.. Rotas.Select(r => FuncionalidadesDasRotas.De(HttpMethods.Get, r)).OfType<string>().Distinct()];

    protected abstract string Descricao { get; }

    protected virtual IReadOnlyList<CampoDaConsulta> Campos => [];

    protected PecasDaConsulta Pecas => pecas;

    public async Task<FerramentaOferecida?> DescreverAsync(IRequestContext request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var campos = new JsonObject();
        foreach (var campo in Campos)
        {
            var descrito = new JsonObject { ["type"] = "string", ["description"] = campo.Descricao };
            if (campo.Opcoes is { } opcoes)
            {
                descrito["enum"] = new JsonArray([.. opcoes.Select(o => (JsonNode)o)]);
            }

            campos[campo.Nome] = descrito;
        }

        var descricao = Descricao;
        if (Campos.Any(c => c.Opcoes is null))
        {
            var hoje = await pecas.HojeAsync(request, cancellationToken);
            descricao += $" Hoje, para a casa, é {EmTexto.DiaDaSemana(hoje)}, {hoje:yyyy-MM-dd}.";
        }

        return new FerramentaOferecida(
            Nome,
            descricao,
            JsonSerializer.SerializeToElement(new JsonObject { ["type"] = "object", ["properties"] = campos, ["additionalProperties"] = false }));
    }

    public async Task<ResultadoDaFerramenta> ExecutarAsync(IRequestContext request, JsonElement entrada, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Ler(entrada, await pecas.HojeAsync(request, cancellationToken)) is not { } pedido || await ConsultarAsync(request, pedido, cancellationToken) is not { } dados)
        {
            return new ResultadoDaFerramenta("Pedido inválido. Use só os campos descritos, com datas AAAA-MM-DD e no máximo um ano.", Permitida: false);
        }

        var tela = (await pecas.Telas.ListarAsync(request, cancellationToken)).FirstOrDefault(t => t.Caminho == Caminho);
        return new ResultadoDaFerramenta("", Tela: tela, Dados: dados);
    }

    /// <summary>The answer, or null when what was asked is not valid.</summary>
    protected abstract Task<JsonObject?> ConsultarAsync(IRequestContext request, PedidoDaConsulta pedido, CancellationToken cancellationToken);

    /// <summary>Nothing beyond the declared fields is accepted: what the model wrote is not trusted, wherever it learned to write it.</summary>
    private PedidoDaConsulta? Ler(JsonElement entrada, DateOnly hoje)
    {
        if (entrada.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var dias = new Dictionary<string, DateOnly>(StringComparer.Ordinal);
        var escolhas = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var propriedade in entrada.EnumerateObject())
        {
            if (Campos.FirstOrDefault(c => c.Nome == propriedade.Name) is not { } campo || propriedade.Value.ValueKind != JsonValueKind.String)
            {
                return null;
            }

            var valor = propriedade.Value.GetString()!;
            if (campo.Opcoes is { } opcoes)
            {
                if (!opcoes.Contains(valor))
                {
                    return null;
                }

                escolhas[campo.Nome] = valor;
            }
            else if (DateOnly.TryParseExact(valor, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dia) && dia.Year is >= 2000 and <= 2100)
            {
                dias[campo.Nome] = dia;
            }
            else
            {
                return null;
            }
        }

        // One end alone is that one day.
        DateOnly? de = dias.TryGetValue("de", out var d) ? d : dias.TryGetValue("ate", out var a) ? a : null;
        DateOnly? ate = dias.TryGetValue("ate", out var b) ? b : de;
        return ate < de || (ate is { } fim && fim.DayNumber - de!.Value.DayNumber >= MaximoDeDias) ? null : new PedidoDaConsulta(hoje, de, ate, escolhas);
    }
}

/// <summary>Numbers and dates the way the house writes them, so the model repeats them and never does the arithmetic.</summary>
internal static class EmTexto
{
    private static readonly CultureInfo Brasil = CultureInfo.GetCultureInfo("pt-BR");

    public static string Dinheiro(long centavos) => string.Create(Brasil, $"{(centavos < 0 ? "-" : "")}R$ {Math.Abs(centavos / 100m):N2}");

    public static string? Dinheiro(long? centavos) => centavos is { } c ? Dinheiro(c) : null;

    public static string Quantidade(decimal quantidade, string unidade) => string.Create(Brasil, $"{quantidade:#,##0.###} {unidade}").TrimEnd();

    public static string Dia(DateOnly dia) => dia.ToString("dd/MM/yyyy", Brasil);

    /// <summary>The day on the wall of the house.</summary>
    public static string Dia(DateTimeOffset em) => Dia(RegrasDeContaAPagar.Hoje(em));

    public static string DiaDaSemana(DateOnly dia) => dia.ToString("dddd", Brasil);

    public static string Periodo(DateOnly de, DateOnly ate) => de == ate ? $"{DiaDaSemana(de)}, {Dia(de)}" : $"{Dia(de)} a {Dia(ate)}";

    public static string Duracao(TimeSpan tempo) => tempo.TotalMinutes < 60 ? $"{Math.Max(0, (int)tempo.TotalMinutes)} min" : $"{(int)tempo.TotalHours} h {tempo.Minutes} min";

    public static string Percentual(long pontosBase) => string.Create(Brasil, $"{pontosBase / 100m:0.#}%");

    public static string PorCento(decimal percentual) => string.Create(Brasil, $"{percentual:0.##}%");

    /// <summary>How much it moved, or that there is nothing to compare with.</summary>
    public static string Variacao(long atual, long antes) => antes <= 0 ? "sem valor antes para comparar" : Variacao((long)Math.Round((atual - antes) * 10_000m / antes, MidpointRounding.AwayFromZero));

    public static string Variacao(long? pontosBase) => pontosBase switch
    {
        null => "sem valor antes para comparar",
        0 => "igual",
        > 0 => Percentual(pontosBase.Value) + " a mais",
        _ => Percentual(-pontosBase.Value) + " a menos",
    };
}
