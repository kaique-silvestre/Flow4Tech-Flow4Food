using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Flow4Tech.Relatorios.Domain;

/// <summary>
/// The pure rules of the monthly accountant package (F4-0316): which month may be asked, the names of the files, the SHA-256 index and the README. The files are the CSVs of <see cref="CsvDeRelatorio"/> (UTF-8 with a
/// byte order mark, <c>;</c>, decimal comma), so a Brazilian spreadsheet opens accents and cents right.
/// </summary>
public static class RegrasDoPacoteDoContador
{
    public const string Leiame = "LEIAME.txt";

    public const string Indice = "INDICE.csv";

    public const string Vendas = "vendas-por-dia-e-metodo.csv";

    public const string Recebimentos = "recebimentos-e-repasses.csv";

    public const string ContasPagas = "contas-pagas.csv";

    public const string ContasAPagarAbertas = "contas-a-pagar-abertas.csv";

    public const string ContasAReceberAbertas = "contas-a-receber-abertas.csv";

    public const string Extratos = "extratos-das-contas.csv";

    public const string Dre = "dre.csv";

    public const string Cmv = "cmv.csv";

    public const string PastaDasNotas = "notas-de-compra/";

    /// <summary>How long a prepared package stays downloadable.</summary>
    public static readonly TimeSpan Validade = TimeSpan.FromDays(7);

    /// <summary>A month already started (the current one included, as a partial month) and not before 2020, given as its first day.</summary>
    public static bool MesValido(DateOnly mes, DateOnly hoje) => mes.Day == 1 && mes.Year >= 2020 && mes <= new DateOnly(hoje.Year, hoje.Month, 1);

    public static DateOnly UltimoDia(DateOnly mes) => mes.AddMonths(1).AddDays(-1);

    public static string Rotulo(DateOnly mes) => mes.ToString("yyyy-MM", CultureInfo.InvariantCulture);

    public static string NomeDoZip(DateOnly mes) => $"pacote-contador-{Rotulo(mes)}.zip";

    public static string NomeDaNota(long numero, string chaveDeAcesso) => $"{PastaDasNotas}{numero.ToString("D9", CultureInfo.InvariantCulture)}-{chaveDeAcesso}.xml";

    public static string Sha256(ReadOnlySpan<byte> conteudo) => Convert.ToHexStringLower(SHA256.HashData(conteudo));

    /// <summary>The index: one line per file with its size and SHA-256 (the index itself is not listed), in the order given.</summary>
    public static byte[] IndiceDosArquivos(IEnumerable<(string Nome, byte[] Conteudo)> arquivos)
    {
        ArgumentNullException.ThrowIfNull(arquivos);
        List<IReadOnlyList<string>> linhas = [["Arquivo", "Bytes", "SHA-256"]];
        linhas.AddRange(arquivos.Select(a => (IReadOnlyList<string>)[CsvDeRelatorio.Texto(a.Nome), CsvDeRelatorio.Numero(a.Conteudo.Length), Sha256(a.Conteudo)]));
        return new UTF8Encoding(false).GetBytes(CsvDeRelatorio.Documento(linhas));
    }

    public static byte[] Csv(IEnumerable<IReadOnlyList<string>> linhas) => new UTF8Encoding(false).GetBytes(CsvDeRelatorio.Documento(linhas));

    public static byte[] TextoDoLeiame(DateOnly mes, IReadOnlyList<string> unidades, string regimeDaReceita, string regimeDasDespesas, DateTimeOffset geradoEm, bool comCmv, int notas)
    {
        ArgumentNullException.ThrowIfNull(unidades);
        var texto = new StringBuilder("\uFEFF");
        _ = texto.Append("Pacote do contador - ").Append(Rotulo(mes)).Append("\r\n\r\n")
            .Append("Período: ").Append(mes.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).Append(" a ").Append(UltimoDia(mes).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).Append(" (dias operacionais de cada unidade).\r\n")
            .Append("Unidades: ").Append(string.Join(", ", unidades)).Append("\r\n")
            .Append("Gerado em (UTC): ").Append(geradoEm.UtcDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)).Append("\r\n\r\n")
            .Append("Formato: arquivos CSV em UTF-8 com marca de ordem de bytes, separador ponto e vírgula, valores em reais com vírgula decimal (12,05). Abrem direto no Excel brasileiro.\r\n")
            .Append("Regime do DRE: receita e CMV por ").Append(regimeDaReceita).Append("; despesas por ").Append(regimeDasDespesas).Append(".\r\n\r\n")
            .Append("Arquivos:\r\n")
            .Append("- ").Append(Vendas).Append(": vendas por dia operacional e método de pagamento (aplicado, estornado, gorjeta).\r\n")
            .Append("- ").Append(Recebimentos).Append(": repasses e recebimentos previstos no mês (valor bruto, taxa, líquido e o que já foi recebido).\r\n")
            .Append("- ").Append(ContasPagas).Append(": despesas pagas no mês (regime de caixa), rateadas entre as unidades.\r\n")
            .Append("- ").Append(ContasAPagarAbertas).Append(": contas a pagar ainda abertas, com vencimento até o fim do mês.\r\n")
            .Append("- ").Append(ContasAReceberAbertas).Append(": contas a receber ainda abertas, com previsão até o fim do mês.\r\n")
            .Append("- ").Append(Extratos).Append(": extrato de cada conta financeira no mês, com o saldo anterior.\r\n")
            .Append("- ").Append(Dre).Append(": resultado do mês (DRE gerencial) com o regime escrito.\r\n");
        if (comCmv)
        {
            _ = texto.Append("- ").Append(Cmv).Append(": custo da mercadoria vendida por produto.\r\n");
        }
        else
        {
            _ = texto.Append("- (sem ").Append(Cmv).Append(": quem pediu o pacote não pode ver custos.)\r\n");
        }

        _ = texto.Append("- ").Append(PastaDasNotas).Append(": XMLs originais das NF-e de compra importadas no mês (").Append(notas.ToString(CultureInfo.InvariantCulture)).Append(" arquivo(s); mês em UTC).\r\n")
            .Append("- ").Append(Indice).Append(": tamanho e SHA-256 de cada arquivo acima; confira para saber que nada mudou no caminho.\r\n\r\n")
            .Append("As contas abertas mostram a posição no momento da geração. Sem SPED nem OFX.\r\n");
        return new UTF8Encoding(false).GetBytes(texto.ToString());
    }
}
