using Flow4Tech.Kernel.Importacao;
using System.Globalization;
using System.Text.Json.Nodes;
using Flow4Tech.Cardapio.Application;
using Flow4Tech.Financeiro.Domain;
using Flow4Tech.Kernel;

namespace Flow4Tech.Financeiro.Application;

/// <summary>The template of the open bills sheet: one row per bill still to pay in the old system (the balance owed, not the original amount).</summary>
public static class ModeloDaImportacaoDeContas
{
    public const string Fornecedor = "fornecedor";

    public const string Documento = "documento";

    public const string Vencimento = "vencimento";

    public const string Valor = "valor";

    public const string Categoria = "categoria";

    public const string Descricao = "descricao";

    /// <summary>The categories an organization gets on its first read; the preview counts them as available before they are seeded (the preview writes nothing).</summary>
    public static IReadOnlyList<string> CategoriasPadrao { get; } = [.. PlanoDeContas.Padrao.Where(p => p.Tipo == PlanoDeContas.Despesa).Select(p => p.Nome)];

    public const string MotivoDoDesfazer = "Importação desfeita";

    public static IReadOnlyList<string> Colunas { get; } = [Fornecedor, Documento, Vencimento, Valor, Categoria, Descricao];

    public static IReadOnlyDictionary<string, string[]> Apelidos { get; } = new Dictionary<string, string[]>
    {
        [Fornecedor] = ["credor", "favorecido", "nome do fornecedor"],
        [Documento] = ["nota", "nota fiscal", "nf", "titulo", "numero do documento"],
        [Vencimento] = ["data de vencimento", "vence em", "vcto"],
        [Valor] = ["saldo", "saldo pendente", "valor em aberto"],
        [Categoria] = ["tipo de despesa", "conta contabil"],
        [Descricao] = ["historico", "observacao"],
    };

    public const string ExemploCsv =
        "fornecedor;documento;vencimento;valor;categoria;descricao\r\n"
        + "Distribuidora Boa Safra;NF 4521;20/12/2026;1250,00;Insumos;\r\n"
        + "Imobiliária Centro;ALUGUEL-12;05/01/2027;4800,00;Aluguel;Aluguel de janeiro\r\n";
}

/// <summary>
/// Open bills to pay of the old system by spreadsheet (F4-0235). Each row becomes one single bill in the ACTIVE unit, with the due date as it is (past dates are the point: overdue bills must not be lost
/// at the switch). The natural key is supplier + document + due date (ignoring case and accents): the same row again changes nothing, the same key with another value changes the amount while nothing was
/// paid on it and is refused otherwise. The category is the one named in the row (it must exist and be active) or "Outras despesas" (older plans: "Outros"). Undo cancels what the import created and puts back the amounts it changed,
/// refused when any of them received a payment.
/// </summary>
public sealed class ImportadorDeContasAPagar(IContaPagarStore contas, ICategoriaDeDespesaStore categorias, IContasImportadasStore importadas, IClock clock) : IImportadorDeCadastro
{
    public string Tipo => "contas-a-pagar";

    public string AcaoDeImportar => FinanceiroAuditActions.ImportarContas;

    public string AcaoDeDesfazer => FinanceiroAuditActions.DesfazerImportacaoDeContas;

    public string TipoDeObjeto => "conta-pagar";

    private sealed record LinhaLida(int Numero, string Fornecedor, string Documento, DateOnly VenceEm, long ValorCentavos, string? Categoria, string? Descricao)
    {
        public string Chave => PlanilhaDeCadastro.Chave(Fornecedor) + "|" + PlanilhaDeCadastro.Chave(Documento) + "|" + VenceEm.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    private sealed record Escrever(LinhaLida Linha, string Categoria, ContaAPagar? Existente);

