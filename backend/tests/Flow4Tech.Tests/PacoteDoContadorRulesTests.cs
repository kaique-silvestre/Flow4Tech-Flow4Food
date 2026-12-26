using System.Security.Cryptography;
using System.Text;
using Flow4Tech.Relatorios.Domain;

namespace Flow4Tech.Tests;

/// <summary>F4-0316: the pure rules of the accountant package.</summary>
public sealed class PacoteDoContadorRulesTests
{
    [Theory]
    [InlineData("2026-12-01", "2026-12-26", true)]
    [InlineData("2026-11-01", "2026-12-26", true)]
    [InlineData("2027-01-01", "2026-12-26", false)]
    [InlineData("2026-12-02", "2026-12-26", false)]
    [InlineData("2019-12-01", "2026-12-26", false)]
    public void Only_the_first_day_of_a_month_already_started_is_valid(string mes, string hoje, bool esperado) =>
        Assert.Equal(esperado, RegrasDoPacoteDoContador.MesValido(DateOnly.Parse(mes, System.Globalization.CultureInfo.InvariantCulture), DateOnly.Parse(hoje, System.Globalization.CultureInfo.InvariantCulture)));

    [Fact]
    public void The_index_lists_every_file_with_its_size_and_SHA256_in_Brazilian_CSV()
    {
        var conteudo = Encoding.UTF8.GetBytes("Descrição;12,05\r\n");
        var texto = Encoding.UTF8.GetString(RegrasDoPacoteDoContador.IndiceDosArquivos([("a.csv", conteudo)]));
        Assert.Equal($"\uFEFFArquivo;Bytes;SHA-256\r\na.csv;{conteudo.Length};{Convert.ToHexStringLower(SHA256.HashData(conteudo))}\r\n", texto);
    }

    [Fact]
    public void The_README_has_accents_the_regimes_and_the_BOM()
    {
        var bytes = RegrasDoPacoteDoContador.TextoDoLeiame(new DateOnly(2026, 11, 1), ["Centro"], "competencia", "caixa", DateTimeOffset.UnixEpoch, comCmv: false, notas: 2);
        Assert.Equal([0xEF, 0xBB, 0xBF], bytes[..3]);
        var texto = Encoding.UTF8.GetString(bytes);
        Assert.Contains("Período: 2026-11-01 a 2026-11-30", texto, StringComparison.Ordinal);
        Assert.Contains("despesas por caixa", texto, StringComparison.Ordinal);
        Assert.Contains("sem cmv.csv", texto, StringComparison.Ordinal);
    }

    [Fact]
    public void A_note_file_is_named_by_its_number_and_key() =>
        Assert.Equal("notas-de-compra/000048213-3524.xml", RegrasDoPacoteDoContador.NomeDaNota(48213, "3524"));
}
