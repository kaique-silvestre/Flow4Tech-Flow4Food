using System.Text.Json.Nodes;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Importacao;
using Flow4Tech.Pagamentos.Domain;

namespace Flow4Tech.Pagamentos.Application;

/// <summary>The template of the payment methods sheet (F4-0313).</summary>
public static class ModeloDaImportacaoDeMetodos
{
    public const string Nome = "nome";

    public const string Ativo = "ativo";

    public static IReadOnlyList<string> Colunas { get; } = [Nome, Ativo];

    public static IReadOnlyDictionary<string, string[]> Apelidos { get; } = new Dictionary<string, string[]>
    {
        [Nome] = ["metodo", "método", "forma de pagamento", "forma"],
        [Ativo] = ["ativa", "situacao", "situação", "status"],
    };

    public const string ExemploCsv =
        "nome;ativo\r\n"
        + "Vale Alimentação;sim\r\n"
        + "Cheque;nao\r\n";
}

/// <summary>
/// The payment methods the organization defines, by spreadsheet (F4-0313). The natural key is the name (ignoring case and accents). The factory methods (cash, credit, debit, Pix, ...) are never touched: a row that
/// names one is left as it is. Under a mode that updates, a row turns a custom method on or off ("ativo", blank leaves it). Nothing is ever deleted: undo deactivates what the import created and puts back the
/// situation it changed while it still holds what the import wrote.
/// </summary>
public sealed class ImportadorDeMetodosDePagamento(IMetodosDePagamentoStore metodos, IClock clock) : IImportadorDeCadastro
{
    public string Tipo => "metodos-de-pagamento";

    public string AcaoDeImportar => PagamentosAuditActions.ImportarMetodos;

    public string AcaoDeDesfazer => PagamentosAuditActions.DesfazerImportacaoDeMetodos;

    public string TipoDeObjeto => "metodo-pagamento";

    public IReadOnlyList<string> Colunas => ModeloDaImportacaoDeMetodos.Colunas;

    private sealed record LinhaLida(int Numero, string Nome, bool? Ativo);

    public Task<EscritaPlanejada> PlanejarAsync(IRequestContext request, IReadOnlyList<LinhaDeCadastro> linhas, CancellationToken cancellationToken) =>
        PlanejarAsync(request, linhas, ModoDeImportacao.CriarEAtualizar, cancellationToken);

    public async Task<EscritaPlanejada> PlanejarAsync(IRequestContext request, IReadOnlyList<LinhaDeCadastro> linhas, ModoDeImportacao modo, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (lidas, falhas) = PlanilhaDeCadastro.Ler(linhas, ModeloDaImportacaoDeMetodos.Colunas, [ModeloDaImportacaoDeMetodos.Nome], ModeloDaImportacaoDeMetodos.Apelidos);
        var erros = new List<ErroDeImportacao>(falhas);
        var validas = new List<LinhaLida>();
        foreach (var c in lidas)
        {
            var antes = erros.Count;
            var nome = RegrasDeMetodo.NomeValido(c.Valor(ModeloDaImportacaoDeMetodos.Nome));
            if (nome is null)
            {
                erros.Add(c.Erro(ModeloDaImportacaoDeMetodos.Nome, $"Informe o nome do método (até {RegrasDeMetodo.NomeMaximo} caracteres, sem caracteres de controle)."));
            }

            var texto = c.Valor(ModeloDaImportacaoDeMetodos.Ativo);
            var ativo = PlanilhaDeCadastro.SimNao(texto);
            if (texto.Length > 0 && ativo is null)
            {
                erros.Add(c.Erro(ModeloDaImportacaoDeMetodos.Ativo, "Use sim ou nao."));
            }

            if (erros.Count == antes)
            {
                validas.Add(new LinhaLida(c.Linha, nome!, ativo));
            }
        }

        var vistas = new Dictionary<string, int>();
        foreach (var l in validas.Where(l => !vistas.TryAdd(PlanilhaDeCadastro.Chave(l.Nome), l.Numero)))
        {
            erros.Add(new ErroDeImportacao(l.Numero, ModeloDaImportacaoDeMetodos.Nome, $"O nome repete a linha {vistas[PlanilhaDeCadastro.Chave(l.Nome)]}."));
        }

        if (erros.Count > 0)
        {
            return new EscritaPlanejada(new PlanoDeCadastro([.. erros.OrderBy(e => e.Linha)], []), null);
        }

        var org = request.Organization.OrganizationId;
        await metodos.GarantirDeFabricaAsync(org, clock.UtcNow, cancellationToken);
        var existentes = await metodos.ListarAsync(org, cancellationToken);
        var porNome = existentes.GroupBy(m => PlanilhaDeCadastro.Chave(m.Nome)).ToDictionary(g => g.Key, g => g.First());
        var ordem = existentes.Max(m => m.Ordem);
        var itens = new List<ItemDaPreviaDeCadastro>();
        var criar = new List<MetodoDePagamento>();
        var alterar = new List<(MetodoDePagamento Existente, bool Ativo)>();
        foreach (var l in validas)
        {
            if (!porNome.TryGetValue(PlanilhaDeCadastro.Chave(l.Nome), out var existente))
            {
                if (!modo.PodeCriar())
                {
                    itens.Add(new ItemDaPreviaDeCadastro(l.Numero, l.Nome, AcoesDeCadastro.SemMudanca));
                    continue;
                }

                itens.Add(new ItemDaPreviaDeCadastro(l.Numero, l.Nome, AcoesDeCadastro.Criar));
                criar.Add(new MetodoDePagamento(EntityId.New().Value, null, l.Nome, TipoDeMetodo.Outro, l.Ativo ?? true, ++ordem));
                continue;
            }

            var muda = modo.PodeAtualizar() && existente.Chave is null && l.Ativo is { } ativo && ativo != existente.Ativo;
            itens.Add(new ItemDaPreviaDeCadastro(l.Numero, l.Nome, muda ? AcoesDeCadastro.Atualizar : AcoesDeCadastro.SemMudanca));
            if (muda)
            {
                alterar.Add((existente, l.Ativo!.Value));
            }
        }

        return new EscritaPlanejada(new PlanoDeCadastro([], itens), ct => GravarAsync(org, criar, alterar, ct));
    }

