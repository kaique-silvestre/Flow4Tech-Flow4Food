using Flow4Tech.Kernel.Importacao;
using System.Globalization;
using System.Text.Json.Nodes;
using Flow4Tech.Cardapio.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Pagamentos.Application;
using Flow4Tech.Relatorios.Domain;

namespace Flow4Tech.Relatorios.Application;

/// <summary>The template of the summarized history sheet: one row per day total and one per product, payment method or waiter of that day.</summary>
public static class ModeloDoHistoricoLegado
{
    public const string Dia = "dia";

    public const string Tipo = "tipo";

    public const string Nome = "nome";

    public const string Quantidade = "quantidade";

    /// <summary>The kind stored with every import of the history.</summary>
    public const string TipoDeImportacao = "historico-legado";

    public const string Valor = "valor";

    public const string TipoDia = "DIA";

    public static IReadOnlyList<string> Colunas { get; } = [Dia, Tipo, Nome, Quantidade, Valor];

    public static IReadOnlyDictionary<string, string[]> Apelidos { get; } = new Dictionary<string, string[]>
    {
        [Dia] = ["data", "data da venda"],
        [Tipo] = ["tipo de linha", "linha"],
        [Nome] = ["descricao", "item"],
        [Quantidade] = ["qtd", "qtde", "quantidade vendida"],
        [Valor] = ["total", "faturamento", "valor total"],
    };

    public const string ExemploCsv =
        "dia;tipo;nome;quantidade;valor\r\n"
        + "15/11/2025;dia;;42;3450,00\r\n"
        + "15/11/2025;produto;X-Burger;30;2100,00\r\n"
        + "15/11/2025;produto;Refrigerante;45;1350,00\r\n"
        + "15/11/2025;metodo;Pix;;1950,00\r\n"
        + "15/11/2025;metodo;Dinheiro;;1500,00\r\n"
        + "15/11/2025;garcom;Maria Souza;25;2000,00\r\n"
        + "15/11/2025;garcom;João Pereira;17;1450,00\r\n";

    /// <summary>The line type of a cell ("dia", "produto", "método", "forma de pagamento", "garçom"), or null.</summary>
    public static string? TipoDaLinha(string? texto) => PlanilhaDeCadastro.Chave(texto) switch
    {
        "DIA" => TipoDia,
        "PRODUTO" => DimensoesDoLegado.Produto,
        "METODO" or "FORMA DE PAGAMENTO" or "PAGAMENTO" => DimensoesDoLegado.Metodo,
        "GARCOM" => DimensoesDoLegado.Garcom,
        _ => null,
    };
}

/// <summary>
/// The summarized sales history of the old system by sheet (F4-0254, option B of the owner). Each day of the ACTIVE unit has a total and, optionally, a breakdown by product, payment method and waiter: separate
/// views of the same day, so each one must add up to the day total to the cent or the sheet is refused, with the line, and nothing is adjusted. The days land in the tables of the history of Relatorios (never as
/// comandas, payments, sale events or audit entries of a sale); a name that matches ONE current product, method or account is linked to it, any other stays as text. A day that is not over yet or that already
/// has anything in the new system is refused (the history is never added to real sales); a day imported before with other values is refused (undo the earlier import first); the same values change nothing.
/// Undo deletes the days the import created.
/// </summary>
public sealed class ImportadorDoHistoricoLegado(IHistoricoLegadoStore store, IDiaDoRelatorio dias, ICardapioStore cardapio, IMetodosDePagamentoStore metodos, INomesDeContas contas, IClock clock) : IImportadorDeCadastro
{
    public string Tipo => ModeloDoHistoricoLegado.TipoDeImportacao;

    public string AcaoDeImportar => RelatoriosAuditActions.ImportarHistorico;

    public string AcaoDeDesfazer => RelatoriosAuditActions.DesfazerImportacaoDoHistorico;

    /// <summary>Correcting a day is undo plus import, whenever it is noticed: undoing removes exactly the days that import created.</summary>
    public bool DesfazQualquerImportacao => true;

    public string TipoDeObjeto => "historico-legado";

    private sealed record LinhaLida(int Numero, DateOnly Dia, string Tipo, string Nome, long Quantidade, long ValorCentavos);

    private sealed class DiaLido(LinhaLida total)
    {
        public LinhaLida Total { get; } = total;

