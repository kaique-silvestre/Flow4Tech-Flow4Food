using Flow4Tech.Kernel.Plataforma;

namespace Flow4Tech.Plataforma.Domain;

/// <summary>The outcome of one change of the subscription: the new snapshot, or the stable code of the refusal. Pure data.</summary>
public sealed record MudancaDaAssinatura(AssinaturaDaOrganizacao? Nova, string? Recusa)
{
    public bool Feita => Nova is not null;

    public static MudancaDaAssinatura Ok(AssinaturaDaOrganizacao nova) => new(nova, null);

    public static MudancaDaAssinatura Nao(string codigo) => new(null, codigo);
}

/// <summary>Stable refusal codes of the subscription (the screens translate them; never rename one).</summary>
public static class RecusasDaAssinatura
{
    public const string TransicaoInvalida = "transicao-invalida";
    public const string SoOSuperLibera = "so-o-super-libera";
    public const string DataInvalida = "data-invalida";
    public const string DuracaoInvalida = "duracao-invalida";
    public const string AcimaDoLimite = "acima-do-limite";
    public const string SemPeriodoPago = "sem-periodo-pago";
    public const string JaTemPeriodoPago = "ja-tem-periodo-pago";
    public const string ModoInvalido = "modo-invalido";
    public const string EstadoMudou = "estado-mudou";
    public const string AgendamentoInexistente = "agendamento-inexistente";
    public const string ConfirmacaoDiferente = "confirmacao-diferente";
    public const string TravaDeEmergencia = "trava-de-emergencia";
}

/// <summary>
/// The pure state machine of the subscription (decision 2 of the spec, "Tabela proposta dos estados"). Nothing here reads the clock, the database or a profile: every change gets the instant and what it needs,
/// and answers with the next snapshot or a refusal. The table is DATA (<see cref="Permitidas"/>) so the property test can check that no sequence of actions leaves it.
/// </summary>
public static class MaquinaDaAssinatura
{
    /// <summary>Largest span any act may set, in days (a sanity bound, the profile limits are tighter).</summary>
    public const int MaximoDeDias = 3650;

    /// <summary>
    /// The edges of the approved table, plus one: <c>ativa -> em_teste</c> ("iniciar teste"), allowed only for an organization that never paid (the table has no way INTO a trial, so an organization that already
    /// exists could never be put on one).
    /// </summary>
    public static IReadOnlySet<(string De, string Para)> Permitidas { get; } = new HashSet<(string, string)>
    {
        (EstadosDaAssinatura.EmTeste, EstadosDaAssinatura.Ativa),
        (EstadosDaAssinatura.EmTeste, EstadosDaAssinatura.Suspensa),
        (EstadosDaAssinatura.EmTeste, EstadosDaAssinatura.Encerrada),
        (EstadosDaAssinatura.Ativa, EstadosDaAssinatura.Suspensa),
        (EstadosDaAssinatura.Ativa, EstadosDaAssinatura.Bloqueada),
        (EstadosDaAssinatura.Ativa, EstadosDaAssinatura.Encerrada),
        (EstadosDaAssinatura.Ativa, EstadosDaAssinatura.EmTeste),
        (EstadosDaAssinatura.Suspensa, EstadosDaAssinatura.Ativa),
        (EstadosDaAssinatura.Suspensa, EstadosDaAssinatura.Bloqueada),
        (EstadosDaAssinatura.Suspensa, EstadosDaAssinatura.Encerrada),
        (EstadosDaAssinatura.Bloqueada, EstadosDaAssinatura.Ativa),
        (EstadosDaAssinatura.Bloqueada, EstadosDaAssinatura.Suspensa),
        (EstadosDaAssinatura.Bloqueada, EstadosDaAssinatura.Encerrada),
    };

    public static bool Pode(string de, string para) => Permitidas.Contains((de, para));

    /// <summary>The states an administrator can move to from <paramref name="de"/> (the strip of the five states highlights them).</summary>
    public static IReadOnlyList<string> Alcancaveis(string de) => [.. EstadosDaAssinatura.Todos.Where(p => Pode(de, p))];

    // ---- the test ----

    /// <summary>Starts a trial on an active organization that never paid. <paramref name="fim"/> must be in the future.</summary>
    public static MudancaDaAssinatura IniciarTeste(AssinaturaDaOrganizacao a, DateTimeOffset agora, DateTimeOffset fim)
    {
        ArgumentNullException.ThrowIfNull(a);
        if (!Pode(a.Estado, EstadosDaAssinatura.EmTeste))
        {
            return MudancaDaAssinatura.Nao(RecusasDaAssinatura.TransicaoInvalida);
        }

        if (a.PeriodoPagoAte is not null)
        {
            return MudancaDaAssinatura.Nao(RecusasDaAssinatura.JaTemPeriodoPago);
        }

        return fim <= agora || fim > agora.AddDays(MaximoDeDias)
            ? MudancaDaAssinatura.Nao(RecusasDaAssinatura.DataInvalida)
            : MudancaDaAssinatura.Ok(Entrar(a, EstadosDaAssinatura.EmTeste, null, agora, null) with { TesteFim = fim });
    }

