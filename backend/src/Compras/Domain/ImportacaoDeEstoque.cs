using System.Globalization;
using System.Text;

namespace Flow4Tech.Compras.Domain;

/// <summary>One row of the sheet as text: its number in the file (what the owner sees) and its cells, left to right.</summary>
public sealed record LinhaDeTexto(int Numero, IReadOnlyList<string> Celulas);

/// <summary>A problem found in a row: the line, the template column it is about ("" when it is about the whole sheet) and a message the owner can act on.</summary>
public sealed record ErroDaPlanilha(int Linha, string Coluna, string Mensagem);

public sealed record InsumoDaPlanilha(int Linha, string Nome, string Categoria, string Unidade, string? CodigoDeBarras);

public sealed record FornecedorDaPlanilha(int Linha, string Nome, string? Cnpj, string? Contato, string? Telefone, string? Email);

/// <summary><paramref name="Quantidade"/> is in <paramref name="Medida"/> (blank = the base unit of the item). <paramref name="ValorTotalCentavos"/> is what the whole quantity cost; null = average cost.</summary>
public sealed record SaldoDaPlanilha(int Linha, string Nome, decimal Quantidade, string? Medida, long? ValorTotalCentavos);

/// <summary>The sheet read row by row: either errors or what each row asks for. Nothing here knows the stored stock.</summary>
public sealed record LeituraDaImportacaoDeEstoque(
    IReadOnlyList<ErroDaPlanilha> Erros,
    IReadOnlyList<InsumoDaPlanilha> Insumos,
    IReadOnlyList<FornecedorDaPlanilha> Fornecedores,
    IReadOnlyList<SaldoDaPlanilha> Saldos);

/// <summary>The sheet template: one header row and one row per supply, supplier or opening balance, told apart by the <c>tipo</c> column.</summary>
public static class ModeloDaImportacaoDeEstoque
{
    public const string Tipo = "tipo";

    public const string Nome = "nome";

    public const string Categoria = "categoria";

    public const string Unidade = "unidade";

    public const string CodigoDeBarras = "codigo_de_barras";

    public const string Cnpj = "cnpj";

    public const string Contato = "contato";

    public const string Telefone = "telefone";

    public const string Email = "email";

    public const string Quantidade = "quantidade";

    public const string Medida = "medida";

    public const string ValorTotal = "valor_total";

    public const int LinhasMaximas = 2000;

    public const int BytesMaximos = 1_048_576;

    public static IReadOnlyList<string> Colunas { get; } = [Tipo, Nome, Categoria, Unidade, CodigoDeBarras, Cnpj, Contato, Telefone, Email, Quantidade, Medida, ValorTotal];

    public static IReadOnlyList<string> Tipos { get; } = ["insumo", "fornecedor", "saldo"];

    /// <summary>A small valid sheet (CSV with ";", Brazilian style) to download as a starting point.</summary>
    public const string ExemploCsv =
        "tipo;nome;categoria;unidade;codigo_de_barras;cnpj;contato;telefone;email;quantidade;medida;valor_total\r\n"
        + "insumo;Farinha de trigo;Mercearia;g;;;;;;;;\r\n"
        + "insumo;Limão;Hortifruti;un;;;;;;;;\r\n"
        + "fornecedor;Hortifruti Boa Safra;;;;11.222.333/0001-81;Rui;(11) 99999-0000;rui@boasafra.com;;;\r\n"
        + "saldo;Farinha de trigo;;;;;;;;10;kg;85,00\r\n"
        + "saldo;Limão;;;;;;;;40;;32,00\r\n";
}

/// <summary>
/// Pure rules of the stock import. Every row is checked, every problem is reported with its line and column, and nothing is asked of the stock unless the whole sheet is valid. Names are compared ignoring
/// case and accents. Money is integer cents and quantities have at most three decimals (never a float); a "1.500" is refused because it may mean one and a half or one thousand five hundred.
/// </summary>
public static class RegrasDaImportacaoDeEstoque
{
    private const long MaximoDeCentavos = 1_000_000_000;

