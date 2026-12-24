using Flow4Tech.Kernel.Importacao;
using System.Globalization;
using System.Text.Json.Nodes;
using Flow4Tech.Cardapio.Application;
using Flow4Tech.Estoque.Domain;
using Flow4Tech.Kernel;

namespace Flow4Tech.Estoque.Application;

public enum MotivoDoNumero
{
    Ok,
    Invalido,
    Ambiguo,
}

public enum MotivoDaQuantidade
{
    Nenhum,
    NaoPositiva,
    UnidadeIncompativel,
    AcimaDoLimite,
    CasasDemais,
}

/// <summary><paramref name="Base"/> is set exactly when <paramref name="Motivo"/> is <see cref="MotivoDaQuantidade.Nenhum"/>.</summary>
public sealed record ConversaoDeQuantidade(decimal? Base, MotivoDaQuantidade Motivo, string? Mensagem);

/// <summary>The template of the recipes sheet: one row per product + ingredient. A blank unit is the ingredient's own base unit.</summary>
public static class ModeloDaImportacaoDeFichas
{
    public const string Produto = "produto";

    public const string Insumo = "insumo";

    public const string Quantidade = "quantidade";

    public const string Unidade = "unidade";

    /// <summary>Digits the reader accepts after the separator, so a value with more precision than the stock keeps is refused with a reason instead of "invalid".</summary>
    private const int CasasLidas = 8;

    public static IReadOnlyList<string> Colunas { get; } = [Produto, Insumo, Quantidade, Unidade];

    public static IReadOnlyDictionary<string, string[]> Apelidos { get; } = new Dictionary<string, string[]>
    {
        [Produto] = ["nome do produto", "prato", "item do cardapio"],
        [Insumo] = ["ingrediente", "nome do insumo", "materia prima"],
        [Quantidade] = ["qtd", "qtde", "quantidade por porcao"],
        [Unidade] = ["unidade de medida", "medida", "un"],
    };

    public const string ExemploCsv =
        "produto;insumo;quantidade;unidade\r\n"
        + "Pizza Calabresa;Queijo Muçarela;0,2;kg\r\n"
        + "Pizza Calabresa;Calabresa;150;g\r\n"
        + "Pizza Calabresa;Massa;1;un\r\n";

    /// <summary>
    /// "0,2" or "150" as typed, decimals untouched. Same rule as the stock import: one "," or "." and digits; a dot with exactly three digits after it ("1.500", "0.125") is AMBIGUOUS (one and a half or
    /// one thousand five hundred) and refused: write the comma ("1,500"). Anything else (a sign, letters, a thousand separator) is no number.
    /// </summary>
    public static (decimal? Valor, MotivoDoNumero Motivo) Numero(string? texto)
    {
        var t = texto?.Trim() ?? string.Empty;
        var separador = t.IndexOfAny([',', '.']);
        var inteiro = separador < 0 ? t : t[..separador];
        var fracao = separador < 0 ? string.Empty : t[(separador + 1)..];
        if (inteiro.Length is 0 or > 9 || fracao.Length > CasasLidas || (separador >= 0 && fracao.Length == 0) || !(inteiro + fracao).All(char.IsAsciiDigit))
        {
            return (null, MotivoDoNumero.Invalido);
        }

        return t[separador < 0 ? 0 : separador] == '.' && fracao.Length == 3
            ? (null, MotivoDoNumero.Ambiguo)
            : (decimal.Parse(inteiro + "." + (fracao.Length == 0 ? "0" : fracao), CultureInfo.InvariantCulture), MotivoDoNumero.Ok);
    }

    /// <summary>The unit as the domain spells it (<c>un</c>, <c>g</c>, <c>kg</c>, <c>ml</c>, <c>L</c>); blank is blank; null when unknown.</summary>
    public static string? Unidades(string? texto) => PlanilhaDeCadastro.Chave(texto) switch
    {
        "" => string.Empty,
        "UN" => "un",
        "G" => "g",
        "KG" => "kg",
        "ML" => "ml",
        "L" => "L",
        _ => null,
    };

