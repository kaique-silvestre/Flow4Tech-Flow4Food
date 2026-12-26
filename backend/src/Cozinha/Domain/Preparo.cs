namespace Flow4Tech.Cozinha.Domain;

/// <summary>The step of an item. <see cref="Cancelado"/> comes from the comanda, <see cref="Recusado"/> from the station; the others are the way of a dish.</summary>
public enum EtapaDoItem
{
    Novo,

    EmPreparo,

    Pronto,

    Entregue,

    Recusado,

    Cancelado,
}

/// <summary>The steps as they are stored and sent to the clients.</summary>
public static class EtapaEmTexto
{
    private static readonly (EtapaDoItem Etapa, string Texto)[] Todas =
    [
        (EtapaDoItem.Novo, "novo"),
        (EtapaDoItem.EmPreparo, "em-preparo"),
        (EtapaDoItem.Pronto, "pronto"),
        (EtapaDoItem.Entregue, "entregue"),
        (EtapaDoItem.Recusado, "recusado"),
        (EtapaDoItem.Cancelado, "cancelado"),
    ];

    public static string Para(EtapaDoItem etapa) => Todas.Single(e => e.Etapa == etapa).Texto;

    public static EtapaDoItem De(string texto) => Tentar(texto) ?? throw new ArgumentOutOfRangeException(nameof(texto), texto, "Etapa desconhecida.");

    public static EtapaDoItem? Tentar(string? texto) => Todas.Where(e => e.Texto == texto).Select(e => (EtapaDoItem?)e.Etapa).SingleOrDefault();
}

/// <summary>The actions as they are stored.</summary>
public static class AcaoEmTexto
{
    private static readonly (AcaoDePreparo Acao, string Texto)[] Todas =
        [(AcaoDePreparo.Comecar, "comecar"), (AcaoDePreparo.Pronto, "pronto"), (AcaoDePreparo.Entregue, "entregue"), (AcaoDePreparo.Voltar, "voltar"), (AcaoDePreparo.Recusar, "recusar")];

    public static string Para(AcaoDePreparo acao) => Todas.Single(a => a.Acao == acao).Texto;

    public static AcaoDePreparo De(string texto) => Todas.Single(a => a.Texto == texto).Acao;
}

/// <summary>What the comanda says an item is, now. <paramref name="Desfeito"/>: cancelled because its whole round was undone.</summary>
public sealed record ItemPedido(Guid Id, Guid RodadaId, int Quantidade, string? Observacao, bool Cancelado, bool Desfeito);

/// <summary>What the kitchen holds of an item. <paramref name="RodadaId"/> is the round of its order (null: it does not pass by a station).</summary>
public sealed record ItemNaCozinha(Guid Id, Guid? RodadaId, Guid ComandaId, EtapaDoItem Etapa, int Quantidade, string? Observacao, bool Iniciado);

public enum AcaoNoItem
{
    /// <summary>Nothing about it changed.</summary>
    Nada,

    /// <summary>The kitchen does not have it yet and has to prepare it.</summary>
    Criar,

    /// <summary>Quantity or note changed.</summary>
    Atualizar,

    /// <summary>Cancelled after it was sent: it stays, struck through, until the station says it saw it.</summary>
    Cancelar,

    /// <summary>Its round was undone before anyone started it: it leaves the queue without a trace.</summary>
    Retirar,
}

/// <summary>
/// Pure rule that brings the kitchen up to date with a comanda. It compares states and never trusts the order of events, so a late, repeated or reordered event always ends in the same place.
/// </summary>
public static class ReconciliacaoDePreparo
{
    public static AcaoNoItem Decidir(ItemPedido pedido, ItemNaCozinha? naCozinha)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        if (naCozinha is null)
        {
            // Cancelled before the kitchen ever saw it: nothing to prepare and nothing to warn about.
            return pedido.Cancelado ? AcaoNoItem.Nada : AcaoNoItem.Criar;
        }

        if (pedido.Cancelado)
        {
            if (naCozinha.Etapa == EtapaDoItem.Cancelado)
            {
                return AcaoNoItem.Nada;
            }

            return pedido.Desfeito && naCozinha.Etapa == EtapaDoItem.Novo && !naCozinha.Iniciado ? AcaoNoItem.Retirar : AcaoNoItem.Cancelar;
        }

        return pedido.Quantidade != naCozinha.Quantidade || !string.Equals(pedido.Observacao, naCozinha.Observacao, StringComparison.Ordinal)
            ? AcaoNoItem.Atualizar
            : AcaoNoItem.Nada;
    }

    /// <summary>The item now belongs to another comanda or round (a transfer or a merge), whatever its step.</summary>
    public static bool MudouDeLugar(Guid comandaId, ItemPedido pedido, ItemNaCozinha naCozinha)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        ArgumentNullException.ThrowIfNull(naCozinha);
        return naCozinha.ComandaId != comandaId || (naCozinha.RodadaId is { } rodada && rodada != pedido.RodadaId);
    }
}
