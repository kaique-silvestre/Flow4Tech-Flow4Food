using Flow4Tech.Plataforma.Domain;

namespace Flow4Tech.Plataforma.Application;

/// <summary>
/// The knobs of the Control Tower login and session, from configuration (<c>Flow4Tech:Plataforma:*</c>). The session is short on purpose (ADR-010): the access token lasts minutes (the emitter's own
/// lifetime), the refresh slides the inactivity limit and the absolute limit never moves.
/// </summary>
public sealed record OpcoesDoControl
{
    /// <summary>Addresses allowed to reach any <c>/control</c> route (single addresses and ranges). Empty: nobody.</summary>
    public ListaDeIps Ips { get; init; } = new([]);

    public TimeSpan Inatividade { get; init; } = TimeSpan.FromMinutes(30);

    public TimeSpan Absoluta { get; init; } = TimeSpan.FromHours(8);

    /// <summary>Wrong attempts for one e-mail before the next ones are refused (S13: five).</summary>
    public int TentativasPorEmail { get; init; } = 5;

    public TimeSpan BloqueioDeLogin { get; init; } = TimeSpan.FromMinutes(15);

    /// <summary>Slides the inactivity limit at most this often.</summary>
    public TimeSpan IntervaloDeAtividade { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>How long a retyped password lets the session change administrators (S13).</summary>
    public TimeSpan Reautenticacao { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>The environment label the bar shows ("producao", "homologacao", "desenvolvimento").</summary>
    public string Ambiente { get; init; } = "producao";
}