    /// <summary>
    /// The quantity in the ingredient's base unit, or why it is refused. Nothing is rounded: the stock keeps <see cref="Conversoes.Casas"/> decimals of the BASE unit, so 0,0125 kg (12,5 g) fits and
    /// 0,0125 g does not.
    /// </summary>
    public static ConversaoDeQuantidade ParaBase(string baseDoInsumo, string insumo, decimal quantidade, string unidade)
    {
        if (quantidade <= 0)
        {
            return new ConversaoDeQuantidade(null, MotivoDaQuantidade.NaoPositiva, "A quantidade deve ser maior que zero.");
        }

        if (Conversoes.Fator(baseDoInsumo, unidade) is not { } fator)
        {
            return new ConversaoDeQuantidade(null, MotivoDaQuantidade.UnidadeIncompativel, $"Unidade incompatível: \"{insumo}\" é controlado em {baseDoInsumo}; use {Compativeis(baseDoInsumo)}.");
        }

        var naBase = Conversoes.ParaBase(quantidade, fator);
        if (naBase > Conversoes.Maximo)
        {
            return new ConversaoDeQuantidade(null, MotivoDaQuantidade.AcimaDoLimite, $"A quantidade passa do limite de {Conversoes.Maximo.ToString("0", CultureInfo.InvariantCulture)} {baseDoInsumo}.");
        }

        return decimal.Round(naBase, Conversoes.Casas) == naBase
            ? new ConversaoDeQuantidade(naBase, MotivoDaQuantidade.Nenhum, null)
            : new ConversaoDeQuantidade(null, MotivoDaQuantidade.CasasDemais, $"A quantidade tem mais casas decimais do que o estoque guarda ({Conversoes.Casas}, em {baseDoInsumo}); nada é arredondado. Ajuste o valor ou use uma unidade menor.");
    }

    private static string Compativeis(string baseDoInsumo) => baseDoInsumo switch
    {
        "g" => "g ou kg",
        "ml" => "ml ou L",
        _ => "un",
    };
}

/// <summary>
/// Recipes of the products by spreadsheet (F4-0253). One row is one line of a product's recipe (product + ingredient + quantity + unit); the rows of a product make its WHOLE recipe, written through
/// <see cref="GestaoDeFichas.SalvarProdutosAsync"/> (one portion, no loss, the domain's own rules; one batch and one audit record for the whole import). What the sheet does to a product that already has a recipe is what editing it on the screen does: the
/// lines are replaced as a whole (<c>atualizar</c>); a recipe with the same lines changes nothing (<c>sem-mudanca</c>); a recipe that carries a sub-recipe, a preparation loss or a yield other than one
/// portion is refused (the sheet cannot carry them, so replacing would erase them); products absent from the sheet are never touched. Undo puts the previous lines back (or removes the recipe the import
/// created) and is refused when the recipe was edited since, or when a sale launched after the import froze it (the cost of that sale would no longer match its recipe).
/// </summary>
public sealed class ImportadorDeFichas(IFichaStore fichas, IInsumoStore insumos, ICardapioStore cardapio, GestaoDeFichas gestao, IPermissaoDoEstoque permissoes, IVendasDeFichas vendas) : IImportadorDeCadastro
{
    public const string FichaAlteradaDepois = "ficha-alterada-depois";

    public const string FichasOcupadas = "fichas-ocupadas";

    public const string FichaJaVendida = "ficha-ja-usada-em-venda";

    public string Tipo => "fichas-tecnicas";

    public string AcaoDeImportar => FichaAuditActions.Importar;

    public string AcaoDeDesfazer => FichaAuditActions.DesfazerImportacao;

    public bool AtestaODesfazer => true;

    public string TipoDeObjeto => "ficha-importacao";

    private sealed record LinhaLida(int Numero, Guid InsumoId, decimal Quantidade);

    private sealed record FichaLida(Guid Id, string Nome, int Linha, List<LinhaLida> Linhas);

    private sealed record Escrever(FichaLida Produto, Ficha? Existente);

