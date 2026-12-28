using System.Text.RegularExpressions;

namespace Flow4Tech.Calendario.Domain;

/// <summary>
/// How a series repeats. <paramref name="Frequencia"/> is one of <see cref="RegrasDoCalendario.Frequencias"/>; the series ends after <paramref name="Ocorrencias"/> occurrences or on
/// <paramref name="TerminaEm"/> (never both; neither = open-ended).
/// </summary>
public sealed record Recorrencia(string Frequencia, int Intervalo, DateOnly? TerminaEm, int? Ocorrencias);

/// <summary>
/// An event or a task of the calendar. Dates and times are the WALL CLOCK of the unit (no instant, so a recurrence never drifts with daylight saving). A null <paramref name="HoraInicio"/> means
/// all day. <paramref name="UnidadeId"/> null = the whole organization. <paramref name="Concluida"/> is the completion of a non-recurring task (a recurring one completes per occurrence).
/// </summary>
public sealed record ItemDoCalendario(
    Guid Id,
    string Tipo,
    string Titulo,
    string? Descricao,
    DateOnly Data,
    bool DiaInteiro,
    TimeOnly? HoraInicio,
    TimeOnly? HoraFim,
    string? Cor,
    Guid? UnidadeId,
    Recorrencia? Recorrencia,
    bool Concluida,
    IReadOnlyList<Guid> Responsaveis,
    int Versao,
    int? LembreteMinutos = null,
    string Visibilidade = RegrasDoCalendario.VisibilidadeUnidade,
    Guid CriadoPor = default,
    bool PedeConfirmacao = false,
    IReadOnlyList<ConfirmacaoDoResponsavel>? Confirmacoes = null);

/// <summary>The answer of one responsible person to an invitation (<see cref="RegrasDoCalendario.SemResposta"/> until they answer).</summary>
public sealed record ConfirmacaoDoResponsavel(Guid UsuarioId, string Estado);

/// <summary>
/// What was materialized for ONE occurrence of a series, only when someone edited, skipped or completed it. <paramref name="Editada"/> says the snapshot fields (title to hours) replace the
/// series' values for that occurrence; <paramref name="Pulada"/> removes it.
/// </summary>
public sealed record ExcecaoDoCalendario(
    DateOnly DataOriginal,
    bool Pulada,
    bool Editada,
    string? Titulo,
    string? Descricao,
    DateOnly? Data,
    bool? DiaInteiro,
    TimeOnly? HoraInicio,
    TimeOnly? HoraFim,
    bool Concluida);

/// <summary>An occurrence as the calendar shows it (the series plus its exception, computed on read).</summary>
public sealed record OcorrenciaDoCalendario(
    Guid ItemId,
    string Tipo,
    string Titulo,
    string? Descricao,
    DateOnly Data,
    bool DiaInteiro,
    TimeOnly? HoraInicio,
    TimeOnly? HoraFim,
    string? Cor,
    Guid? UnidadeId,
    IReadOnlyList<Guid> Responsaveis,
    bool Recorrente,
    DateOnly DataOriginal,
    bool Editada,
    bool Concluida,
    bool Atrasada,
    int? LembreteMinutos = null,
    string Visibilidade = RegrasDoCalendario.VisibilidadeUnidade,
    Guid CriadoPor = default,
    bool PedeConfirmacao = false,
    IReadOnlyList<ConfirmacaoDoResponsavel>? Confirmacoes = null);

public static partial class RegrasDoCalendario
{
    public const string Evento = "evento";

    public const string VisibilidadePessoal = "pessoal";

    public const string VisibilidadeUnidade = "unidade";

    public const string VisibilidadeOrganizacao = "organizacao";

    public const string Aceito = "aceito";

    public const string Recusado = "recusado";

    public const string SemResposta = "sem-resposta";

    public const string Tarefa = "tarefa";

    public const string Diaria = "diaria";

    public const string Semanal = "semanal";

    public const string Mensal = "mensal";

    public const string Anual = "anual";

    public const int TituloMaximo = 120;

    public const int DescricaoMaxima = 500;