        public List<LinhaLida> Linhas { get; } = [];
    }

    public async Task<EscritaPlanejada> PlanejarAsync(IRequestContext request, IReadOnlyList<LinhaDeCadastro> linhas, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (lidas, falhas) = PlanilhaDeCadastro.Ler(linhas, ModeloDoHistoricoLegado.Colunas, [ModeloDoHistoricoLegado.Dia, ModeloDoHistoricoLegado.Tipo, ModeloDoHistoricoLegado.Valor], ModeloDoHistoricoLegado.Apelidos);
        var erros = new List<ErroDeImportacao>(falhas);
        var validas = new List<LinhaLida>();
        foreach (var c in lidas)
        {
            if (Ler(c, erros) is { } linha)
            {
                validas.Add(linha);
            }
        }

        if (erros.Count == 0 && request.Organization.UnitId == Guid.Empty)
        {
            erros.Add(new ErroDeImportacao(1, string.Empty, "Escolha a unidade em que o histórico será importado antes de importar."));
        }

        if (erros.Count > 0)
        {
            return Recusada(erros);
        }

        var porDia = Agrupar(validas, erros);
        Conferir(porDia, erros);
        if (erros.Count > 0)
        {
            return Recusada(erros);
        }

        var org = request.Organization.OrganizationId;
        var unidade = request.Organization.UnitId;
        var datas = porDia.Keys.ToList();
        var hoje = await dias.DoInstanteAsync(request.Organization, clock.UtcNow, cancellationToken);
        var comVenda = await store.DiasComVendaNovaAsync(org, unidade, datas, cancellationToken);
        var existentes = (await store.DiasAsync(org, unidade, datas, cancellationToken)).ToDictionary(d => d.Dia);
        var acaoDoDia = new Dictionary<DateOnly, string>();
        foreach (var (dia, lido) in porDia)
        {
            if (!RegrasDoHistoricoLegado.DiaEncerrado(dia, hoje))
            {
                erros.Add(new ErroDeImportacao(lido.Total.Numero, ModeloDoHistoricoLegado.Dia, "Este dia ainda não terminou. Importe só dias anteriores a hoje."));
            }
            else if (comVenda.Contains(dia))
            {
                erros.Add(new ErroDeImportacao(lido.Total.Numero, ModeloDoHistoricoLegado.Dia, "Este dia já tem vendas no sistema novo. O histórico importado nunca é somado a elas: tire este dia da planilha."));
            }
            else if (existentes.TryGetValue(dia, out var antes))
            {
                if (Igual(antes, lido))
                {
                    acaoDoDia[dia] = AcoesDeCadastro.SemMudanca;
                }
                else
                {
                    erros.Add(new ErroDeImportacao(lido.Total.Numero, ModeloDoHistoricoLegado.Dia, "Este dia já foi importado com outros valores. Desfaça a importação anterior antes de trocar os números."));
                }
            }
            else
            {
                acaoDoDia[dia] = AcoesDeCadastro.Criar;
            }
        }

        if (erros.Count > 0)
        {
            return Recusada(erros);
        }

        var itens = validas.OrderBy(l => l.Numero).Select(l => new ItemDaPreviaDeCadastro(l.Numero, Rotulo(l), acaoDoDia[l.Dia])).ToList();
        var total = porDia.Where(d => acaoDoDia[d.Key] == AcoesDeCadastro.Criar).Sum(d => d.Value.Total.ValorCentavos);
        var gravar = porDia.Where(d => acaoDoDia[d.Key] == AcoesDeCadastro.Criar).Select(d => d.Value).OrderBy(d => d.Total.Dia).ToList();
        return new EscritaPlanejada(new PlanoDeCadastro([], itens, total), ct => GravarAsync(request, gravar, ct));
    }

    public async Task<RespostaDoDesfazer> DesfazerAsync(IRequestContext request, JsonObject desfazer, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(desfazer);
        var unidade = Guid.Parse(desfazer["unidadeId"]!.GetValue<string>());
        var datas = (desfazer["dias"] as JsonArray ?? []).Select(n => DateOnly.ParseExact(n!.GetValue<string>(), "yyyy-MM-dd", CultureInfo.InvariantCulture)).ToList();
        var apagados = await store.ExcluirDiasAsync(request.Organization.OrganizationId, unidade, datas, cancellationToken);
        return new RespostaDoDesfazer(ResultadoDoDesfazer.Ok, apagados);
    }

