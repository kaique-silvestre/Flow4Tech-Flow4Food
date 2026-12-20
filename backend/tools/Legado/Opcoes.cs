using System.Globalization;

namespace Flow4Tech.Legado;

/// <summary>How the days of the old system are cut and which limits the files respect. All of it is written into <c>resumo.json</c> so the reconciliation reads the same values.</summary>
internal sealed record Regras(
    string FusoDoBanco,
    string Fuso,
    TimeOnly Virada,
    DateOnly Hoje,
    int MaximoDeLinhas,
    int MaximoDeBytes)
{
    public const int LinhasDoProduto = 2000;

    public const int BytesDoProduto = 1_000_000;

    public TimeZoneInfo ZonaDoBanco => TimeZoneInfo.FindSystemTimeZoneById(FusoDoBanco);

    public TimeZoneInfo ZonaLocal => TimeZoneInfo.FindSystemTimeZoneById(Fuso);

    /// <summary>The OPERATING day of the unit that an instant stored (naive) in the old database belongs to. Same rule as the product: local wall clock minus the rollover time.</summary>
    public DateOnly DiaOperacional(DateTime guardado) =>
        DiaOperacionalDeUtc(TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(guardado, DateTimeKind.Unspecified), ZonaDoBanco));

    public DateOnly DiaOperacionalDeUtc(DateTime utc) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utc, ZonaLocal) - Virada.ToTimeSpan());

    public static Regras Ler(IReadOnlyDictionary<string, string> opcoes, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(opcoes);
        var fuso = opcoes.GetValueOrDefault("fuso", "America/Sao_Paulo");
        var virada = TimeOnly.ParseExact(opcoes.GetValueOrDefault("virada", "05:00"), "HH:mm", CultureInfo.InvariantCulture);
        var regras = new Regras(
            opcoes.GetValueOrDefault("fuso-do-banco", "UTC"),
            fuso,
            virada,
            DateOnly.MinValue,
            Inteiro(opcoes, "max-linhas", LinhasDoProduto),
            Inteiro(opcoes, "max-bytes", BytesDoProduto));
        _ = regras.ZonaDoBanco;
        _ = regras.ZonaLocal;
        var hoje = opcoes.TryGetValue("hoje", out var texto)
            ? DateOnly.ParseExact(texto, "yyyy-MM-dd", CultureInfo.InvariantCulture)
            : regras.DiaOperacionalDeUtc(agora.UtcDateTime);
        return regras with { Hoje = hoje };
    }

    private static int Inteiro(IReadOnlyDictionary<string, string> opcoes, string nome, int padrao) =>
        opcoes.TryGetValue(nome, out var texto) ? int.Parse(texto, CultureInfo.InvariantCulture) : padrao;
}