    public async Task<EscritaPlanejada> PlanejarAsync(IRequestContext request, IReadOnlyList<LinhaDeCadastro> linhas, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (lidas, falhas) = PlanilhaDeCadastro.Ler(linhas, ModeloDaImportacaoDeFichas.Colunas, [ModeloDaImportacaoDeFichas.Produto, ModeloDaImportacaoDeFichas.Insumo, ModeloDaImportacaoDeFichas.Quantidade], ModeloDaImportacaoDeFichas.Apelidos);
        var erros = new List<ErroDeImportacao>(falhas);
        if (erros.Count == 0 && request.Organization.UnitId == Guid.Empty)
        {
            erros.Add(new ErroDeImportacao(1, string.Empty, "Escolha a unidade antes de importar."));
        }

        if (erros.Count == 0 && !await permissoes.PodeAsync(request, FichaPermissions.Editar, cancellationToken))
        {
            erros.Add(new ErroDeImportacao(1, string.Empty, "Importar fichas exige também a permissão de editar fichas."));
        }

        if (erros.Count > 0)
        {
            return Recusada(erros);
        }

        var (org, unit) = (request.Organization.OrganizationId, request.Organization.UnitId);
        var produtos = (await cardapio.ListarProdutosAsync(org, unit, true, cancellationToken)).ToLookup(p => PlanilhaDeCadastro.Chave(p.Nome));
        var todos = await insumos.ListarAsync(org, cancellationToken);
        var itens = todos.ToLookup(i => PlanilhaDeCadastro.Chave(i.Nome));
        var nomes = todos.ToDictionary(i => i.Id, i => (i.Nome, i.UnidadeBase));
        var existentes = (await fichas.ListarAsync(org, cancellationToken)).Where(f => f.Tipo == TiposDeFicha.Produto).ToDictionary(f => f.Id);

        var porProduto = new Dictionary<Guid, FichaLida>();
        foreach (var c in lidas)
        {
            var antes = erros.Count;
            var nomeDoProduto = c.Valor(ModeloDaImportacaoDeFichas.Produto);
            var nomeDoInsumo = c.Valor(ModeloDaImportacaoDeFichas.Insumo);
            var produto = Unico(produtos[PlanilhaDeCadastro.Chave(nomeDoProduto)].ToList(), p => p.Id, ModeloDaImportacaoDeFichas.Produto, "produto", nomeDoProduto, c, erros);
            var insumo = Unico(itens[PlanilhaDeCadastro.Chave(nomeDoInsumo)].ToList(), i => i.Id, ModeloDaImportacaoDeFichas.Insumo, "insumo", nomeDoInsumo, c, erros);
            if (insumo is { Ativo: false })
            {
                erros.Add(c.Erro(ModeloDaImportacaoDeFichas.Insumo, $"O insumo \"{insumo.Nome}\" está inativo."));
            }

            var unidade = ModeloDaImportacaoDeFichas.Unidades(c.Valor(ModeloDaImportacaoDeFichas.Unidade));
            if (unidade is null)
            {
                erros.Add(c.Erro(ModeloDaImportacaoDeFichas.Unidade, "Unidade desconhecida. Use un, g, kg, ml ou L (em branco vale a unidade do insumo)."));
            }

            decimal? naBase = null;
            var (quantidade, formato) = ModeloDaImportacaoDeFichas.Numero(c.Valor(ModeloDaImportacaoDeFichas.Quantidade));
            if (formato == MotivoDoNumero.Ambiguo)
            {
                erros.Add(c.Erro(ModeloDaImportacaoDeFichas.Quantidade, $"Quantidade ambígua: \"{c.Valor(ModeloDaImportacaoDeFichas.Quantidade)}\" pode ser decimal ou milhar. Use a vírgula para os decimais (por exemplo 1,500) ou escreva sem separador."));
            }
            else if (quantidade is not { } valor)
            {
                erros.Add(c.Erro(ModeloDaImportacaoDeFichas.Quantidade, "Quantidade inválida. Use um número maior que zero, por exemplo 0,2 ou 150."));
            }
            else if (insumo is not null && unidade is not null)
            {
                var conversao = ModeloDaImportacaoDeFichas.ParaBase(insumo.UnidadeBase, insumo.Nome, valor, unidade);
                naBase = conversao.Base;
                if (conversao.Mensagem is not null)
                {
                    erros.Add(c.Erro(conversao.Motivo == MotivoDaQuantidade.UnidadeIncompativel ? ModeloDaImportacaoDeFichas.Unidade : ModeloDaImportacaoDeFichas.Quantidade, conversao.Mensagem));
                }
            }

            if (erros.Count != antes || produto is null || insumo is null || naBase is null)
            {
                continue;
            }

            if (!porProduto.TryGetValue(produto.Id, out var atual))
            {
                atual = porProduto[produto.Id] = new FichaLida(produto.Id, produto.Nome, c.Linha, []);
            }

            if (atual.Linhas.FirstOrDefault(l => l.InsumoId == insumo.Id) is { } repetida)
            {
                erros.Add(c.Erro(ModeloDaImportacaoDeFichas.Insumo, $"O insumo \"{insumo.Nome}\" já aparece para este produto na linha {repetida.Numero}: some as quantidades numa linha só."));
                continue;
            }

            atual.Linhas.Add(new LinhaLida(c.Linha, insumo.Id, naBase.Value));
        }

        var plano = new List<ItemDaPreviaDeCadastro>();
        var gravar = new List<Escrever>();
        foreach (var produto in porProduto.Values.OrderBy(p => p.Linha))
        {
            if (produto.Linhas.Count > RegrasDeFicha.MaximoDeLinhas)
            {
                erros.Add(new ErroDeImportacao(produto.Linhas[RegrasDeFicha.MaximoDeLinhas].Numero, ModeloDaImportacaoDeFichas.Insumo, $"Uma ficha tem no máximo {RegrasDeFicha.MaximoDeLinhas} insumos."));
                continue;
            }

            if (produto.Linhas.FirstOrDefault(l => l.Quantidade > LivroDeEstoque.MaximoPorMovimento) is { } enorme)
            {
                erros.Add(new ErroDeImportacao(enorme.Numero, ModeloDaImportacaoDeFichas.Quantidade, "A quantidade não cabe numa movimentação de estoque."));
                continue;
            }

            var existente = existentes.GetValueOrDefault(produto.Id);
            if (existente is null)
            {
                plano.Add(new ItemDaPreviaDeCadastro(produto.Linha, $"{produto.Nome} (ficha nova, {produto.Linhas.Count} insumos)", AcoesDeCadastro.Criar));
                gravar.Add(new Escrever(produto, null));
            }
            else if (existente.Rendimento != 1 || existente.Itens.Any(i => i.InsumoId is null || i.PerdaPercentual != 0))
            {
                erros.Add(new ErroDeImportacao(produto.Linha, ModeloDaImportacaoDeFichas.Produto, $"A ficha atual de \"{produto.Nome}\" tem sub-receita, perda no preparo ou rendimento que a planilha não traz: substituí-la os apagaria. Edite essa ficha na tela."));
            }
            else if (Igual(existente, produto))
            {
                plano.Add(new ItemDaPreviaDeCadastro(produto.Linha, $"{produto.Nome} (ficha já igual)", AcoesDeCadastro.SemMudanca));
            }
            else
            {
                plano.Add(new ItemDaPreviaDeCadastro(produto.Linha, Aviso(produto, existente, nomes), AcoesDeCadastro.Atualizar));
                gravar.Add(new Escrever(produto, existente));
            }
        }

        return erros.Count > 0 ? Recusada(erros) : new EscritaPlanejada(new PlanoDeCadastro([], plano), ct => GravarAsync(request, gravar, ct));
    }

