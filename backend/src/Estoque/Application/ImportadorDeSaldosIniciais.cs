using System.Globalization;
using System.Text.Json.Nodes;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Importacao;

namespace Flow4Tech.Estoque.Application;

/// <summary>The template of the opening balances sheet (F4-0313).</summary>
public static class ModeloDaImportacaoDeSaldos
{
    public const string Insumo = "insumo";

    public const string Quantidade = "quantidade";

    public const string Medida = "medida";

    public const string ValorTotal = "valor-total";

    public static IReadOnlyList<string> Colunas { get; } = [Insumo, Quantidade, Medida, ValorTotal];

    public static IReadOnlyDictionary<string, string[]> Apelidos { get; } = new Dictionary<string, string[]>
    {
        [Insumo] = ["produto", "item", "nome", "ingrediente"],
        [Quantidade] = ["qtd", "qtde", "saldo", "estoque"],
        [Medida] = ["unidade", "un"],
        [ValorTotal] = ["valor total", "custo total", "valor"],
    };

    public const string ExemploCsv =
        "insumo;quantidade;medida;valor-total\r\n"
        + "Farinha de trigo;25;kg;112,50\r\n"
        + "Queijo muçarela;8,5;kg;\r\n";
}

/// <summary>
/// Opening balances of the ACTIVE unit by spreadsheet (F4-0313): one row per existing supply (matched by name, ignoring case and accents), written ONLY through the stock book as a movement of kind
/// <c>saldo-inicial</c> with the same idempotency key the older stock import uses, so the same sheet again changes nothing. An item that already moved in the unit takes no opening balance (use a count or a manual
/// entry), and a balance already written with other values is refused, so the modes only decide whether a missing balance may be written (<c>so-atualizar</c> writes nothing: a balance is never changed here). Undo
/// reverses the movements, and is refused (<c>saldo-ja-movimentado</c>) once any of the items moved again.
/// </summary>
public sealed class ImportadorDeSaldosIniciais(CatalogoDeInsumos catalogo, LivroDeEstoque livro) : IImportadorDeCadastro
{
    public string Tipo => "saldos-iniciais";

    public string AcaoDeImportar => EstoqueAuditActions.SaldoInicialImportar;

    public string AcaoDeDesfazer => EstoqueAuditActions.SaldoInicialDesfazerImportacao;

    public string TipoDeObjeto => "saldo-inicial";

    public IReadOnlyList<string> Colunas => ModeloDaImportacaoDeSaldos.Colunas;

    private const string Motivo = "Saldo inicial por planilha";

    private sealed record LinhaLida(int Numero, string Insumo, decimal Quantidade, string? Medida, long? ValorTotalCentavos);

    private sealed record Saldo(LinhaLida Linha, InsumoDoCatalogo Insumo, decimal NaBase);

    private static string Chave(Guid unidade, Guid insumo) => $"saldo-inicial:{unidade:N}:{insumo:N}";

    public Task<EscritaPlanejada> PlanejarAsync(IRequestContext request, IReadOnlyList<LinhaDeCadastro> linhas, CancellationToken cancellationToken) =>
        PlanejarAsync(request, linhas, ModoDeImportacao.CriarEAtualizar, cancellationToken);

