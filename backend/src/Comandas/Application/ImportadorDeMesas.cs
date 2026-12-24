using System.Globalization;
using System.Text.Json.Nodes;
using Flow4Tech.Comandas.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Importacao;
using Flow4Tech.Kernel.Settings;

namespace Flow4Tech.Comandas.Application;

/// <summary>The template of the tables sheet (F4-0313).</summary>
public static class ModeloDaImportacaoDeMesas
{
    public const string Identificacao = "identificacao";

    public const string Capacidade = "capacidade";

    public static IReadOnlyList<string> Colunas { get; } = [Identificacao, Capacidade];

    public static IReadOnlyDictionary<string, string[]> Apelidos { get; } = new Dictionary<string, string[]>
    {
        [Identificacao] = ["mesa", "numero", "número", "nome", "identificação"],
        [Capacidade] = ["lugares", "assentos", "capacidade de lugares"],
    };

    public const string ExemploCsv =
        "identificacao;capacidade\r\n"
        + "1;4\r\n"
        + "Varanda 3;6\r\n";
}

/// <summary>
/// Tables of the ACTIVE unit by spreadsheet (F4-0313). The natural key is the identification (ignoring case). A row that matches a table never creates another one: under a mode that updates, it sets the seats the row
/// carries (a blank cell leaves them) and brings a retired table back. Refused when the unit turned tables off. Undo retires what the import created and puts back the seats it changed (while they still hold the value
/// written); it is refused (<c>mesa-em-uso</c>) while a table it would retire holds an open comanda.
/// </summary>
public sealed class ImportadorDeMesas(IMesasStore mesas, ISettings settings, IClock clock) : IImportadorDeCadastro
{
    public string Tipo => "mesas";

    public string AcaoDeImportar => ComandasAuditActions.ImportarMesas;

    public string AcaoDeDesfazer => ComandasAuditActions.DesfazerImportacaoDeMesas;

    public string TipoDeObjeto => "mesa";

    public IReadOnlyList<string> Colunas => ModeloDaImportacaoDeMesas.Colunas;

    private sealed record LinhaLida(int Numero, string Identificacao, int? Capacidade);

    private sealed record Alteracao(Mesa Existente, int? Capacidade, bool Reativar);

    public Task<EscritaPlanejada> PlanejarAsync(IRequestContext request, IReadOnlyList<LinhaDeCadastro> linhas, CancellationToken cancellationToken) =>
        PlanejarAsync(request, linhas, ModoDeImportacao.CriarEAtualizar, cancellationToken);

    public async Task<EscritaPlanejada> PlanejarAsync(IRequestContext request, IReadOnlyList<LinhaDeCadastro> linhas, ModoDeImportacao modo, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (lidas, falhas) = PlanilhaDeCadastro.Ler(linhas, ModeloDaImportacaoDeMesas.Colunas, [ModeloDaImportacaoDeMesas.Identificacao], ModeloDaImportacaoDeMesas.Apelidos);
        var erros = new List<ErroDeImportacao>(falhas);
        var validas = new List<LinhaLida>();
        foreach (var c in lidas)
        {
            var antes = erros.Count;
            var identificacao = RegrasDeMesa.Identificacao(c.Valor(ModeloDaImportacaoDeMesas.Identificacao));
            if (identificacao is null)
            {
                erros.Add(c.Erro(ModeloDaImportacaoDeMesas.Identificacao, "Informe a identificação da mesa (1 a 40 caracteres, sem caracteres de controle)."));
            }

            var texto = c.Valor(ModeloDaImportacaoDeMesas.Capacidade);
            int? capacidade = null;
            if (texto.Length > 0)
            {
                if (texto.All(char.IsAsciiDigit) && texto.Length <= 3 && int.Parse(texto, CultureInfo.InvariantCulture) is var n && RegrasDeMesa.CapacidadeValida(n))
                {
                    capacidade = n;
                }
                else
                {
                    erros.Add(c.Erro(ModeloDaImportacaoDeMesas.Capacidade, $"Capacidade inválida. Use um número inteiro de 1 a {RegrasDeMesa.CapacidadeMaxima}."));
                }
            }

            if (erros.Count == antes)
            {
                validas.Add(new LinhaLida(c.Linha, identificacao!, capacidade));
            }
        }

        var vistas = new Dictionary<string, int>();
        foreach (var l in validas.Where(l => !vistas.TryAdd(l.Identificacao.ToUpperInvariant(), l.Numero)))
        {
            erros.Add(new ErroDeImportacao(l.Numero, ModeloDaImportacaoDeMesas.Identificacao, $"A identificação repete a linha {vistas[l.Identificacao.ToUpperInvariant()]}."));
        }

        var org = request.Organization;
        if (erros.Count == 0 && (await settings.ResolveAsync(OperacaoSettings.UsarMesas, org.OrganizationId, org.UnitId, clock.UtcNow, cancellationToken)).Value != "true")
        {
            erros.Add(new ErroDeImportacao(1, string.Empty, "Esta unidade não usa mesas. Ligue o uso de mesas nas configurações antes de importar."));
        }

        if (erros.Count > 0)
        {
            return new EscritaPlanejada(new PlanoDeCadastro([.. erros.OrderBy(e => e.Linha)], []), null);
        }

        var existentes = (await mesas.ListarTodasAsync(org.OrganizationId, org.UnitId, cancellationToken)).GroupBy(m => m.Identificacao.ToUpperInvariant()).ToDictionary(g => g.Key, g => g.First());
        var itens = new List<ItemDaPreviaDeCadastro>();
        var criar = new List<Mesa>();
        var alterar = new List<Alteracao>();
        foreach (var l in validas)
        {
            if (!existentes.TryGetValue(l.Identificacao.ToUpperInvariant(), out var mesa))
            {
                if (!modo.PodeCriar())
                {
                    itens.Add(new ItemDaPreviaDeCadastro(l.Numero, l.Identificacao, AcoesDeCadastro.SemMudanca));
                    continue;
                }

                itens.Add(new ItemDaPreviaDeCadastro(l.Numero, l.Identificacao, AcoesDeCadastro.Criar));
                criar.Add(new Mesa(EntityId.New().Value, org.UnitId, l.Identificacao, l.Capacidade, true));
                continue;
            }

            var muda = modo.PodeAtualizar() && ((l.Capacidade is { } c && c != mesa.Capacidade) || !mesa.Ativa);
            itens.Add(new ItemDaPreviaDeCadastro(l.Numero, l.Identificacao, muda ? AcoesDeCadastro.Atualizar : AcoesDeCadastro.SemMudanca));
            if (muda)
            {
                alterar.Add(new Alteracao(mesa, l.Capacidade ?? mesa.Capacidade, !mesa.Ativa));
            }
        }

        return new EscritaPlanejada(new PlanoDeCadastro([], itens), ct => GravarAsync(org, criar, alterar, ct));
    }