    public async Task<RespostaDoDesfazer> DesfazerAsync(IRequestContext request, JsonObject desfazer, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(desfazer);
        var org = request.Organization.OrganizationId;
        var revertidos = 0;
        foreach (var id in (desfazer["criados"] as JsonArray ?? []).Select(n => Guid.Parse(n!.GetValue<string>())))
        {
            if (await metodos.AcharAsync(org, id, cancellationToken) is { Ativo: true } m && (await metodos.AlterarAsync(org, id, m.Nome, false, cancellationToken)).Existe)
            {
                revertidos++;
            }
        }

        foreach (var n in desfazer["alterados"] as JsonArray ?? [])
        {
            var id = Guid.Parse(n!["id"]!.GetValue<string>());
            var antes = n["antes"]!.GetValue<bool>();
            if (await metodos.AcharAsync(org, id, cancellationToken) is { } m && m.Ativo == n["depois"]!.GetValue<bool>() && (await metodos.AlterarAsync(org, id, m.Nome, antes, cancellationToken)).Existe)
            {
                revertidos++;
            }
        }

        return new RespostaDoDesfazer(ResultadoDoDesfazer.Ok, revertidos);
    }

    private async Task<JsonObject> GravarAsync(Guid org, List<MetodoDePagamento> criar, List<(MetodoDePagamento Existente, bool Ativo)> alterar, CancellationToken ct)
    {
        foreach (var metodo in criar)
        {
            if (!await metodos.CriarAsync(org, metodo, clock.UtcNow, ct))
            {
                throw new CadastroDesatualizadoException("A method name was taken meanwhile.");
            }
        }

        foreach (var (existente, ativo) in alterar)
        {
            var (existe, nomeLivre) = await metodos.AlterarAsync(org, existente.Id, existente.Nome, ativo, ct);
            if (!existe || !nomeLivre)
            {
                throw new CadastroDesatualizadoException("The method changed meanwhile.");
            }
        }

        return new JsonObject
        {
            ["criados"] = new JsonArray([.. criar.Select(m => (JsonNode)m.Id.ToString("D"))]),
            ["alterados"] = new JsonArray([.. alterar.Select(a => (JsonNode)new JsonObject { ["id"] = a.Existente.Id.ToString("D"), ["antes"] = a.Existente.Ativo, ["depois"] = a.Ativo })]),
        };
    }
}