    private static readonly string[] Unidades = ["un", "g", "ml"];

    /// <summary>The comparison key of a name or title: no accents, upper case, single spaces.</summary>
    public static string Chave(string? texto)
    {
        var decomposto = (texto ?? string.Empty).Normalize(NormalizationForm.FormD);
        var limpo = new StringBuilder(decomposto.Length);
        foreach (var c in decomposto.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark))
        {
            limpo.Append(c);
        }

        return string.Join(' ', limpo.ToString().ToUpperInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>"12,90", "12.9" or "R$ 10" as integer cents; null when it is not money with at most two decimals or is above the ceiling.</summary>
    public static long? Reais(string? texto)
    {
        var t = texto?.Trim() ?? string.Empty;
        if (t.StartsWith("R$", StringComparison.OrdinalIgnoreCase))
        {
            t = t[2..].Trim();
        }

        if (!Partes(t, out var inteiro, out var fracao) || inteiro.Length > 12 || fracao.Length > 2)
        {
            return null;
        }

        var centavos = (long.Parse(inteiro, CultureInfo.InvariantCulture) * 100) + (fracao.Length == 0 ? 0 : long.Parse(fracao.PadRight(2, '0'), CultureInfo.InvariantCulture));
        return centavos <= MaximoDeCentavos ? centavos : null;
    }

    /// <summary>Greater than zero, up to a million, at most three decimals; null otherwise (including a dot with three digits after it).</summary>
    public static decimal? Quantidade(string? texto)
    {
        var t = texto?.Trim() ?? string.Empty;
        if (!Partes(t, out var inteiro, out var fracao) || inteiro.Length > 7 || fracao.Length > 3 || (t.Contains('.', StringComparison.Ordinal) && fracao.Length == 3))
        {
            return null;
        }

        var valor = decimal.Parse(inteiro + (fracao.Length == 0 ? string.Empty : "." + fracao), NumberStyles.Number, CultureInfo.InvariantCulture);
        return valor is > 0 and <= 1_000_000m ? valor : null;
    }

    /// <summary>Digits, optionally one "," or "." and digits. Anything else (a sign, a thousand separator, letters) is no number.</summary>
    private static bool Partes(string t, out string inteiro, out string fracao)
    {
        var separador = t.IndexOfAny([',', '.']);
        inteiro = separador < 0 ? t : t[..separador];
        fracao = separador < 0 ? string.Empty : t[(separador + 1)..];
        return inteiro.Length > 0 && (separador < 0 || fracao.Length > 0) && (inteiro + fracao).All(char.IsAsciiDigit);
    }

    public static LeituraDaImportacaoDeEstoque Ler(IReadOnlyList<LinhaDeTexto> linhas)
    {
        ArgumentNullException.ThrowIfNull(linhas);
        var dados = linhas.Where(l => l.Celulas.Any(c => !string.IsNullOrWhiteSpace(c))).ToList();
        if (dados.Count == 0)
        {
            return Falha(new ErroDaPlanilha(1, string.Empty, "A planilha está vazia."));
        }

        if (dados.Count - 1 > ModeloDaImportacaoDeEstoque.LinhasMaximas)
        {
            return Falha(new ErroDaPlanilha(1, string.Empty, $"A planilha passa do limite de {ModeloDaImportacaoDeEstoque.LinhasMaximas} linhas de dados."));
        }

        var erros = new List<ErroDaPlanilha>();
        var colunas = Cabecalho(dados[0], erros);
        if (erros.Count > 0)
        {
            return Falha([.. erros]);
        }

        var insumos = new List<InsumoDaPlanilha>();
        var fornecedores = new List<FornecedorDaPlanilha>();
        var saldos = new List<SaldoDaPlanilha>();
        foreach (var linha in dados.Skip(1))
        {
            Linha(new Celulas(linha, colunas), erros, insumos, fornecedores, saldos);
        }

        Repetidos(insumos.Select(i => (i.Linha, i.Nome)), erros);
        Repetidos(fornecedores.Select(f => (f.Linha, f.Nome)), erros);
        Repetidos(saldos.Select(s => (s.Linha, s.Nome)), erros);
        return erros.Count > 0 ? Falha([.. erros.OrderBy(e => e.Linha)]) : new LeituraDaImportacaoDeEstoque([], insumos, fornecedores, saldos);
    }

    private static LeituraDaImportacaoDeEstoque Falha(params ErroDaPlanilha[] erros) => new(erros, [], [], []);

    private static Dictionary<string, int> Cabecalho(LinhaDeTexto cabecalho, List<ErroDaPlanilha> erros)
    {
        var colunas = new Dictionary<string, int>();
        for (var i = 0; i < cabecalho.Celulas.Count; i++)
        {
            var texto = cabecalho.Celulas[i].Trim();
            if (texto.Length == 0)
            {
                continue;
            }

            var nome = ModeloDaImportacaoDeEstoque.Colunas.FirstOrDefault(c => Chave(c) == Chave(texto));
            if (nome is null)
            {
                erros.Add(new ErroDaPlanilha(cabecalho.Numero, texto, $"Coluna desconhecida. As colunas do modelo são: {string.Join(", ", ModeloDaImportacaoDeEstoque.Colunas)}."));
            }
            else if (!colunas.TryAdd(nome, i))
            {
                erros.Add(new ErroDaPlanilha(cabecalho.Numero, nome, "Coluna repetida."));
            }
        }

        foreach (var obrigatoria in new[] { ModeloDaImportacaoDeEstoque.Tipo, ModeloDaImportacaoDeEstoque.Nome }.Where(c => !colunas.ContainsKey(c)))
        {
            erros.Add(new ErroDaPlanilha(cabecalho.Numero, obrigatoria, "A coluna obrigatória não está na planilha."));
        }

        return colunas;
    }

    private static void Repetidos(IEnumerable<(int Linha, string Nome)> itens, List<ErroDaPlanilha> erros)
    {
        var vistos = new Dictionary<string, int>();
        foreach (var (linha, nome) in itens)
        {
            if (!vistos.TryAdd(Chave(nome), linha))
            {
                erros.Add(new ErroDaPlanilha(linha, ModeloDaImportacaoDeEstoque.Nome, $"O nome já aparece na linha {vistos[Chave(nome)]} desta planilha."));
            }
        }
    }

    private static void Linha(Celulas c, List<ErroDaPlanilha> erros, List<InsumoDaPlanilha> insumos, List<FornecedorDaPlanilha> fornecedores, List<SaldoDaPlanilha> saldos)
    {
        var antes = erros.Count;
        switch (Chave(c.Valor(ModeloDaImportacaoDeEstoque.Tipo)))
        {
            case "INSUMO":
                var nome = Nome(c, erros);
                var categoria = c.Valor(ModeloDaImportacaoDeEstoque.Categoria);
                if (categoria.Length is 0 or > 60)
                {
                    c.Erro(erros, ModeloDaImportacaoDeEstoque.Categoria, "Informe a categoria (até 60 letras).");
                }

                var unidade = Unidades.FirstOrDefault(u => string.Equals(u, c.Valor(ModeloDaImportacaoDeEstoque.Unidade), StringComparison.OrdinalIgnoreCase));
                if (unidade is null)
                {
                    c.Erro(erros, ModeloDaImportacaoDeEstoque.Unidade, "Use a unidade base: un, g ou ml.");
                }

                var barras = c.Valor(ModeloDaImportacaoDeEstoque.CodigoDeBarras);
                if (barras.Length > 0 && !(barras.Length is >= 8 and <= 14 && barras.All(char.IsAsciiDigit)))
                {
                    c.Erro(erros, ModeloDaImportacaoDeEstoque.CodigoDeBarras, "O código de barras tem de 8 a 14 números.");
                }

                if (erros.Count == antes)
                {
                    insumos.Add(new InsumoDaPlanilha(c.Linha, nome!, categoria, unidade!, barras.Length == 0 ? null : barras));
                }

                break;
            case "FORNECEDOR":
                var nomeDoFornecedor = RegrasDeFornecedor.Nome(c.Valor(ModeloDaImportacaoDeEstoque.Nome));
                if (nomeDoFornecedor is null)
                {
                    c.Erro(erros, ModeloDaImportacaoDeEstoque.Nome, "O nome precisa ter de 2 a 80 letras.");
                }

                if (!RegrasDeFornecedor.Cnpj(c.Valor(ModeloDaImportacaoDeEstoque.Cnpj), out var cnpj))
                {
                    c.Erro(erros, ModeloDaImportacaoDeEstoque.Cnpj, "CNPJ inválido.");
                }

                var contato = Opcional(c, ModeloDaImportacaoDeEstoque.Contato, 80, erros);
                var telefone = Opcional(c, ModeloDaImportacaoDeEstoque.Telefone, 30, erros);
                var email = Opcional(c, ModeloDaImportacaoDeEstoque.Email, 120, erros);
                if (erros.Count == antes)
                {
                    fornecedores.Add(new FornecedorDaPlanilha(c.Linha, nomeDoFornecedor!, cnpj, contato, telefone, email));
                }

                break;
            case "SALDO":
                var insumo = Nome(c, erros);
                var quantidade = Quantidade(c.Valor(ModeloDaImportacaoDeEstoque.Quantidade));
                if (quantidade is null)
                {
                    c.Erro(erros, ModeloDaImportacaoDeEstoque.Quantidade, "Quantidade inválida. Use número maior que zero com até 3 casas, com vírgula, por exemplo 2,5.");
                }

                var medida = Opcional(c, ModeloDaImportacaoDeEstoque.Medida, 40, erros);
                long? valor = null;
                var textoDoValor = c.Valor(ModeloDaImportacaoDeEstoque.ValorTotal);
                if (textoDoValor.Length > 0)
                {
                    valor = Reais(textoDoValor);
                    if (valor is null)
                    {
                        c.Erro(erros, ModeloDaImportacaoDeEstoque.ValorTotal, "Valor inválido. Use reais com até duas casas, por exemplo 85,90.");
                    }
                }

                if (erros.Count == antes)
                {
                    saldos.Add(new SaldoDaPlanilha(c.Linha, insumo!, quantidade!.Value, medida, valor));
                }

                break;
            default:
                c.Erro(erros, ModeloDaImportacaoDeEstoque.Tipo, $"Tipo desconhecido. Use {string.Join(", ", ModeloDaImportacaoDeEstoque.Tipos)}.");
                break;
        }
    }

    private static string? Nome(Celulas c, List<ErroDaPlanilha> erros)
    {
        var nome = c.Valor(ModeloDaImportacaoDeEstoque.Nome);
        if (nome.Length is >= 2 and <= 80)
        {
            return nome;
        }

        c.Erro(erros, ModeloDaImportacaoDeEstoque.Nome, "O nome precisa ter de 2 a 80 letras.");
        return null;
    }

    private static string? Opcional(Celulas c, string coluna, int maximo, List<ErroDaPlanilha> erros)
    {
        if (RegrasDeFornecedor.Opcional(c.Valor(coluna), maximo, out var texto))
        {
            return texto;
        }

        c.Erro(erros, coluna, $"No máximo {maximo} letras.");
        return null;
    }

    private sealed class Celulas(LinhaDeTexto linha, Dictionary<string, int> colunas)
    {
        public int Linha => linha.Numero;

        public string Valor(string coluna) => colunas.TryGetValue(coluna, out var i) && i < linha.Celulas.Count ? linha.Celulas[i].Trim() : string.Empty;

        public void Erro(List<ErroDaPlanilha> erros, string coluna, string mensagem) => erros.Add(new ErroDaPlanilha(linha.Numero, coluna, mensagem));
    }
}
