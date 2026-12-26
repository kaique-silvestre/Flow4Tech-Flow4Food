namespace Flow4Tech.Cozinha.Domain;

/// <summary>What a person does to an item: one step forward, or <see cref="Voltar"/>, one step back.</summary>
public enum AcaoDePreparo
{
    Comecar,

    Pronto,

    Entregue,

    Voltar,

    /// <summary>The station cannot make it: the waiter has to sort it out with the customer.</summary>
    Recusar,
}

/// <summary>Why the station refused an item: a code of the list and an optional short text, required with <see cref="Outro"/>.</summary>
public sealed record Recusa(string Motivo, string? Texto)
{
    public const string Acabou = "acabou";

    public const string Problema = "problema";

    public const string Outro = "outro";

    public const int TextoMaximo = 200;

    /// <summary>The refusal with its text trimmed, or null when it is not acceptable.</summary>
    public static Recusa? Tentar(string? motivo, string? texto)
    {
        var limpo = string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();
        return motivo is Acabou or Problema or Outro && (motivo != Outro || limpo is not null) && (limpo?.Length ?? 0) <= TextoMaximo ? new Recusa(motivo, limpo) : null;
    }
}

/// <summary>The way of an item: novo, em preparo, pronto, entregue. With the short steps there is no "em preparo". A refused item can only be taken back; a cancelled one takes no step here.</summary>
public static class CicloDoItem
{
    /// <summary>A delivery can only be taken back while it may still have been a slip of the finger.</summary>
    public static readonly TimeSpan PrazoParaVoltarDaEntrega = TimeSpan.FromMinutes(5);

    /// <summary>Where the action takes an item that is at <paramref name="etapa"/> since <paramref name="desde"/>; null when the action does not exist there. An item left "em preparo" when the unit changed to the short steps still goes on.</summary>
    public static EtapaDoItem? Proxima(EtapaDoItem etapa, AcaoDePreparo acao, bool curta, DateTimeOffset desde, DateTimeOffset agora) => (acao, etapa) switch
    {
        (AcaoDePreparo.Comecar, EtapaDoItem.Novo) when !curta => EtapaDoItem.EmPreparo,
        (AcaoDePreparo.Pronto, EtapaDoItem.EmPreparo) => EtapaDoItem.Pronto,
        (AcaoDePreparo.Pronto, EtapaDoItem.Novo) when curta => EtapaDoItem.Pronto,
        (AcaoDePreparo.Entregue, EtapaDoItem.Pronto) => EtapaDoItem.Entregue,
        (AcaoDePreparo.Recusar, EtapaDoItem.Novo or EtapaDoItem.EmPreparo) => EtapaDoItem.Recusado,
        (AcaoDePreparo.Voltar, EtapaDoItem.EmPreparo or EtapaDoItem.Recusado) => EtapaDoItem.Novo,
        (AcaoDePreparo.Voltar, EtapaDoItem.Pronto) => curta ? EtapaDoItem.Novo : EtapaDoItem.EmPreparo,
        (AcaoDePreparo.Voltar, EtapaDoItem.Entregue) when agora - desde <= PrazoParaVoltarDaEntrega => EtapaDoItem.Pronto,
        _ => null,
    };

    /// <summary>The step of an order: the one of its item that is furthest behind. Cancelled and refused items do not count; null when nothing else is left.</summary>
    public static EtapaDoItem? Menor(IEnumerable<EtapaDoItem> etapas)
    {
        ArgumentNullException.ThrowIfNull(etapas);
        return etapas.Where(e => e is not (EtapaDoItem.Cancelado or EtapaDoItem.Recusado)).Select(e => (EtapaDoItem?)e).Min();
    }
}