    public async Task<RespostaDoDesfazer> DesfazerAsync(IRequestContext request, JsonObject desfazer, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(desfazer);
        var org = request.Organization.OrganizationId;
        var unidade = Guid.Parse(desfazer["unidadeId"]!.GetValue<string>());
        var criadas = (desfazer["criadas"] as JsonArray ?? []).Select(n => Guid.Parse(n!.GetValue<string>())).ToList();
        var alteradas = (desfazer["alteradas"] as JsonArray ?? []).Select(n => (Id: Guid.Parse(n!["id"]!.GetValue<string>()), Antes: n["antes"]?.GetValue<int>(), Depois: n["depois"]?.GetValue<int>(), Reativada: n["reativada"]!.GetValue<bool>())).ToList();

        var ocupacao = await mesas.OcupacaoAsync(org, unidade, cancellationToken);
        if (criadas.Concat(alteradas.Where(a => a.Reativada).Select(a => a.Id)).Any(ocupacao.ContainsKey))
        {
            return new RespostaDoDesfazer(ResultadoDoDesfazer.Bloqueado, Motivo: "mesa-em-uso");
        }

        var revertidas = 0;
        foreach (var id in criadas)
        {
            if (await mesas.AcharAsync(org, unidade, id, cancellationToken) is { Ativa: true } m && await mesas.AtualizarAsync(org, unidade, id, m.Capacidade, false, cancellationToken))
            {
                revertidas++;
            }
        }

        foreach (var (id, antes, depois, reativada) in alteradas)
        {
            if (await mesas.AcharAsync(org, unidade, id, cancellationToken) is not { } m)
            {
                continue;
            }

            var capacidade = m.Capacidade == depois ? antes : m.Capacidade;
            var ativa = reativada ? false : m.Ativa;
            if ((capacidade != m.Capacidade || ativa != m.Ativa) && await mesas.AtualizarAsync(org, unidade, id, capacidade, ativa, cancellationToken))
            {
                revertidas++;
            }
        }

        return new RespostaDoDesfazer(ResultadoDoDesfazer.Ok, revertidas);
    }

    private async Task<JsonObject> GravarAsync(OrganizationContext org, List<Mesa> criar, List<Alteracao> alterar, CancellationToken ct)
    {
        foreach (var mesa in criar)
        {
            if (!await mesas.TentarInserirAsync(org.OrganizationId, mesa, clock.UtcNow, ct))
            {
                throw new CadastroDesatualizadoException("A table identification was taken meanwhile.");
            }
        }

        foreach (var a in alterar)
        {
            if (!await mesas.AtualizarAsync(org.OrganizationId, org.UnitId, a.Existente.Id, a.Capacidade, true, ct))
            {
                throw new CadastroDesatualizadoException("The table disappeared meanwhile.");
            }
        }

        return new JsonObject
        {
            ["unidadeId"] = org.UnitId.ToString("D"),
            ["criadas"] = new JsonArray([.. criar.Select(m => (JsonNode)m.Id.ToString("D"))]),
            ["alteradas"] = new JsonArray([.. alterar.Select(a => (JsonNode)new JsonObject { ["id"] = a.Existente.Id.ToString("D"), ["antes"] = a.Existente.Capacidade, ["depois"] = a.Capacidade, ["reativada"] = a.Reativar })]),
        };
    }
}