    public async Task<RespostaDoDesfazer> DesfazerAsync(IRequestContext request, JsonObject desfazer, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(desfazer);
        var org = request.Organization.OrganizationId;
        // The exclusive recipes lock from before the checks until the commit: a sale launching meanwhile waits (it reads the recipes in shared mode) and then sees the restored recipe.
        if (!await fichas.TravarAsync(org, cancellationToken))
        {
            return new RespostaDoDesfazer(ResultadoDoDesfazer.Bloqueado, Motivo: FichasOcupadas);
        }
        var feitas = (desfazer["fichas"] as JsonArray ?? []).Select(n => (Produto: Guid.Parse(n!["produtoId"]!.GetValue<string>()), Versao: n["versao"]!.GetValue<int>(), Antes: n["antes"] as JsonObject, Depois: n["depois"] as JsonObject)).ToList();
        var atuais = (await fichas.ListarAsync(org, cancellationToken)).ToDictionary(f => f.Id);
        foreach (var (produto, versao, antes, depois) in feitas)
        {
            // The version alone is not proof: removing a recipe deletes its row and a new one restarts at version 1, the very version the import made. The lines are compared as well.
            if (!atuais.TryGetValue(produto, out var atual) ? antes is not null : atual.Versao != versao || (depois is not null && !MesmasLinhas(atual, depois)))
            {
                return new RespostaDoDesfazer(ResultadoDoDesfazer.Bloqueado, Motivo: FichaAlteradaDepois);
            }
        }

        var escritas = feitas.Where(f => atuais.ContainsKey(f.Produto)).Select(f => new ReceitaDoProduto(f.Produto, atuais[f.Produto].Itens.Where(i => i.InsumoId is not null).ToDictionary(i => i.InsumoId!.Value, i => i.Quantidade))).ToList();
        if ((await vendas.ProdutosVendidosComAsync(org, escritas, cancellationToken)).Count > 0)
        {
            return new RespostaDoDesfazer(ResultadoDoDesfazer.Bloqueado, Motivo: FichaJaVendida);
        }

        var restauradas = feitas.Where(f => atuais.ContainsKey(f.Produto))
            .Select(f => new FichaDeProduto(f.Produto, atuais[f.Produto].Versao, f.Antes is null ? [] : Componentes(f.Antes)))
            .ToList();
        var revertidos = restauradas.Count;
        if (restauradas.Count > 0)
        {
            await SalvarAsync(request, restauradas, cancellationToken);
        }

        return new RespostaDoDesfazer(ResultadoDoDesfazer.Ok, revertidos);
    }

