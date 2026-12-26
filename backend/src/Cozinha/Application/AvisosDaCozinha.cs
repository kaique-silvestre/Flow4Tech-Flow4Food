using Flow4Tech.Comandas.Application;
using Flow4Tech.Cozinha.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Notificacoes.Application;

namespace Flow4Tech.Cozinha.Application;

/// <summary>
/// What the waiter of a comanda is told: an order is ready (a Notice), an item was refused (an Action). It compares the orders before and after a change, whoever made it, so each notice stands exactly while
/// its fact does: delivered, taken back, cancelled or moved to another comanda, it leaves the center. The waiter is read at the moment of the notice.
/// </summary>
public sealed class AvisosDaCozinha(IAvisos avisos, ILeituraParaPreparo comandas)
{
    /// <summary>Joins the unit of work in progress. <paramref name="antes"/> and <paramref name="depois"/> hold the same orders, except the ones that did not exist before.</summary>
    public async Task AtualizarAsync(OrganizationContext organization, IReadOnlyList<PedidoNaFila> antes, IReadOnlyList<PedidoNaFila> depois, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        ArgumentNullException.ThrowIfNull(antes);
        ArgumentNullException.ThrowIfNull(depois);
        var (havia, ha) = (Fatos(antes), Fatos(depois));
        foreach (var fato in havia.Where(f => !ha.Contains(f)))
        {
            await avisos.EncerrarAsync(organization, fato.Tipo, fato.Chave, cancellationToken);
        }

        var novos = ha.Where(f => !havia.Contains(f)).ToList();
        if (novos.Count == 0)
        {
            return;
        }

        var nomes = (await comandas.IdentificarAsync(organization.OrganizationId, organization.UnitId, [.. novos.Select(f => f.ComandaId).Distinct()], cancellationToken)).ToDictionary(c => c.Id);
        foreach (var fato in novos.Where(f => nomes.ContainsKey(f.ComandaId)))
        {
            var comanda = nomes[fato.ComandaId];
            var titulo = fato.Tipo == TiposDoAviso.PedidoPronto ? "Pedido pronto" : "Item recusado na cozinha";
            var pedido = new PedidoDeAviso(
                fato.Tipo,
                fato.Chave,
                organization.UnitId,
                $"{titulo}: comanda {comanda.Numero}",
                Cortar($"{comanda.MesaIdentificacao ?? comanda.Identificacao}. {fato.Texto}"),
                $"/salao/comanda/{comanda.Id:D}",
                comanda.GarcomId,
                PodeRepetir: true);
            await avisos.PublicarAsync(organization, pedido, cancellationToken);
        }
    }

    private static List<Fato> Fatos(IReadOnlyList<PedidoNaFila> pedidos) =>
    [
        .. pedidos.Where(p => CicloDoItem.Menor(p.Itens.Select(i => i.Etapa)) == EtapaDoItem.Pronto)
            .Select(p => new Fato(TiposDoAviso.PedidoPronto, $"pedido-de-preparo:{p.Id:D}", p.ComandaId, string.Join(", ", p.Itens.Where(i => i.Etapa == EtapaDoItem.Pronto).Select(Nome)))),
        .. pedidos.SelectMany(p => p.Itens.Where(i => i.Recusa is not null)
            .Select(i => new Fato(TiposDoAviso.ItemRecusado, $"item-de-preparo:{i.ItemId:D}", p.ComandaId, $"{Nome(i)}: {Motivo(i.Recusa!)}."))),
    ];

    private static string Nome(ItemNaFila i) => $"{i.Quantidade}x {i.ProdutoNome}";

    private static string Motivo(Recusa r) => (r.Motivo, r.Texto) switch
    {
        (Recusa.Acabou, null) => "acabou",
        (Recusa.Acabou, { } texto) => $"acabou, {texto}",
        (Recusa.Problema, null) => "problema no preparo",
        (Recusa.Problema, { } texto) => $"problema no preparo, {texto}",
        (_, var texto) => texto!,
    };

    private static string Cortar(string texto) => texto.Length <= 500 ? texto : texto[..497] + "...";

    /// <summary>Two facts are the same when they are about the same thing on the same comanda; what they say may have changed.</summary>
    private sealed record Fato(string Tipo, string Chave, Guid ComandaId, string Texto)
    {
        public bool Equals(Fato? other) => other is not null && Tipo == other.Tipo && Chave == other.Chave && ComandaId == other.ComandaId;

        public override int GetHashCode() => HashCode.Combine(Tipo, Chave, ComandaId);
    }
}