    private static EscritaPlanejada Recusada(List<ErroDeImportacao> erros) => new(new PlanoDeCadastro([.. erros.OrderBy(e => e.Linha).ThenBy(e => e.Coluna, StringComparer.Ordinal)], []), null);

    private static string Rotulo(LinhaLida l) => l.Tipo == ModeloDoHistoricoLegado.TipoDia ? l.Dia.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : $"{l.Dia:dd/MM/yyyy} · {l.Nome}";

    private static LinhaLida? Ler(CelulasDaLinha c, List<ErroDeImportacao> erros)
    {
        var antes = erros.Count;
        var dia = PlanilhaDeCadastro.Data(c.Valor(ModeloDoHistoricoLegado.Dia));
        if (dia is null || dia < RegrasDoHistoricoLegado.DiaMinimo)
        {
            erros.Add(c.Erro(ModeloDoHistoricoLegado.Dia, "Data inválida. Use dia/mês/ano, por exemplo 15/11/2025."));
        }

        var tipo = ModeloDoHistoricoLegado.TipoDaLinha(c.Valor(ModeloDoHistoricoLegado.Tipo));
        if (tipo is null)
        {
            erros.Add(c.Erro(ModeloDoHistoricoLegado.Tipo, "Tipo inválido. Use dia, produto, metodo ou garcom."));
        }

        var nome = c.Valor(ModeloDoHistoricoLegado.Nome);
        if (tipo is not null and not ModeloDoHistoricoLegado.TipoDia && (nome.Length is 0 or > RegrasDoHistoricoLegado.NomeMaximo || nome.Any(char.IsControl)))
        {
            erros.Add(c.Erro(ModeloDoHistoricoLegado.Nome, $"Informe o nome do {NomeDoTipo(tipo)} (até {RegrasDoHistoricoLegado.NomeMaximo} letras)."));
        }

        var textoDaQuantidade = c.Valor(ModeloDoHistoricoLegado.Quantidade);
        long quantidade = 0;
        if (textoDaQuantidade.Length > 0)
        {
            if (textoDaQuantidade.Length > 7 || !textoDaQuantidade.All(char.IsAsciiDigit))
            {
                erros.Add(c.Erro(ModeloDoHistoricoLegado.Quantidade, "Quantidade inválida. Use um número inteiro, sem casas decimais."));
            }
            else
            {
                quantidade = long.Parse(textoDaQuantidade, CultureInfo.InvariantCulture);
            }
        }
        else if (tipo == DimensoesDoLegado.Produto)
        {
            erros.Add(c.Erro(ModeloDoHistoricoLegado.Quantidade, "Informe a quantidade vendida do produto."));
        }

        var valor = PlanilhaDeCadastro.Reais(c.Valor(ModeloDoHistoricoLegado.Valor));
        if (valor is null)
        {
            erros.Add(c.Erro(ModeloDoHistoricoLegado.Valor, "Valor inválido. Use reais com até duas casas, por exemplo 1250,00 (sem ponto de milhar)."));
        }

        return erros.Count == antes ? new LinhaLida(c.Linha, dia!.Value, tipo!, tipo == ModeloDoHistoricoLegado.TipoDia ? string.Empty : nome, quantidade, valor!.Value) : null;
    }

    private static string NomeDoTipo(string tipo) => tipo switch
    {
        DimensoesDoLegado.Produto => "produto",
        DimensoesDoLegado.Metodo => "método de pagamento",
        _ => "garçom",
    };