    private static EscritaPlanejada Recusada(List<ErroDeImportacao> erros) => new(new PlanoDeCadastro([.. erros.OrderBy(e => e.Linha)], []), null);

    private const int ItensNoAviso = 3;

    private const int TextoMaximoDoAviso = 240;

    /// <summary>The replacement as the owner should read it: what leaves and what changes quantity (base unit), a few names each, the rest counted.</summary>
    private static string Aviso(FichaLida produto, Ficha existente, Dictionary<Guid, (string Nome, string Base)> nomes)
    {
        string Nome(Guid id) => nomes.TryGetValue(id, out var n) ? n.Nome : "insumo";
        string Numero(decimal q) => q.ToString("0.###", CultureInfo.InvariantCulture).Replace('.', ',');
        var novos = produto.Linhas.ToDictionary(l => l.InsumoId, l => l.Quantidade);
        var saem = existente.Itens.Where(i => !novos.ContainsKey(i.InsumoId!.Value)).Select(i => Nome(i.InsumoId!.Value)).ToList();
        var mudam = existente.Itens.Where(i => novos.TryGetValue(i.InsumoId!.Value, out var q) && q != i.Quantidade)
            .Select(i => $"{Nome(i.InsumoId!.Value)} {Numero(i.Quantidade)} → {Numero(novos[i.InsumoId!.Value])} {nomes.GetValueOrDefault(i.InsumoId!.Value).Base}").ToList();
        static string Lista(List<string> itens) => string.Join(", ", itens.Take(ItensNoAviso)) + (itens.Count > ItensNoAviso ? $" e mais {itens.Count - ItensNoAviso}" : string.Empty);
        var texto = $"{produto.Nome} (substitui a ficha de {existente.Itens.Count} insumos por {produto.Linhas.Count}"
            + (saem.Count > 0 ? $"; saem: {Lista(saem)}" : string.Empty)
            + (mudam.Count > 0 ? $"; mudam: {Lista(mudam)}" : string.Empty)
            + ")";
        return texto.Length > TextoMaximoDoAviso ? texto[..(TextoMaximoDoAviso - 2)] + "…)" : texto;
    }

    private static bool Igual(Ficha existente, FichaLida produto) =>
        existente.Itens.Count == produto.Linhas.Count && produto.Linhas.All(l => existente.Itens.Any(i => i.InsumoId == l.InsumoId && i.Quantidade == l.Quantidade));

