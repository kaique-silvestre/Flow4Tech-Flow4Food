namespace Flow4Tech.Carga;

/// <summary>One house of the volume set. <see cref="ComandasPorDia"/> is the busiest day of the year; the other days are a share of it (<see cref="CurvaDeVolume"/>).</summary>
internal sealed record OrganizacaoDeVolume(int Indice, string Nome, int ComandasPorDia, int Garcons, int Caixas, int Mesas, int Produtos, int Insumos);

/// <summary>
/// What to generate: the seed, the last operating day of the history, how many days, and the houses. The data is a pure function of this record (and of nothing else: not the clock, not the machine).
/// <c>Completo</c> is T4/S2 of the test plan (three organizations, 12 months, up to 1,500 comandas a day in the largest); <c>Pequeno</c> is the same shape for smoke runs.
/// </summary>
internal sealed record PerfilDeVolume(string Nome, int Semente, DateOnly UltimoDia, int Dias, IReadOnlyList<OrganizacaoDeVolume> Organizacoes)
{
    /// <summary>Raised when the data changes shape for the same seed: the report records it, so two measurements are only compared when it matches.</summary>
    public const int VersaoDoGerador = 1;

    public static PerfilDeVolume Completo(DateOnly ultimoDia, int semente = 20260101) => new(
        "completo",
        semente,
        ultimoDia,
        365,
        [
            new OrganizacaoDeVolume(0, "Casa Grande (carga)", 1500, 50, 8, 120, 80, 400),
            new OrganizacaoDeVolume(1, "Casa Media (carga)", 400, 14, 3, 40, 50, 200),
            new OrganizacaoDeVolume(2, "Casa Pequena (carga)", 120, 6, 2, 20, 30, 100),
        ]);

    public static PerfilDeVolume Pequeno(DateOnly ultimoDia, int semente = 20260101) => new(
        "pequeno",
        semente,
        ultimoDia,
        21,
        [
            new OrganizacaoDeVolume(0, "Casa Grande (carga)", 80, 8, 2, 20, 24, 60),
            new OrganizacaoDeVolume(1, "Casa Media (carga)", 30, 4, 1, 12, 16, 40),
            new OrganizacaoDeVolume(2, "Casa Pequena (carga)", 10, 3, 1, 8, 12, 30),
        ]);

    public static PerfilDeVolume Por(string nome, DateOnly ultimoDia, int? semente = null) => nome switch
    {
        "completo" => semente is { } s ? Completo(ultimoDia, s) : Completo(ultimoDia),
        "pequeno" => semente is { } s2 ? Pequeno(ultimoDia, s2) : Pequeno(ultimoDia),
        _ => throw new ArgumentException($"Unknown volume profile '{nome}' (use 'pequeno' or 'completo').", nameof(nome)),
    };

    public DateOnly PrimeiroDia => UltimoDia.AddDays(-(Dias - 1));
}