    public async Task<EscritaPlanejada> PlanejarAsync(IRequestContext request, IReadOnlyList<LinhaDeCadastro> linhas, ModoDeImportacao modo, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (lidas, falhas) = PlanilhaDeCadastro.Ler(linhas, ModeloDaImportacaoDeSaldos.Colunas, [ModeloDaImportacaoDeSaldos.Insumo, ModeloDaImportacaoDeSaldos.Quantidade], ModeloDaImportacaoDeSaldos.Apelidos);
        var erros = new List<ErroDeImportacao>(falhas);
        var validas = new List<LinhaLida>();
        foreach (var c in lidas)
        {
            var antes = erros.Count;
            var nome = c.Valor(ModeloDaImportacaoDeSaldos.Insumo);
            if (nome.Length is 0 or > 120 || nome.Any(char.IsControl))
            {
                erros.Add(c.Erro(ModeloDaImportacaoDeSaldos.Insumo, "Informe o nome do insumo."));
            }

            var quantidade = Quantidade(c.Valor(ModeloDaImportacaoDeSaldos.Quantidade));
            if (quantidade is null)
            {
                erros.Add(c.Erro(ModeloDaImportacaoDeSaldos.Quantidade, "Quantidade inválida. Use número maior que zero com até 3 casas, com vírgula, por exemplo 2,5."));
            }

            var texto = c.Valor(ModeloDaImportacaoDeSaldos.ValorTotal);
            var valor = texto.Length == 0 ? null : PlanilhaDeCadastro.Reais(texto);
            if (texto.Length > 0 && (valor is null || valor > LivroDeEstoque.MaximoDeCentavos))
            {
                erros.Add(c.Erro(ModeloDaImportacaoDeSaldos.ValorTotal, "Valor inválido. Use reais com até 2 casas, por exemplo 112,50."));
            }

            if (erros.Count == antes)
            {
                var medida = c.Valor(ModeloDaImportacaoDeSaldos.Medida);
                validas.Add(new LinhaLida(c.Linha, nome, quantidade!.Value, medida.Length == 0 ? null : medida, valor));
            }
        }

        var vistas = new Dictionary<string, int>();
        foreach (var l in validas.Where(l => !vistas.TryAdd(PlanilhaDeCadastro.Chave(l.Insumo), l.Numero)))
        {
            erros.Add(new ErroDeImportacao(l.Numero, ModeloDaImportacaoDeSaldos.Insumo, $"O insumo repete a linha {vistas[PlanilhaDeCadastro.Chave(l.Insumo)]}."));
        }

        if (erros.Count > 0)
        {
            return new EscritaPlanejada(new PlanoDeCadastro([.. erros.OrderBy(e => e.Linha)], []), null);
        }

        var unidade = request.Organization.UnitId;
        var existentes = (await catalogo.TodosAsync(request, cancellationToken)).Values.GroupBy(i => PlanilhaDeCadastro.Chave(i.Nome)).ToDictionary(g => g.Key, g => g.First());
        var movidos = await livro.InsumosMovidosAsync(request, cancellationToken);
        var gravados = await livro.PorChavesAsync(
            request,
            [.. validas.Select(l => existentes.GetValueOrDefault(PlanilhaDeCadastro.Chave(l.Insumo))).OfType<InsumoDoCatalogo>().Select(i => Chave(unidade, i.Id))],
            cancellationToken);
        var itens = new List<ItemDaPreviaDeCadastro>();
        var novos = new List<Saldo>();
        long total = 0;
        foreach (var l in validas)
        {
            if (!existentes.TryGetValue(PlanilhaDeCadastro.Chave(l.Insumo), out var insumo))
            {
                erros.Add(new ErroDeImportacao(l.Numero, ModeloDaImportacaoDeSaldos.Insumo, "Insumo não encontrado. Cadastre-o antes."));
                continue;
            }

            if (insumo.NaBase(l.Quantidade, l.Medida) is not { } naBase)
            {
                erros.Add(new ErroDeImportacao(l.Numero, ModeloDaImportacaoDeSaldos.Medida, "A medida não serve para este insumo. Deixe em branco para a unidade base, ou use kg (para g) e L (para ml)."));
                continue;
            }

            if (gravados.TryGetValue(Chave(unidade, insumo.Id), out var gravado))
            {
                if (gravado.Quantidade == naBase && gravado.ValorPagoCentavos == l.ValorTotalCentavos)
                {
                    itens.Add(new ItemDaPreviaDeCadastro(l.Numero, insumo.Nome, AcoesDeCadastro.SemMudanca));
                }
                else
                {
                    erros.Add(new ErroDeImportacao(l.Numero, ModeloDaImportacaoDeSaldos.Quantidade, "Este insumo já recebeu um saldo inicial com outros valores. Corrija com uma contagem ou uma entrada manual."));
                }

                continue;
            }

            if (!modo.PodeCriar())
            {
                itens.Add(new ItemDaPreviaDeCadastro(l.Numero, insumo.Nome, AcoesDeCadastro.SemMudanca));
                continue;
            }

            if (!insumo.Ativo || !insumo.ControlaEstoque)
            {
                erros.Add(new ErroDeImportacao(l.Numero, ModeloDaImportacaoDeSaldos.Insumo, insumo.Ativo ? "Este insumo não controla estoque." : "Este insumo está inativo."));
                continue;
            }

            if (movidos.Contains(insumo.Id))
            {
                erros.Add(new ErroDeImportacao(l.Numero, ModeloDaImportacaoDeSaldos.Insumo, "Este insumo já tem movimentos nesta unidade. Saldo inicial só vale para insumo sem movimento; use uma contagem ou uma entrada manual."));
                continue;
            }

            itens.Add(new ItemDaPreviaDeCadastro(l.Numero, insumo.Nome, AcoesDeCadastro.Criar));
            novos.Add(new Saldo(l, insumo, naBase));
            total += l.ValorTotalCentavos ?? 0;
        }

        return erros.Count > 0
            ? new EscritaPlanejada(new PlanoDeCadastro([.. erros.OrderBy(e => e.Linha)], []), null)
            : new EscritaPlanejada(new PlanoDeCadastro([], itens, total), ct => GravarAsync(request, novos, ct));
    }

