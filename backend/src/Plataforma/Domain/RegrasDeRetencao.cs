namespace Flow4Tech.Plataforma.Domain;

/// <summary>The pure rules of retention (F4-0317): the effective hot period and the month whose archiving the owner must be told about now.</summary>
public static class RegrasDeRetencao
{
    public const int MinimoDoQuente = 1;
    public const int MaximoDoQuente = 120;

    /// <summary>The definitive deletion at the end of the legal retention stays OFF until the owner approves another cycle (decision 3). A constant on purpose: no parameter, no route turns it on.</summary>
    public const bool ExclusaoDefinitivaLigada = false;

    public static bool QuenteValido(int? meses) => meses is null || (meses >= MinimoDoQuente && meses <= MaximoDoQuente);

    /// <summary>The hot period in force: the plan's when it has one, else the global one (plan over global).</summary>
    public static int QuenteEfetivo(ParametrosDeRetencao global, int? quenteDoPlano)
    {
        ArgumentNullException.ThrowIfNull(global);
        return quenteDoPlano ?? global.QuenteMeses;
    }

    /// <summary>The day a month leaves the hot layer: the first day of the month after the <paramref name="quenteMeses"/> hot months that follow it.</summary>
    public static DateOnly DiaDoArquivamento(DateOnly mes, int quenteMeses) => new DateOnly(mes.Year, mes.Month, 1).AddMonths(quenteMeses + 1);

    /// <summary>
    /// The first day of the month that will be archived within <paramref name="avisoDias"/> days from <paramref name="hoje"/>, or null. Archiving happens on the first day of a month, so there is at most
    /// one such month at a time and it is the same from the first day of the notice window to the eve of the archiving.
    /// </summary>
    public static DateOnly? MesComAvisoAberto(DateOnly hoje, int quenteMeses, int avisoDias)
    {
        var proximoArquivamento = new DateOnly(hoje.Year, hoje.Month, 1).AddMonths(1);
        if (proximoArquivamento.DayNumber - hoje.DayNumber > avisoDias)
        {
            return null;
        }

        return proximoArquivamento.AddMonths(-(quenteMeses + 1));
    }
}