    public async Task<EscritaPlanejada> PlanejarAsync(IRequestContext request, IReadOnlyList<LinhaDeCadastro> linhas, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (lidas, falhas) = PlanilhaDeCadastro.Ler(linhas, ModeloDaImportacaoDeContas.Colunas, [ModeloDaImportacaoDeContas.Fornecedor, ModeloDaImportacaoDeContas.Vencimento, ModeloDaImportacaoDeContas.Valor], ModeloDaImportacaoDeContas.Apelidos);
        var erros = new List<ErroDeImportacao>(falhas);
        var validas = new List<LinhaLida>();
        var hoje = RegrasDeContaAPagar.Hoje(clock.UtcNow);
        foreach (var c in lidas)
        {
            if (Ler(c, hoje, erros) is { } linha)
            {
                validas.Add(linha);
            }
        }

        if (erros.Count == 0 && request.Organization.UnitId == Guid.Empty)
        {
            erros.Add(new ErroDeImportacao(1, string.Empty, "Escolha a unidade em que as contas serão lançadas antes de importar."));
        }

        if (erros.Count > 0)
        {
            return Recusada(erros);
        }

        var org = request.Organization.OrganizationId;
        // Read only: an organization that never read its categories has none stored, and the defaults count as available (they are seeded by the apply).
        var guardadas = await categorias.ListarAsync(org, cancellationToken);
        var ativas = (guardadas.Count == 0 ? [.. ModeloDaImportacaoDeContas.CategoriasPadrao.Select(n => new CategoriaDeDespesa(Guid.Empty, n, true))] : guardadas.Where(c => c.Ativo).ToList());
        var itens = new List<ItemDaPreviaDeCadastro>();
        var gravar = new List<Escrever>();
        var vistos = new Dictionary<string, int>();
        var total = 0L;
        foreach (var linha in validas)
        {
            if (!vistos.TryAdd(linha.Chave, linha.Numero))
            {
                erros.Add(new ErroDeImportacao(linha.Numero, ModeloDaImportacaoDeContas.Documento, $"O fornecedor, o documento e o vencimento já aparecem na linha {vistos[linha.Chave]} desta planilha."));
                continue;
            }

            var categoria = linha.Categoria is null
                ? ativas.FirstOrDefault(c => PlanilhaDeCadastro.Chave(c.Nome) is "OUTROS" or "OUTRAS DESPESAS")
                : ativas.FirstOrDefault(c => PlanilhaDeCadastro.Chave(c.Nome) == PlanilhaDeCadastro.Chave(linha.Categoria));
            if (categoria is null)
            {
                erros.Add(new ErroDeImportacao(linha.Numero, ModeloDaImportacaoDeContas.Categoria, linha.Categoria is null ? "Informe a categoria: a categoria \"Outras despesas\" não está disponível." : "Categoria não encontrada entre as ativas."));
                continue;
            }

            var existente = await importadas.AcharAsync(org, linha.Chave, cancellationToken) is { } id ? await contas.AcharAsync(org, id, cancellationToken) : null;
            if (existente is null)
            {
                itens.Add(new ItemDaPreviaDeCadastro(linha.Numero, linha.Fornecedor, AcoesDeCadastro.Criar));
                gravar.Add(new Escrever(linha, categoria.Nome, null));
                total += linha.ValorCentavos;
            }
            else if (existente.ValorCentavos == linha.ValorCentavos)
            {
                itens.Add(new ItemDaPreviaDeCadastro(linha.Numero, linha.Fornecedor, AcoesDeCadastro.SemMudanca));
            }
            else if (existente is { Situacao: ContaAPagar.Aberta, PagoCentavos: 0 })
            {
                itens.Add(new ItemDaPreviaDeCadastro(linha.Numero, linha.Fornecedor, AcoesDeCadastro.Atualizar));
                gravar.Add(new Escrever(linha, string.Empty, existente));
                total += linha.ValorCentavos;
            }
            else
            {
                erros.Add(new ErroDeImportacao(linha.Numero, ModeloDaImportacaoDeContas.Valor, "Esta conta já recebeu pagamento (ou foi encerrada) e o valor não pode mudar."));
            }
        }

        return erros.Count > 0 ? Recusada(erros) : new EscritaPlanejada(new PlanoDeCadastro([], itens, total), ct => GravarAsync(request, gravar, ct));
    }

    public async Task<RespostaDoDesfazer> DesfazerAsync(IRequestContext request, JsonObject desfazer, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(desfazer);
        var org = request.Organization.OrganizationId;
        var criados = (desfazer["criados"] as JsonArray ?? []).Select(n => Guid.Parse(n!.GetValue<string>())).ToList();
        var atualizados = (desfazer["atualizados"] as JsonArray ?? []).Select(n => (Id: Guid.Parse(n!["id"]!.GetValue<string>()), Antes: n["antes"]!.GetValue<long>())).ToList();

        var atuais = new Dictionary<Guid, ContaAPagar>();
        foreach (var id in criados.Concat(atualizados.Select(a => a.Id)))
        {
            if (!await contas.TravarAsync(org, id, cancellationToken) || await contas.AcharAsync(org, id, cancellationToken) is not { } conta || conta.Situacao == ContaAPagar.Cancelada)
            {
                continue;
            }

            if (conta.PagoCentavos > 0)
            {
                return new RespostaDoDesfazer(ResultadoDoDesfazer.Bloqueado, Motivo: "conta-com-pagamento");
            }

            atuais[id] = conta;
        }

        var agora = clock.UtcNow;
        var revertidos = 0;
        foreach (var id in criados.Where(atuais.ContainsKey))
        {
            await contas.CancelarAsync(org, id, new CancelamentoDaConta(ModeloDaImportacaoDeContas.MotivoDoDesfazer, request.UserId, agora), cancellationToken);
            revertidos++;
        }

        foreach (var (id, antes) in atualizados.Where(a => atuais.ContainsKey(a.Id)))
        {
            var conta = atuais[id];
            if (!await contas.AlterarAsync(org, conta with { ValorCentavos = antes, Versao = conta.Versao + 1 }, conta.Versao, agora, cancellationToken))
            {
                throw new CadastroDesatualizadoException("The bill moved during the undo.");
            }

            revertidos++;
        }

        return new RespostaDoDesfazer(ResultadoDoDesfazer.Ok, revertidos);
    }

