namespace Flow4Tech.Cozinha.Domain;

/// <summary>What a person does to an item: one step forward, or <see cref="Voltar"/>, one step back.</summary>
public enum AcaoDePreparo
{
    Comecar,

    Pronto,

    Entregue,

    Voltar,
}

/// <summary>The way of an item: novo, em preparo, pronto, entregue. With the short steps there is no "em preparo". Cancelled and refused items take no step here.</summary>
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
        (AcaoDePreparo.Voltar, EtapaDoItem.EmPreparo) => EtapaDoItem.Novo,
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
