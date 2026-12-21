namespace Flow4Tech.Kernel.Plataforma;

/// <summary>What the subscription of an organization lets its people do, decided by the server on every request (F4-0286).</summary>
public enum NivelDeAcesso
{
    /// <summary>Everything the person's permissions allow.</summary>
    Total,

    /// <summary>Only reading and exporting (GET): any write is refused with its own code.</summary>
    Leitura,

    /// <summary>Nothing but the informative screen of the state.</summary>
    Nenhum,
}

public static class NiveisDeAcesso
{
    /// <summary>The word the screens read: <c>total</c>, <c>leitura</c> or <c>nenhum</c>.</summary>
    public static string Palavra(this NivelDeAcesso nivel) => nivel switch
    {
        NivelDeAcesso.Total => "total",
        NivelDeAcesso.Leitura => "leitura",
        _ => "nenhum",
    };
}

/// <summary>The five states of the subscription (decision 2 of the spec). The strings are stored and sent to the screens: never rename one.</summary>
public static class EstadosDaAssinatura
{
    public const string EmTeste = "em_teste";
    public const string Ativa = "ativa";
    public const string Suspensa = "suspensa";
    public const string Bloqueada = "bloqueada";
    public const string Encerrada = "encerrada";

    public static IReadOnlyList<string> Todos { get; } = [EmTeste, Ativa, Suspensa, Bloqueada, Encerrada];
}

/// <summary>How much a suspended organization may still do (chosen on each suspension).</summary>
public static class ModosDaSuspensao
{
    public const string Leitura = "leitura";
    public const string Nenhum = "nenhum";
}

/// <summary>
/// The subscription of ONE organization as stored on its own row: the state, how it got there, and the dates the access and the routines are calculated from. Pure data and pure derivation
/// (the same few lines serve the session of the app and the screens of the platform, which must never disagree about what a state allows). The rules that CHANGE the state live in the Plataforma module.
/// </summary>
/// <param name="Estado">One of <see cref="EstadosDaAssinatura"/>.</param>
/// <param name="Modo">Only for <see cref="EstadosDaAssinatura.Suspensa"/>: <see cref="ModosDaSuspensao"/>.</param>
/// <param name="Desde">When the organization entered the state.</param>
/// <param name="Motivo">The reason given when it entered the state (shown to the owner).</param>
/// <param name="TesteFim">The end of the trial (state <c>em_teste</c>).</param>
/// <param name="PeriodoPagoAte">Paid until; null = no due date (the houses that existed before billing).</param>
/// <param name="ToleranciaDias">Days of tolerance after the paid period ends.</param>
/// <param name="ExcecaoAte">A manual exception: kept released up to this instant despite the due date.</param>
/// <param name="LeituraAte">Only for <see cref="EstadosDaAssinatura.Encerrada"/>: reading and export until this instant, none after (null = none).</param>
public sealed record AssinaturaDaOrganizacao(
    string Estado,
    string? Modo,
    DateTimeOffset? Desde,
    string? Motivo,
    DateTimeOffset? TesteFim,
    DateTimeOffset? PeriodoPagoAte,
    int ToleranciaDias,
    DateTimeOffset? ExcecaoAte,
    DateTimeOffset? LeituraAte)
{
    /// <summary>A house with no history: active, no due date. What every organization was before the subscription existed.</summary>
    public static AssinaturaDaOrganizacao Padrao { get; } = new(EstadosDaAssinatura.Ativa, null, null, null, null, null, 5, null, null);

    public NivelDeAcesso Acesso(DateTimeOffset agora) => Estado switch
    {
        EstadosDaAssinatura.EmTeste or EstadosDaAssinatura.Ativa => NivelDeAcesso.Total,
        EstadosDaAssinatura.Suspensa => Modo == ModosDaSuspensao.Leitura ? NivelDeAcesso.Leitura : NivelDeAcesso.Nenhum,
        EstadosDaAssinatura.Encerrada => LeituraAte is { } ate && agora < ate ? NivelDeAcesso.Leitura : NivelDeAcesso.Nenhum,
        _ => NivelDeAcesso.Nenhum,
    };

    /// <summary>The instant after which an active subscription past its due date is suspended: the end of the tolerance, or the manual exception when it goes further. Null when it has no due date.</summary>
    public DateTimeOffset? FimDaTolerancia =>
        Estado == EstadosDaAssinatura.Ativa && PeriodoPagoAte is { } pago
            ? Maior(pago.AddDays(ToleranciaDias), ExcecaoAte)
            : null;

    /// <summary>Active and past the paid period (inside the tolerance or an exception, or just waiting for the routine).</summary>
    public bool EmAtraso(DateTimeOffset agora) => Estado == EstadosDaAssinatura.Ativa && PeriodoPagoAte is { } pago && pago <= agora;

    private static DateTimeOffset Maior(DateTimeOffset a, DateTimeOffset? b) => b is { } outro && outro > a ? outro : a;
}
