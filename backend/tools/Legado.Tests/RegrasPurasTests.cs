namespace Flow4Tech.Legado.Tests;

/// <summary>The pure rules: no database, no files.</summary>
public sealed class RegrasPurasTests
{
    [Theory]
    [InlineData("12.50", 1250)]
    [InlineData("0.01", 1)]
    [InlineData("1000000.00", 100000000)]
    [InlineData("-3.00", -300)]
    public void Cents_are_exact(string reais, long esperado) =>
        Assert.Equal(esperado, Texto.Centavos(decimal.Parse(reais, System.Globalization.CultureInfo.InvariantCulture)));

    [Theory]
    [InlineData("0.001")]
    [InlineData("3.6663")]
    [InlineData("10.005")]
    public void An_amount_that_is_not_whole_cents_is_never_rounded(string reais) =>
        Assert.Null(Texto.Centavos(decimal.Parse(reais, System.Globalization.CultureInfo.InvariantCulture)));

    [Theory]
    [InlineData("0.005", 1)]
    [InlineData("0.004", 0)]
    [InlineData("3.6663", 367)]
    [InlineData("2.5", 250)]
    [InlineData("-0.005", -1)]
    [InlineData("1.115", 112)]
    public void A_balance_value_rounds_to_the_cent_half_away_from_zero(string reais, long esperado) =>
        Assert.Equal(esperado, Texto.CentavosArredondados(decimal.Parse(reais, System.Globalization.CultureInfo.InvariantCulture)));

    [Theory]
    [InlineData(0, "0,00")]
    [InlineData(5, "0,05")]
    [InlineData(2590, "25,90")]
    [InlineData(-300, "-3,00")]
    public void Money_is_written_with_a_comma(long centavos, string esperado) => Assert.Equal(esperado, Texto.Reais(centavos));

    [Theory]
    [InlineData("UNIDADE", "un", 1)]
    [InlineData("GRAMA", "g", 1)]
    [InlineData("QUILOGRAMA", "g", 1000)]
    [InlineData("LITRO", "ml", 1000)]
    [InlineData("mililitro", "ml", 1)]
    public void Old_units_become_a_base_unit_the_new_system_has(string antiga, string novaBase, int fator)
    {
        var unidade = Texto.Unidade(antiga);
        Assert.NotNull(unidade);
        Assert.Equal(novaBase, unidade.Value.Base);
        Assert.Equal(fator, unidade.Value.Fator);
    }

    [Theory]
    [InlineData("CAIXA")]
    [InlineData("")]
    [InlineData(null)]
    public void A_unit_the_new_system_lacks_is_not_guessed(string? antiga) => Assert.Null(Texto.Unidade(antiga));

    [Fact]
    public void Keys_ignore_case_accents_and_extra_spaces() => Assert.Equal(Texto.Chave("Café  da Manhã"), Texto.Chave(" CAFE DA manha "));

    [Theory]
    [InlineData("11222333000181", true)]
    [InlineData("11.222.333/0001-81", true)]
    [InlineData("12345678000100", false)]
    [InlineData("11111111111111", false)]
    [InlineData("123", false)]
    public void A_company_document_needs_its_check_digits(string entrada, bool valido) => Assert.Equal(valido, Texto.Cnpj(entrada) is not null);

    [Theory]
    [InlineData("=SOMA(A1)")]
    [InlineData("+ Bacon")]
    [InlineData("@fulano")]
    public void A_text_that_looks_like_a_formula_gets_an_apostrophe_and_gets_it_back(string texto)
    {
        var segura = Texto.Segura(texto);
        Assert.StartsWith("'", segura, StringComparison.Ordinal);
        Assert.Equal(texto, Texto.Desfazer(segura));
    }

    [Fact]
    public void A_negative_number_is_not_a_formula() => Assert.Equal("-300", Texto.Segura("-300"));

    [Theory]
    [InlineData("=1+1")]
    [InlineData("nome\u0007")]
    public void A_name_with_a_formula_or_a_control_character_is_refused(string nome)
    {
        Assert.Null(Texto.Nome(nome, 2, 80, out var motivo));
        Assert.NotEmpty(motivo);
    }

    [Theory]
    [InlineData("2025-11-12 02:30:00", "2025-11-11")] // 23:30 in Sao Paulo: still the previous operating day
    [InlineData("2025-11-12 06:00:00", "2025-11-11")] // 03:00 local, before the 05:00 rollover
    [InlineData("2025-11-12 08:00:00", "2025-11-12")] // 05:00 local: the new day starts exactly here
    [InlineData("2025-11-12 07:59:59", "2025-11-11")]
    public void The_operating_day_follows_the_unit_zone_and_rollover(string guardado, string dia)
    {
        var regras = Regras.Ler(new Dictionary<string, string>(), new DateTimeOffset(2026, 12, 18, 12, 0, 0, TimeSpan.Zero));
        Assert.Equal(DateOnly.Parse(dia, System.Globalization.CultureInfo.InvariantCulture), regras.DiaOperacional(DateTime.Parse(guardado, System.Globalization.CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void A_file_is_split_by_rows_and_a_block_never_goes_in_two_files()
    {
        var bloco = (string dia, int n) => (IReadOnlyList<string[]>)Enumerable.Range(0, n).Select(i => new[] { dia, i.ToString(System.Globalization.CultureInfo.InvariantCulture) }).ToList();
        var arquivos = Csv.Dividir(["a", "b"], [bloco("d1", 3), bloco("d2", 3), bloco("d3", 2), bloco("d4", 9)], 6, 1_000_000, out var semLugar);
        Assert.Equal(2, arquivos.Count);
        Assert.Equal([3], semLugar);
        Assert.Equal(7, Csv.Ler(arquivos[0]).Count); // header + d1 + d2
        Assert.All(arquivos, a => Assert.StartsWith("a;b\r\n", a, StringComparison.Ordinal));
    }

    [Fact]
    public void A_file_is_split_by_bytes_too()
    {
        var linha = new[] { new[] { new string('x', 400), "1" } };
        var blocos = Enumerable.Range(0, 5).Select(_ => (IReadOnlyList<string[]>)linha).ToList();
        var arquivos = Csv.Dividir(["a", "b"], blocos, 2000, 1000, out _);
        Assert.True(arquivos.Count > 1);
        Assert.All(arquivos, a => Assert.True(System.Text.Encoding.UTF8.GetByteCount(a) <= 1000));
    }

    [Fact]
    public void A_cell_with_the_separator_or_quotes_survives_a_round_trip()
    {
        var linha = Csv.Linha(["Pizza; Calabresa \"G\"", "x"]);
        Assert.Equal(["Pizza; Calabresa \"G\"", "x"], Csv.Ler(linha)[0]);
    }
}