    /// <summary>One <c>dia</c> row per date and no repeated name inside a breakdown; a breakdown row of a day without a <c>dia</c> row is refused.</summary>
    private static Dictionary<DateOnly, DiaLido> Agrupar(List<LinhaLida> validas, List<ErroDeImportacao> erros)
    {
        var porDia = new Dictionary<DateOnly, DiaLido>();
        foreach (var l in validas.Where(l => l.Tipo == ModeloDoHistoricoLegado.TipoDia))
        {
            if (!porDia.TryAdd(l.Dia, new DiaLido(l)))
            {
                erros.Add(new ErroDeImportacao(l.Numero, ModeloDoHistoricoLegado.Dia, $"O total deste dia já aparece na linha {porDia[l.Dia].Total.Numero}."));
            }
        }

        var vistos = new Dictionary<string, int>();
        foreach (var l in validas.Where(l => l.Tipo != ModeloDoHistoricoLegado.TipoDia))
        {
            if (!porDia.TryGetValue(l.Dia, out var dia))
            {
                erros.Add(new ErroDeImportacao(l.Numero, ModeloDoHistoricoLegado.Dia, "Falta a linha de tipo dia com o total deste dia."));
                continue;
            }

            var chave = $"{l.Dia:yyyy-MM-dd}|{l.Tipo}|{PlanilhaDeCadastro.Chave(l.Nome)}";
            if (!vistos.TryAdd(chave, l.Numero))
            {
                erros.Add(new ErroDeImportacao(l.Numero, ModeloDoHistoricoLegado.Nome, $"Este nome já aparece na linha {vistos[chave]} deste dia."));
                continue;
            }

            dia.Linhas.Add(l);
        }

        return porDia;
    }

    /// <summary>Each breakdown present must add up to the total of its day. A difference is an error on the line of the day (with the lines that were added): it is never adjusted.</summary>
    private static void Conferir(Dictionary<DateOnly, DiaLido> porDia, List<ErroDeImportacao> erros)
    {
        foreach (var dia in porDia.Values)
        {
            foreach (var dimensao in DimensoesDoLegado.Todas)
            {
                var doTipo = dia.Linhas.Where(l => l.Tipo == dimensao).ToList();
                if (doTipo.Count > 0 && !RegrasDoHistoricoLegado.Fecha(dia.Total.ValorCentavos, doTipo.Select(l => l.ValorCentavos)))
                {
                    var soma = doTipo.Sum(l => l.ValorCentavos);
                    var numeros = string.Join(", ", doTipo.OrderBy(l => l.Numero).Take(10).Select(l => l.Numero));
                    erros.Add(new ErroDeImportacao(
                        dia.Total.Numero,
                        ModeloDoHistoricoLegado.Valor,
                        $"A soma dos {DimensoesDoLegado.Plural(dimensao)} ({RegrasDoHistoricoLegado.Reais(soma)}, linhas {numeros}{(doTipo.Count > 10 ? "..." : string.Empty)}) não fecha com o total do dia ({RegrasDoHistoricoLegado.Reais(dia.Total.ValorCentavos)}). Nada foi ajustado: corrija a planilha."));
                }
            }
        }
    }

    private static bool Igual(DiaLegado antes, DiaLido lido)
    {
        if (antes.TotalCentavos != lido.Total.ValorCentavos || (antes.Comandas ?? 0) != lido.Total.Quantidade || antes.Linhas.Count != lido.Linhas.Count)
        {
            return false;
        }

        var guardadas = antes.Linhas.ToDictionary(l => (l.Dimensao, l.NomeChave), l => (l.Quantidade, l.ValorCentavos));
        return lido.Linhas.All(l => guardadas.TryGetValue((l.Tipo, PlanilhaDeCadastro.Chave(l.Nome)), out var g) && g == (l.Quantidade, l.ValorCentavos));
    }