    private static EscritaPlanejada Recusada(List<ErroDeImportacao> erros) => new(new PlanoDeCadastro([.. erros.OrderBy(e => e.Linha)], []), null);

    private static LinhaLida? Ler(CelulasDaLinha c, DateOnly hoje, List<ErroDeImportacao> erros)
    {
        var antes = erros.Count;
        var fornecedor = c.Valor(ModeloDaImportacaoDeContas.Fornecedor);
        if (fornecedor.Length is < 2 or > 80 || fornecedor.Any(char.IsControl))
        {
            erros.Add(c.Erro(ModeloDaImportacaoDeContas.Fornecedor, "Informe o fornecedor (de 2 a 80 letras)."));
        }

        var documento = c.Valor(ModeloDaImportacaoDeContas.Documento);
        if (documento.Length > 40 || documento.Any(char.IsControl))
        {
            erros.Add(c.Erro(ModeloDaImportacaoDeContas.Documento, "O documento tem no máximo 40 letras."));
        }

        var vencimento = PlanilhaDeCadastro.Data(c.Valor(ModeloDaImportacaoDeContas.Vencimento));
        if (vencimento is not { } venceEm || venceEm < hoje.AddYears(-10) || venceEm > hoje.AddYears(5))
        {
            erros.Add(c.Erro(ModeloDaImportacaoDeContas.Vencimento, "Vencimento inválido. Use dia/mês/ano, por exemplo 20/12/2026."));
        }

        var valor = PlanilhaDeCadastro.Reais(c.Valor(ModeloDaImportacaoDeContas.Valor));
        if (valor is not { } centavos || !RegrasDeContaAPagar.ValorValido(centavos))
        {
            erros.Add(c.Erro(ModeloDaImportacaoDeContas.Valor, "Valor inválido. Use reais maiores que zero com até duas casas, por exemplo 1250,00."));
        }

        var categoria = c.Valor(ModeloDaImportacaoDeContas.Categoria);
        var descricao = c.Valor(ModeloDaImportacaoDeContas.Descricao);
        if (categoria.Length > 40 || descricao.Length > 120 || descricao.Any(char.IsControl))
        {
            erros.Add(c.Erro(categoria.Length > 40 ? ModeloDaImportacaoDeContas.Categoria : ModeloDaImportacaoDeContas.Descricao, "Texto grande demais."));
        }

        return erros.Count == antes ? new LinhaLida(c.Linha, fornecedor, documento, vencimento!.Value, valor!.Value, categoria.Length == 0 ? null : categoria, descricao.Length == 0 ? null : descricao) : null;
    }

    private static string Descricao(LinhaLida l)
    {
        var texto = l.Descricao ?? (l.Documento.Length > 0 ? $"{l.Fornecedor} - {l.Documento}" : l.Fornecedor);
        return texto.Length > 120 ? texto[..120] : texto;
    }

    private async Task<JsonObject> GravarAsync(IRequestContext request, List<Escrever> escritas, CancellationToken ct)
    {
        var org = request.Organization.OrganizationId;
        var agora = clock.UtcNow;
        var criados = new JsonArray();
        var atualizados = new JsonArray();
        await categorias.GarantirPadroesAsync(org, agora, ct);
        var categoriasDaOrg = await categorias.ListarAsync(org, ct);
        foreach (var e in escritas)
        {
            if (e.Existente is { } antes)
            {
                if (!await contas.TravarAsync(org, antes.Id, ct) || await contas.AcharAsync(org, antes.Id, ct) is not { Situacao: ContaAPagar.Aberta, PagoCentavos: 0 } atual
                    || !await contas.AlterarAsync(org, atual with { ValorCentavos = e.Linha.ValorCentavos, Versao = atual.Versao + 1 }, atual.Versao, agora, ct))
                {
                    throw new CadastroDesatualizadoException("The bill moved after the plan.");
                }

                atualizados.Add(new JsonObject { ["id"] = antes.Id.ToString("D"), ["antes"] = antes.ValorCentavos });
                continue;
            }

            var categoriaId = categoriasDaOrg.FirstOrDefault(c => c.Ativo && PlanilhaDeCadastro.Chave(c.Nome) == PlanilhaDeCadastro.Chave(e.Categoria))?.Id ?? throw new CadastroDesatualizadoException("The category is gone.");
            var id = EntityId.New().Value;
            var conta = new ContaAPagar(id, request.Organization.UnitId, id, 1, 1, ContaAPagar.Avulsa, Descricao(e.Linha), categoriaId, e.Linha.ValorCentavos, e.Linha.VenceEm, 0, ContaAPagar.Aberta, 1, request.UserId, agora);
            await contas.InserirAsync(org, [conta], agora, ct);
            await importadas.RegistrarAsync(org, id, e.Linha.Chave, ct);
            criados.Add(id.ToString("D"));
        }

        return new JsonObject { ["criados"] = criados, ["atualizados"] = atualizados };
    }
}