    /// <summary>The one match of a name, or the error of none or several.</summary>
    private static T? Unico<T>(List<T> achados, Func<T, Guid> id, string coluna, string rotulo, string nome, CelulasDaLinha c, List<ErroDeImportacao> erros)
        where T : class
    {
        if (nome.Length == 0)
        {
            erros.Add(c.Erro(coluna, $"Informe o {rotulo}."));
            return null;
        }

        if (achados.Count == 0)
        {
            erros.Add(c.Erro(coluna, $"{char.ToUpperInvariant(rotulo[0])}{rotulo[1..]} \"{(nome.Length > 60 ? nome[..60] : nome)}\" não encontrado."));
            return null;
        }

        if (achados.Select(id).Distinct().Count() > 1)
        {
            erros.Add(c.Erro(coluna, $"Mais de um {rotulo} se chama \"{(nome.Length > 60 ? nome[..60] : nome)}\": o nome precisa ser único para a planilha achar o certo."));
            return null;
        }

        return achados[0];
    }

    /// <summary>The recipe still has exactly the lines the import wrote (item and quantity, whatever the order).</summary>
    private static bool MesmasLinhas(Ficha atual, JsonObject depois)
    {
        var escritas = Componentes(depois).Select(c => (c.InsumoId, c.Quantidade)).Order().ToList();
        var vigentes = atual.Itens.Select(c => (c.InsumoId, c.Quantidade)).Order().ToList();
        return escritas.SequenceEqual(vigentes);
    }

    private static List<Componente> Componentes(JsonObject retrato) =>
        [.. (retrato["itens"] as JsonArray ?? []).Select(i => new Componente(Guid.Parse(i!["insumoId"]!.GetValue<string>()), null, i["quantidade"]!.GetValue<decimal>(), 0))];

    private static JsonObject Retrato(IEnumerable<Componente> itens) => new()
    {
        ["itens"] = new JsonArray([.. itens.Select(i => (JsonNode)new JsonObject { ["insumoId"] = i.InsumoId!.Value.ToString("D"), ["quantidade"] = i.Quantidade })]),
    };

    /// <summary>One batch through the recipe rules; anything but Ok aborts the unit of work (nothing was written).</summary>
    private async Task<RespostaDoLote> SalvarAsync(IRequestContext request, List<FichaDeProduto> produtos, CancellationToken ct)
    {
        var r = await gestao.SalvarProdutosAsync(request, produtos, ct);
        return r.Resultado switch
        {
            ResultadoDaFicha.Ok => r,
            ResultadoDaFicha.Ocupado => throw new CadastroOcupadoException(FichasOcupadas),
            _ => throw new CadastroDesatualizadoException($"The recipes were refused after the plan: {r.Resultado}."),
        };
    }

    /// <summary>
    /// Everything before this (reading the sheet, planning, validating) ran without the lock. From the lock to the commit the recipes are rechecked by version and written in a few statements. The
    /// stored import data keeps, per recipe, what it was before and what the import made it (item and quantity): that is what traces an imported recipe, since no per-recipe audit record is written.
    /// </summary>
    private async Task<JsonObject> GravarAsync(IRequestContext request, List<Escrever> escritas, CancellationToken ct)
    {
        if (!await fichas.TravarAsync(request.Organization.OrganizationId, ct))
        {
            throw new CadastroOcupadoException(FichasOcupadas);
        }

        var lote = escritas.Select(e => new FichaDeProduto(e.Produto.Id, e.Existente?.Versao ?? 0, [.. e.Produto.Linhas.Select(l => new Componente(l.InsumoId, null, l.Quantidade, 0))])).ToList();
        var r = await SalvarAsync(request, lote, ct);
        var feitas = new JsonArray();
        for (var i = 0; i < escritas.Count; i++)
        {
            feitas.Add(new JsonObject
            {
                ["produtoId"] = escritas[i].Produto.Id.ToString("D"),
                ["versao"] = r.Versoes![i],
                ["antes"] = escritas[i].Existente is { } antes ? Retrato(antes.Itens) : null,
                ["depois"] = Retrato(lote[i].Itens),
            });
        }

        return new JsonObject { ["fichas"] = feitas };
    }
}