    private async Task<JsonObject> GravarAsync(IRequestContext request, List<DiaLido> dias, CancellationToken ct)
    {
        var org = request.Organization.OrganizationId;
        var unidade = request.Organization.UnitId;
        var produtos = Indice((await cardapio.ListarProdutosAsync(org, unidade, true, ct)).Select(p => (p.Nome, p.Id, (string?)null)));
        await metodos.GarantirDeFabricaAsync(org, clock.UtcNow, ct); // the factory methods are created on first use: a house that never took a payment has none to match yet
        var formas = Indice((await metodos.ListarAsync(org, ct)).Select(m => (m.Nome, m.Id, (string?)(m.Chave ?? ChaveDoMetodoPersonalizado))));
        var garcons = Indice((await contas.ListarAsync(request.Organization, ct)).Select(c => (c.Value, c.Key, (string?)null)));
        var agora = clock.UtcNow;
        var gravados = new JsonArray();
        foreach (var dia in dias)
        {
            var linhas = dia.Linhas.Select(l =>
            {
                var chave = PlanilhaDeCadastro.Chave(l.Nome);
                var alvo = l.Tipo switch
                {
                    DimensoesDoLegado.Produto => produtos,
                    DimensoesDoLegado.Metodo => formas,
                    _ => garcons,
                };
                var achado = alvo.TryGetValue(chave, out var unico) ? unico : null;
                return new LinhaLegada(l.Tipo, l.Nome, chave, achado?.Id, l.Tipo == DimensoesDoLegado.Metodo ? achado?.Chave : null, l.Quantidade, l.ValorCentavos);
            }).ToList();
            var comandas = dia.Total.Quantidade > 0 ? (int)dia.Total.Quantidade : (int?)null;
            if (!await store.GravarDiaAsync(org, unidade, new DiaLegado(dia.Total.Dia, dia.Total.ValorCentavos, comandas, linhas), request.UserId, agora, ct))
            {
                throw new CadastroDesatualizadoException("The day was imported meanwhile.");
            }

            gravados.Add(dia.Total.Dia.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        }

        return new JsonObject { ["unidadeId"] = unidade.ToString("D"), ["dias"] = gravados };
    }

    /// <summary>The name key to what it points to, only when ONE thing has that name (two with the same name would be a guess, so the name stays text).</summary>
    private static Dictionary<string, Alvo> Indice(IEnumerable<(string Nome, Guid Id, string? Chave)> itens) =>
        itens.GroupBy(i => PlanilhaDeCadastro.Chave(i.Nome)).Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => new Alvo(g.Single().Id, g.Single().Chave));

    /// <summary>What the read model keeps as the method of a payment made with a method the organization created (the same key as the payment itself; this module may not read the payments' domain).</summary>
    private const string ChaveDoMetodoPersonalizado = "personalizado";

    private sealed record Alvo(Guid Id, string? Chave);
}

/// <summary>An import of the history as the screen that undoes one lists it. <c>PrimeiroDia</c> and <c>UltimoDia</c> are the days it created (the first and last of its undo record).</summary>
public sealed record ImportacaoDoHistorico(Guid Id, DateTimeOffset CriadoEm, Guid CriadoPor, string? CriadoPorNome, Guid UnidadeId, string? UnidadeNome, DateOnly PrimeiroDia, DateOnly UltimoDia, int Dias, long TotalCentavos, bool Desfeita, DateTimeOffset? DesfeitaEm);

/// <summary>The list of the imports of the history, newest first, undone ones included: any of them can be undone at any time, so the screen needs to find an old one.</summary>
public sealed class ConsultaDasImportacoesDoHistorico(IUnitOfWork unitOfWork, IImportacoesDeCadastroStore store, INomesDeContas contas, IHistoricoLegadoStore historico)
{
    public Task<IReadOnlyList<ImportacaoDoHistorico>> ListarAsync(IRequestContext request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var lista = await store.ListarAsync(request.Organization.OrganizationId, ModeloDoHistoricoLegado.TipoDeImportacao, ct);
                var nomes = await contas.ListarAsync(request.Organization, ct);
                var unidades = await historico.NomesDeUnidadesAsync(request.Organization.OrganizationId, [.. lista.Select(UnidadeDe).Distinct()], ct);
                return (IReadOnlyList<ImportacaoDoHistorico>)[.. lista.Select(i => Para(i, nomes, unidades))];
            },
            cancellationToken);
    }

    /// <summary>The unit the import was made in, as its undo record stores it: the undo removes the days of THAT unit, whichever unit the session is in.</summary>
    private static Guid UnidadeDe(ImportacaoDeCadastro i) => Guid.Parse(i.Desfazer["unidadeId"]!.GetValue<string>());

    private static ImportacaoDoHistorico Para(ImportacaoDeCadastro i, IReadOnlyDictionary<Guid, string> nomes, IReadOnlyDictionary<Guid, string> unidades)
    {
        var dias = (i.Desfazer["dias"] as JsonArray ?? []).Select(n => DateOnly.ParseExact(n!.GetValue<string>(), "yyyy-MM-dd", CultureInfo.InvariantCulture)).Order().ToList();
        return new ImportacaoDoHistorico(i.Id, i.CriadoEm, i.CriadoPor, nomes.GetValueOrDefault(i.CriadoPor), UnidadeDe(i), unidades.GetValueOrDefault(UnidadeDe(i)), dias.FirstOrDefault(), dias.LastOrDefault(), dias.Count, i.Resumo.TotalCentavos, i.DesfeitaEm is not null, i.DesfeitaEm);
    }
}