    public async Task<RespostaDoDesfazer> DesfazerAsync(IRequestContext request, JsonObject desfazer, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(desfazer);
        var unidade = Guid.Parse(desfazer["unidadeId"]!.GetValue<string>());
        var feitos = (desfazer["movimentos"] as JsonArray ?? []).Select(n => (Insumo: Guid.Parse(n!["insumoId"]!.GetValue<string>()), Movimento: Guid.Parse(n["movimentoId"]!.GetValue<string>()))).ToList();
        var chaves = feitos.Select(f => new ChaveDoSaldo(unidade, f.Insumo)).ToList();
        var atuais = await livro.TravarAsync(request, chaves, cancellationToken);
        var gravados = await livro.PorChavesAsync(request, [.. feitos.Select(f => Chave(unidade, f.Insumo))], cancellationToken);
        foreach (var (insumo, _) in feitos)
        {
            var original = gravados.GetValueOrDefault(Chave(unidade, insumo));
            var atual = atuais[new ChaveDoSaldo(unidade, insumo)];
            if (original is null || original.EstornadoPorId is not null || atual.Quantidade != original.SaldoQuantidade || atual.ValorCentavos != original.SaldoValorCentavos)
            {
                return new RespostaDoDesfazer(ResultadoDoDesfazer.Bloqueado, Motivo: "saldo-ja-movimentado");
            }
        }

        if (feitos.Count > 0)
        {
            _ = await livro.LancarAsync(request, [.. feitos.Select(f => (Lancamento)new LancamentoDeEstorno(unidade, f.Insumo, $"desfazer-saldo-inicial:{f.Movimento:N}", "Importação de saldos desfeita", f.Movimento))], cancellationToken);
        }

        return new RespostaDoDesfazer(ResultadoDoDesfazer.Ok, feitos.Count);
    }

    private static decimal? Quantidade(string texto)
    {
        var separador = texto.IndexOfAny([',', '.']);
        var inteiro = separador < 0 ? texto : texto[..separador];
        var fracao = separador < 0 ? string.Empty : texto[(separador + 1)..];
        if (inteiro.Length is 0 or > 7 || fracao.Length > 3 || (separador >= 0 && fracao.Length == 0) || !(inteiro + fracao).All(char.IsAsciiDigit) || (texto.Contains('.', StringComparison.Ordinal) && fracao.Length == 3))
        {
            return null;
        }

        var valor = decimal.Parse(inteiro + (fracao.Length == 0 ? string.Empty : "." + fracao), NumberStyles.Number, CultureInfo.InvariantCulture);
        return valor is > 0 and <= 1_000_000m ? valor : null;
    }

    private async Task<JsonObject> GravarAsync(IRequestContext request, List<Saldo> novos, CancellationToken ct)
    {
        var unidade = request.Organization.UnitId;
        if (novos.Count == 0)
        {
            return new JsonObject { ["unidadeId"] = unidade.ToString("D"), ["movimentos"] = new JsonArray() };
        }

        // Locked first, then looked at again: an item that moved (or lost its stock control) since the plan refuses the whole sheet.
        await catalogo.TravarAsync(request, [.. novos.Select(s => s.Insumo.Id)], ct);
        var movidos = await livro.InsumosMovidosAsync(request, ct);
        var atuais = await catalogo.TodosAsync(request, ct);
        if (novos.Any(s => movidos.Contains(s.Insumo.Id) || !atuais.TryGetValue(s.Insumo.Id, out var i) || !i.Ativo || !i.ControlaEstoque))
        {
            throw new CadastroDesatualizadoException("An item changed after the plan.");
        }

        try
        {
            var feitos = await livro.LancarAsync(request, [.. novos.Select(s => (Lancamento)new LancamentoDeEntrada(unidade, s.Insumo.Id, Chave(unidade, s.Insumo.Id), Motivo, TiposDeMovimento.SaldoInicial, s.NaBase, s.Linha.ValorTotalCentavos))], ct);
            return new JsonObject
            {
                ["unidadeId"] = unidade.ToString("D"),
                ["movimentos"] = new JsonArray([.. feitos.Select(f => (JsonNode)new JsonObject { ["insumoId"] = f.Movimento.InsumoId.ToString("D"), ["movimentoId"] = f.Movimento.Id.ToString("D") })]),
            };
        }
        catch (MovimentoRecusadoException e)
        {
            throw new CadastroDesatualizadoException("The stock book refused a movement.", e);
        }
    }
}