    /// <summary>Extends the trial by <paramref name="dias"/>, counted from the current end (or from now when it already passed).</summary>
    public static MudancaDaAssinatura ProrrogarTeste(AssinaturaDaOrganizacao a, DateTimeOffset agora, int dias)
    {
        ArgumentNullException.ThrowIfNull(a);
        if (a.Estado != EstadosDaAssinatura.EmTeste)
        {
            return MudancaDaAssinatura.Nao(RecusasDaAssinatura.TransicaoInvalida);
        }

        if (dias is < 1 or > MaximoDeDias)
        {
            return MudancaDaAssinatura.Nao(RecusasDaAssinatura.DuracaoInvalida);
        }

        var base_ = a.TesteFim is { } fim && fim > agora ? fim : agora;
        return MudancaDaAssinatura.Ok(a with { TesteFim = base_.AddDays(dias) });
    }

    /// <summary>Turns the trial into an active subscription (no due date until the first payment).</summary>
    public static MudancaDaAssinatura Converter(AssinaturaDaOrganizacao a, DateTimeOffset agora, ParametrosDeAssinatura politica)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(politica);
        return a.Estado != EstadosDaAssinatura.EmTeste
            ? MudancaDaAssinatura.Nao(RecusasDaAssinatura.TransicaoInvalida)
            : MudancaDaAssinatura.Ok(Entrar(a, EstadosDaAssinatura.Ativa, null, agora, null) with { TesteFim = null, ToleranciaDias = politica.ToleranciaDias });
    }

    // ---- courtesy and exception (active subscriptions) ----

    /// <summary>A free period: pushes the paid-until date <paramref name="dias"/> past the later of now and the current date.</summary>
    public static MudancaDaAssinatura Cortesia(AssinaturaDaOrganizacao a, DateTimeOffset agora, int dias)
    {
        ArgumentNullException.ThrowIfNull(a);
        if (a.Estado != EstadosDaAssinatura.Ativa)
        {
            return MudancaDaAssinatura.Nao(RecusasDaAssinatura.TransicaoInvalida);
        }

        if (dias is < 1 or > MaximoDeDias)
        {
            return MudancaDaAssinatura.Nao(RecusasDaAssinatura.DuracaoInvalida);
        }

        var base_ = a.PeriodoPagoAte is { } pago && pago > agora ? pago : agora;
        return MudancaDaAssinatura.Ok(a with { PeriodoPagoAte = base_.AddDays(dias) });
    }

    /// <summary>Keeps the organization released up to <paramref name="ate"/> despite the due date.</summary>
    public static MudancaDaAssinatura ExcecaoManual(AssinaturaDaOrganizacao a, DateTimeOffset agora, DateTimeOffset ate)
    {
        ArgumentNullException.ThrowIfNull(a);
        if (a.Estado != EstadosDaAssinatura.Ativa)
        {
            return MudancaDaAssinatura.Nao(RecusasDaAssinatura.TransicaoInvalida);
        }

        return ate <= agora || ate > agora.AddDays(MaximoDeDias) ? MudancaDaAssinatura.Nao(RecusasDaAssinatura.DataInvalida) : MudancaDaAssinatura.Ok(a with { ExcecaoAte = ate });
    }

    // ---- the payment (F4-0287) ----

    /// <summary>Days a manual payment adds to the paid period (the prototype: "Soma 30 dias ao vencimento").</summary>
    public const int DiasDoPeriodoPago = 30;

    /// <summary>
    /// A manual payment (F4-0287, story 43): the paid period runs <see cref="DiasDoPeriodoPago"/> days from the later of the current due date and now, so the organization is out of the delay, and a manual exception
    /// is no longer needed. A suspended organization comes back to active (the edge "suspensa -> ativa: pagamento" of the table) unless <paramref name="reativar"/> is false; the emergency lock of the old suspension
    /// is never lifted by a payment (only the super admin's reactivation does). Trial, blocked and ended organizations have no payment in the table.
    /// </summary>
    public static MudancaDaAssinatura RegistrarPagamento(AssinaturaDaOrganizacao a, DateTimeOffset agora, bool travaDeEmergencia, bool reativar)
    {
        ArgumentNullException.ThrowIfNull(a);
        if (a.Estado is not (EstadosDaAssinatura.Ativa or EstadosDaAssinatura.Suspensa))
        {
            return MudancaDaAssinatura.Nao(RecusasDaAssinatura.TransicaoInvalida);
        }

        if (travaDeEmergencia)
        {
            return MudancaDaAssinatura.Nao(RecusasDaAssinatura.TravaDeEmergencia);
        }

        var base_ = a.PeriodoPagoAte is { } pago && pago > agora ? pago : agora;
        var renovada = a with { PeriodoPagoAte = base_.AddDays(DiasDoPeriodoPago), ExcecaoAte = null };
        return MudancaDaAssinatura.Ok(a.Estado == EstadosDaAssinatura.Suspensa && reativar ? Entrar(renovada, EstadosDaAssinatura.Ativa, null, agora, null) : renovada);
    }

    // ---- suspending, blocking, releasing, ending ----

    public static MudancaDaAssinatura Suspender(AssinaturaDaOrganizacao a, string? modo, DateTimeOffset agora, string motivo)
    {
        ArgumentNullException.ThrowIfNull(a);
        if (modo is not (ModosDaSuspensao.Leitura or ModosDaSuspensao.Nenhum))
        {
            return MudancaDaAssinatura.Nao(RecusasDaAssinatura.ModoInvalido);
        }

        // Leaving a block for a suspension is still leaving the block: the super admin does it through <see cref="Reativar"/>, never by "suspend" (nor a schedule, nor a routine).
        if (a.Estado == EstadosDaAssinatura.Bloqueada)
        {
            return MudancaDaAssinatura.Nao(RecusasDaAssinatura.SoOSuperLibera);
        }

        return Pode(a.Estado, EstadosDaAssinatura.Suspensa) ? MudancaDaAssinatura.Ok(Entrar(a, EstadosDaAssinatura.Suspensa, modo, agora, motivo)) : MudancaDaAssinatura.Nao(RecusasDaAssinatura.TransicaoInvalida);
    }

    public static MudancaDaAssinatura Bloquear(AssinaturaDaOrganizacao a, DateTimeOffset agora, string motivo)
    {
        ArgumentNullException.ThrowIfNull(a);
        return Pode(a.Estado, EstadosDaAssinatura.Bloqueada) ? MudancaDaAssinatura.Ok(Entrar(a, EstadosDaAssinatura.Bloqueada, null, agora, motivo)) : MudancaDaAssinatura.Nao(RecusasDaAssinatura.TransicaoInvalida);
    }

    /// <summary>
    /// Brings the organization back: a suspended one to active; a blocked one to active or (<paramref name="paraSuspensa"/>) to suspended, and ONLY when <paramref name="porSuper"/> (a serious block is never undone by mistake).
    /// An organization coming back to active keeps its dates; the due date is not touched (a payment, F4-0287, moves it).
    /// </summary>
    public static MudancaDaAssinatura Reativar(AssinaturaDaOrganizacao a, bool paraSuspensa, bool porSuper, DateTimeOffset agora, string motivo, string? modoDaSuspensa = null)
    {
        ArgumentNullException.ThrowIfNull(a);
        var para = paraSuspensa ? EstadosDaAssinatura.Suspensa : EstadosDaAssinatura.Ativa;
        if (!Pode(a.Estado, para))
        {
            return MudancaDaAssinatura.Nao(RecusasDaAssinatura.TransicaoInvalida);
        }

        if (a.Estado == EstadosDaAssinatura.Bloqueada && !porSuper)
        {
            return MudancaDaAssinatura.Nao(RecusasDaAssinatura.SoOSuperLibera);
        }

        if (paraSuspensa && modoDaSuspensa is not (ModosDaSuspensao.Leitura or ModosDaSuspensao.Nenhum))
        {
            return MudancaDaAssinatura.Nao(RecusasDaAssinatura.ModoInvalido);
        }

        var nova = Entrar(a, para, paraSuspensa ? modoDaSuspensa : null, agora, paraSuspensa ? motivo : null);
        // Released by hand while past the end of the tolerance: without a fresh exception the routine would suspend it again on its next run. The exception gives the tolerance again (at least one day).
        if (!paraSuspensa && nova.FimDaTolerancia is { } fim && fim <= agora)
        {
            nova = nova with { ExcecaoAte = agora.AddDays(Math.Max(1, nova.ToleranciaDias)) };
        }

        return MudancaDaAssinatura.Ok(nova);
    }

    /// <summary>Ends the subscription for good. Reading and exporting stay open for the reading window; then nothing.</summary>
    public static MudancaDaAssinatura Encerrar(AssinaturaDaOrganizacao a, DateTimeOffset agora, string motivo, ParametrosDeAssinatura politica)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(politica);
        return Pode(a.Estado, EstadosDaAssinatura.Encerrada)
            ? MudancaDaAssinatura.Ok(Entrar(a, EstadosDaAssinatura.Encerrada, null, agora, motivo) with { LeituraAte = politica.JanelaDeLeituraDias > 0 ? agora.AddDays(politica.JanelaDeLeituraDias) : null })
            : MudancaDaAssinatura.Nao(RecusasDaAssinatura.TransicaoInvalida);
    }

    /// <summary>Applies a scheduled change on its date (suspend, block or end), by the same rules as the button.</summary>
    public static MudancaDaAssinatura Aplicar(AssinaturaDaOrganizacao a, string para, string? modo, DateTimeOffset agora, string motivo, ParametrosDeAssinatura politica) => para switch
    {
        EstadosDaAssinatura.Suspensa => Suspender(a, modo, agora, motivo),
        EstadosDaAssinatura.Bloqueada => Bloquear(a, agora, motivo),
        EstadosDaAssinatura.Encerrada => Encerrar(a, agora, motivo, politica),
        _ => MudancaDaAssinatura.Nao(RecusasDaAssinatura.TransicaoInvalida),
    };

    // ---- the routines ----

    /// <summary>The trial ended: it becomes suspended (reading only or nothing, by the policy) or active with the tolerance counting from the end of the trial.</summary>
    public static MudancaDaAssinatura FimDoTeste(AssinaturaDaOrganizacao a, DateTimeOffset agora, ParametrosDeAssinatura politica)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(politica);
        if (a.Estado != EstadosDaAssinatura.EmTeste || a.TesteFim is not { } fim || fim > agora)
        {
            return MudancaDaAssinatura.Nao(RecusasDaAssinatura.TransicaoInvalida);
        }

        return politica.FimDoTeste == OpcoesFimDoTeste.AtivaComTolerancia
            ? MudancaDaAssinatura.Ok(Entrar(a, EstadosDaAssinatura.Ativa, null, agora, null) with { PeriodoPagoAte = fim, ToleranciaDias = politica.ToleranciaDias })
            : MudancaDaAssinatura.Ok(Entrar(a, EstadosDaAssinatura.Suspensa, ModoDaPolitica(politica), agora, "Fim do período de teste"));
    }

    /// <summary>The tolerance (or the manual exception, whichever goes further) ended: the active subscription is suspended.</summary>
    public static MudancaDaAssinatura FimDaTolerancia(AssinaturaDaOrganizacao a, DateTimeOffset agora, ParametrosDeAssinatura politica)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(politica);
        return a.Estado == EstadosDaAssinatura.Ativa && a.FimDaTolerancia is { } fim && fim <= agora
            ? MudancaDaAssinatura.Ok(Entrar(a, EstadosDaAssinatura.Suspensa, ModoDaPolitica(politica), agora, "Fim da tolerância de atraso"))
            : MudancaDaAssinatura.Nao(RecusasDaAssinatura.TransicaoInvalida);
    }

    /// <summary>The reading window of an ended organization closed: nothing is left to open (the state stays ended).</summary>
    public static MudancaDaAssinatura FimDaJanela(AssinaturaDaOrganizacao a, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(a);
        return a.Estado == EstadosDaAssinatura.Encerrada && a.LeituraAte is { } ate && ate <= agora ? MudancaDaAssinatura.Ok(a with { LeituraAte = null }) : MudancaDaAssinatura.Nao(RecusasDaAssinatura.TransicaoInvalida);
    }

    private static string ModoDaPolitica(ParametrosDeAssinatura politica) => politica.AcessoDaSuspensa == OpcoesAcessoDaSuspensa.Nenhum ? ModosDaSuspensao.Nenhum : ModosDaSuspensao.Leitura;

    /// <summary>The snapshot of entering <paramref name="estado"/>: the state fields are reset, the dates that belong to other states are cleared and the rest is kept.</summary>
    private static AssinaturaDaOrganizacao Entrar(AssinaturaDaOrganizacao a, string estado, string? modo, DateTimeOffset agora, string? motivo) =>
        a with
        {
            Estado = estado,
            Modo = estado == EstadosDaAssinatura.Suspensa ? modo : null,
            Desde = agora,
            Motivo = motivo,
            TesteFim = estado == EstadosDaAssinatura.EmTeste ? a.TesteFim : null,
            LeituraAte = estado == EstadosDaAssinatura.Encerrada ? a.LeituraAte : null,
        };
}