    public const int ResponsaveisMaximo = 20;

    public const int IntervaloMaximo = 30;

    /// <summary>The longest lead of a reminder, in minutes (a week).</summary>
    public const int LembreteMaximoEmMinutos = 10_080;

    public const int OcorrenciasMaximo = 1000;

    /// <summary>The widest window a read may ask for, in days (a year and a margin: the year view of the screen).</summary>
    public const int JanelaMaximaEmDias = 400;

    private const int LimiteDeIteracoes = 100_000;

    public static readonly IReadOnlyList<string> Frequencias = [Diaria, Semanal, Mensal, Anual];

    /// <summary>The normalized visibility, or null when it is not one of pessoal, unidade, organizacao.</summary>
    public static string? Visibilidade(string? v) => new[] { VisibilidadePessoal, VisibilidadeUnidade, VisibilidadeOrganizacao }.FirstOrDefault(x => string.Equals(x, v?.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>The normalized answer to an invitation, or null.</summary>
    public static string? Resposta(string? r) => new[] { Aceito, Recusado, SemResposta }.FirstOrDefault(x => string.Equals(x, r?.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>A personal item is for its author and the people responsible for it; anyone else needs <paramref name="podeVerDeOutros"/>. Other visibilities are open to whoever can see the calendar.</summary>
    public static bool Visivel(ItemDoCalendario item, Guid usuario, bool podeVerDeOutros)
    {
        ArgumentNullException.ThrowIfNull(item);
        return item.Visibilidade != VisibilidadePessoal || item.CriadoPor == usuario || item.Responsaveis.Contains(usuario) || podeVerDeOutros;
    }

    public static string? Tipo(string? tipo) => new[] { Evento, Tarefa }.FirstOrDefault(t => string.Equals(t, tipo?.Trim(), StringComparison.OrdinalIgnoreCase));

    public static string? Titulo(string? titulo) => titulo?.Trim() is { Length: >= 1 and <= TituloMaximo } limpo ? limpo : null;

    /// <summary>A blank text is no value; otherwise at most <see cref="DescricaoMaxima"/> characters.</summary>
    public static bool Descricao(string? entrada, out string? texto)
    {
        var limpo = entrada?.Trim() ?? string.Empty;
        texto = limpo.Length is > 0 and <= DescricaoMaxima ? limpo : null;
        return limpo.Length <= DescricaoMaxima;
    }

    /// <summary>Blank = no color; otherwise <c>#RRGGBB</c>.</summary>
    public static bool Cor(string? entrada, out string? cor)
    {
        var limpa = entrada?.Trim() ?? string.Empty;
        cor = limpa.Length > 0 ? limpa.ToUpperInvariant() : null;
        return limpa.Length == 0 || CorRegex().IsMatch(limpa);
    }

    /// <summary>
    /// All day carries no hours; otherwise a start is required and an end, when given, comes after it. Only an event may end before the hour it started: it ends on the next day (F4-0363). A start equal to the
    /// end is neither an instant nor a whole day, so it is refused.
    /// </summary>
    public static bool Horas(string tipo, bool diaInteiro, TimeOnly? inicio, TimeOnly? fim) =>
        diaInteiro ? inicio is null && fim is null : inicio is not null && (fim is null || fim > inicio || (tipo == Evento && fim < inicio));

    /// <summary>The wall clock at which something that starts on <paramref name="data"/> ends: on the next day when the end is not after the start.</summary>
    public static DateTime Termino(DateOnly data, TimeOnly inicio, TimeOnly fim) => (fim > inicio ? data : data.AddDays(1)).ToDateTime(fim);

    /// <summary>Do two events, each with a start and an end, share any moment? Touching (one ends when the other starts) is not sharing.</summary>
    public static bool NaMesmaHora((DateOnly Data, TimeOnly Inicio, TimeOnly Fim) a, (DateOnly Data, TimeOnly Inicio, TimeOnly Fim) b) =>
        a.Data.ToDateTime(a.Inicio) < Termino(b.Data, b.Inicio, b.Fim) && b.Data.ToDateTime(b.Inicio) < Termino(a.Data, a.Inicio, a.Fim);

    /// <summary>Does the occurrence touch these hours? One for the whole day takes its day; one without an end, the moment it starts.</summary>
    public static bool Ocupa(OcorrenciaDoCalendario o, (DateOnly Data, TimeOnly Inicio, TimeOnly Fim) horas)
    {
        ArgumentNullException.ThrowIfNull(o);
        return o switch
        {
            { DiaInteiro: false, HoraInicio: { } de, HoraFim: { } ate } => NaMesmaHora((o.Data, de, ate), horas),
            { DiaInteiro: false, HoraInicio: { } de } => o.Data.ToDateTime(de) >= horas.Data.ToDateTime(horas.Inicio) && o.Data.ToDateTime(de) < Termino(horas.Data, horas.Inicio, horas.Fim),
            _ => o.Data == horas.Data,
        };
    }

    /// <summary>Null when the repetition does not make a series.</summary>
    public static bool Recorrencia(Recorrencia? r, DateOnly inicio) =>
        r is null
        || (Frequencias.Contains(r.Frequencia, StringComparer.Ordinal)
            && r.Intervalo is >= 1 and <= IntervaloMaximo
            && (r.TerminaEm is null || r.Ocorrencias is null)
            && (r.TerminaEm is null || r.TerminaEm >= inicio)
            && (r.Ocorrencias is null || r.Ocorrencias is >= 1 and <= OcorrenciasMaximo));

    /// <summary>The date of occurrence number <paramref name="n"/> (0 = the start). Monthly and yearly count from the START date and clamp to the end of a short month, so they never drift.</summary>
    public static DateOnly DataDaOcorrencia(DateOnly inicio, Recorrencia r, int n)
    {
        ArgumentNullException.ThrowIfNull(r);
        var passo = (long)n * r.Intervalo;
        return r.Frequencia switch
        {
            Diaria => inicio.AddDays(checked((int)passo)),
            Semanal => inicio.AddDays(checked((int)(passo * 7))),
            Mensal => inicio.AddMonths(checked((int)passo)),
            Anual => inicio.AddYears(checked((int)passo)),
            _ => throw new ArgumentOutOfRangeException(nameof(r), "Unknown frequency."),
        };
    }

    /// <summary>The ORIGINAL dates of the series inside [<paramref name="de"/>, <paramref name="ate"/>], in order. Pure and deterministic: the same inputs always give the same dates.</summary>
    public static IReadOnlyList<DateOnly> Expandir(DateOnly inicio, Recorrencia? recorrencia, DateOnly de, DateOnly ate)
    {
        var datas = new List<DateOnly>();
        if (recorrencia is null)
        {
            if (inicio >= de && inicio <= ate)
            {
                datas.Add(inicio);
            }

            return datas;
        }

        for (var n = 0; n < LimiteDeIteracoes && (recorrencia.Ocorrencias is not { } total || n < total); n++)
        {
            DateOnly data;
            try
            {
                data = DataDaOcorrencia(inicio, recorrencia, n);
            }
            catch (Exception ex) when (ex is ArgumentOutOfRangeException or OverflowException)
            {
                break;
            }

            if (data > ate || (recorrencia.TerminaEm is { } fim && data > fim))
            {
                break;
            }

            if (data >= de)
            {
                datas.Add(data);
            }
        }

        return datas;
    }

    public static bool EhOcorrencia(DateOnly inicio, Recorrencia? recorrencia, DateOnly data) => Expandir(inicio, recorrencia, data, data).Count == 1;

    /// <summary>
    /// The occurrences of a series inside the window, with their exceptions applied: a skipped one is gone, an edited one shows its own values (and may have moved in or out of the window), a
    /// completed one carries the completion. <paramref name="hoje"/> and <paramref name="agora"/> are the unit's wall clock: an open task whose day (or end time) has passed is late.
    /// </summary>
    public static IReadOnlyList<OcorrenciaDoCalendario> Materializar(ItemDoCalendario item, IReadOnlyList<ExcecaoDoCalendario> excecoes, DateOnly de, DateOnly ate, DateOnly hoje, TimeOnly agora)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(excecoes);
        var porData = excecoes.ToDictionary(e => e.DataOriginal);
        var originais = new SortedSet<DateOnly>(Expandir(item.Data, item.Recorrencia, de, ate));
        foreach (var movida in excecoes.Where(e => e is { Editada: true, Data: not null } && e.Data >= de && e.Data <= ate))
        {
            originais.Add(movida.DataOriginal);
        }

        var resultado = new List<OcorrenciaDoCalendario>();
        foreach (var original in originais)
        {
            var excecao = porData.GetValueOrDefault(original);
            if (excecao is { Pulada: true })
            {
                continue;
            }

            var editada = excecao is { Editada: true };
            var data = editada ? excecao!.Data ?? original : original;
            if (data < de || data > ate)
            {
                continue;
            }

            var diaInteiro = editada ? excecao!.DiaInteiro ?? item.DiaInteiro : item.DiaInteiro;
            var inicio = editada ? excecao!.HoraInicio : item.HoraInicio;
            var fim = editada ? excecao!.HoraFim : item.HoraFim;
            var concluida = item.Recorrencia is null ? item.Concluida : excecao?.Concluida ?? false;
            resultado.Add(new OcorrenciaDoCalendario(
                item.Id,
                item.Tipo,
                editada ? excecao!.Titulo ?? item.Titulo : item.Titulo,
                editada ? excecao!.Descricao : item.Descricao,
                data,
                diaInteiro,
                inicio,
                fim,
                item.Cor,
                item.UnidadeId,
                item.Responsaveis,
                item.Recorrencia is not null,
                original,
                editada,
                concluida,
                Atrasada(item.Tipo, concluida, data, diaInteiro, fim ?? inicio, hoje, agora),
                item.LembreteMinutos,
                item.Visibilidade,
                item.CriadoPor,
                item.PedeConfirmacao,
                item.Confirmacoes));
        }

        return [.. resultado.OrderBy(o => o.Data).ThenBy(o => o.HoraInicio ?? TimeOnly.MinValue).ThenBy(o => o.Titulo, StringComparer.Ordinal)];
    }

    /// <summary>Null = no reminder; otherwise 0 to a week of lead.</summary>
    public static bool Lembrete(int? minutos) => minutos is null or >= 0 and <= LembreteMaximoEmMinutos;

    /// <summary>
    /// A reminder is due from <c>start - lead</c> until the occurrence ends (its end time, else its start; an all-day one starts at 00:00 and ends at the end of the day). A finished task never reminds.
    /// <paramref name="agora"/> is the unit's wall clock.
    /// </summary>
    public static bool LembreteDevido(OcorrenciaDoCalendario o, DateTime agora)
    {
        ArgumentNullException.ThrowIfNull(o);
        if (o.LembreteMinutos is not { } minutos || o.Concluida)
        {
            return false;
        }

        var inicio = o.Data.ToDateTime(o.DiaInteiro ? TimeOnly.MinValue : o.HoraInicio ?? TimeOnly.MinValue);
        var fim = o switch
        {
            { DiaInteiro: false, HoraInicio: { } de, HoraFim: { } ate } => Termino(o.Data, de, ate),
            { DiaInteiro: false, HoraInicio: { } de } => o.Data.ToDateTime(de),
            _ => o.Data.ToDateTime(TimeOnly.MaxValue),
        };
        return agora >= inicio.AddMinutes(-minutos) && agora <= fim;
    }

    /// <summary>An open task is late once its day has passed, or once its end (or start) time has passed today. Events are never late.</summary>
    public static bool Atrasada(string tipo, bool concluida, DateOnly data, bool diaInteiro, TimeOnly? limite, DateOnly hoje, TimeOnly agora) =>
        tipo == Tarefa && !concluida && (data < hoje || (data == hoje && !diaInteiro && limite is { } hora && hora < agora));

    [GeneratedRegex("^#[0-9a-fA-F]{6}$")]
    private static partial Regex CorRegex();
}
