namespace Flow4Tech.Assistente.Domain;

public enum EstadoDaProposta
{
    /// <summary>Waiting for the person.</summary>
    Pendente,

    /// <summary>The person confirmed it and it was done, once.</summary>
    Confirmada,

    /// <summary>The person said no.</summary>
    Descartada,

    /// <summary>Too old, of another session, or about something that changed since: it can never be confirmed.</summary>
    Vencida,
}

/// <summary>A line of the card. <c>Quantidade</c>: null when the line is not a product, like a discount. <c>Detalhe</c>: options, note and promotion, in words. <c>ValorCentavos</c>: below zero for what leaves the bill.</summary>
public sealed record ItemDoCartao(int? Quantidade, string Nome, string? Detalhe, long ValorCentavos);

/// <summary>
/// What the person reads before confirming, written by the server from what it will do and never from the words of the model. <c>Comanda</c>: which one, in words. <c>TotalCentavos</c>: what the action adds.
/// <c>AntesCentavos</c> and <c>DepoisCentavos</c>: the bill, with the service fee. <c>Avisos</c>: what is worth knowing first. <c>Motivo</c>: the reason that will be
/// recorded, when the action asks for one.
/// </summary>
public sealed record CartaoDaAcao(string Titulo, string Comanda, IReadOnlyList<ItemDoCartao> Itens, long? TotalCentavos, long? AntesCentavos, long? DepoisCentavos, IReadOnlyList<string> Avisos, string? Motivo = null);

/// <summary>The pure rules of a card that waits for the person: no database, no clock of its own.</summary>
public static class RegrasDaProposta
{
    public static readonly TimeSpan Validade = TimeSpan.FromMinutes(5);

    /// <summary>The state as this session sees it now. <paramref name="deOnde"/>: the state of the card this one waits for, when it waits for one.</summary>
    public static EstadoDaProposta Estado(EstadoDaProposta gravado, bool daSessao, DateTimeOffset venceEm, DateTimeOffset agora, EstadoDaProposta? deOnde) =>
        gravado == EstadoDaProposta.Pendente && (!daSessao || agora >= venceEm || deOnde is EstadoDaProposta.Descartada or EstadoDaProposta.Vencida) ? EstadoDaProposta.Vencida : gravado;
}
