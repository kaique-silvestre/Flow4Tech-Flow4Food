namespace Flow4Tech.Plataforma.Domain;

/// <summary>
/// The impersonation policy of ONE delegated administrator (F4-0288, story 52): whether they may ask for write mode, the longest session and whether a reason is mandatory. The organizations they may enter are
/// the scope they already have (<c>plataforma_escopo_organizacoes</c>). Without a saved row the default applies: read only, 30 minutes, reason mandatory (decision 3 of the spec).
/// </summary>
public sealed record PoliticaDeImpersonacao(bool PermiteEscrita, int MinutosMaximos, bool MotivoObrigatorio)
{
    public const int MinutosDoTeto = 1440;

    public static PoliticaDeImpersonacao Padrao { get; } = new(false, 30, true);

    public bool Valida => MinutosMaximos is >= 1 and <= MinutosDoTeto;
}

/// <summary>Why a request for an impersonation was refused. The codes are stable: the screens translate them.</summary>
public enum RecusaDeImpersonacao
{
    Nenhuma,

    /// <summary>The global emergency switch is on: nobody may impersonate, the super admin included.</summary>
    Desligada,

    /// <summary>The mode is neither read nor write, the duration is not a positive number within the ceiling, or the reason is too long: a malformed request.</summary>
    Invalido,

    /// <summary>Outside the policy: write mode without the individual grant.</summary>
    ModoNaoPermitido,

    /// <summary>Outside the policy: longer than the administrator's limit, or no duration at all.</summary>
    TempoExcedido,

    /// <summary>Outside the policy: the reason is mandatory and was not given.</summary>
    MotivoObrigatorio,
}

/// <summary>The pure rule of who may impersonate how (D15, S13). The server applies it; the screen only mirrors it to disable the button with the reason.</summary>
public static class RegrasDeImpersonacao
{
    public const int MaximoMotivo = 500;

    public const string Leitura = "leitura";
    public const string Escrita = "escrita";

    public static string Codigo(RecusaDeImpersonacao recusa) => recusa switch
    {
        RecusaDeImpersonacao.Desligada => "impersonacao-desligada",
        RecusaDeImpersonacao.ModoNaoPermitido => "modo-nao-permitido",
        RecusaDeImpersonacao.TempoExcedido => "tempo-excedido",
        RecusaDeImpersonacao.MotivoObrigatorio => "motivo-obrigatorio",
        RecusaDeImpersonacao.Invalido => "invalido",
        _ => "",
    };

    /// <summary>
    /// <paramref name="livre"/> is the super admin (D15: no reason, no time limit, any mode). Everyone else is bound by <paramref name="politica"/>. The global switch binds EVERYONE and is checked first.
    /// <paramref name="minutos"/> null means "no limit" and only the free administrator may ask for it.
    /// </summary>
    public static RecusaDeImpersonacao Avaliar(bool livre, PoliticaDeImpersonacao politica, bool chaveDesligada, string? modo, int? minutos, string? motivo)
    {
        ArgumentNullException.ThrowIfNull(politica);
        if (chaveDesligada)
        {
            return RecusaDeImpersonacao.Desligada;
        }

        if (modo is not (Leitura or Escrita) || (minutos is { } m && m is < 1 or > PoliticaDeImpersonacao.MinutosDoTeto) || (motivo?.Trim().Length ?? 0) > MaximoMotivo)
        {
            return RecusaDeImpersonacao.Invalido;
        }

        if (livre)
        {
            return RecusaDeImpersonacao.Nenhuma;
        }

        if (modo == Escrita && !politica.PermiteEscrita)
        {
            return RecusaDeImpersonacao.ModoNaoPermitido;
        }

        if (minutos is null || minutos > politica.MinutosMaximos)
        {
            return RecusaDeImpersonacao.TempoExcedido;
        }

        return politica.MotivoObrigatorio && string.IsNullOrWhiteSpace(motivo) ? RecusaDeImpersonacao.MotivoObrigatorio : RecusaDeImpersonacao.Nenhuma;
    }

    /// <summary>The longest session a request may name for this administrator: null = no limit (the free administrator), else the policy's.</summary>
    public static int? TetoDeMinutos(bool livre, PoliticaDeImpersonacao politica) => livre ? null : politica?.MinutosMaximos;
}
