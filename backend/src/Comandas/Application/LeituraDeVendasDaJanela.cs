namespace Flow4Tech.Comandas.Application;

/// <summary>
/// One product sold in a window. <c>LiquidoCentavos</c> is what was charged after every discount (the ones of the whole comanda in proportion), without service fee or tip. <c>CustoCentavos</c> is the cost frozen
/// at launch; <c>CustoCompleto</c> is false when some line had no recipe or an incomplete one.
/// </summary>
public sealed record ProdutoVendidoNaJanela(Guid ProdutoId, string ProdutoNome, long Quantidade, long LiquidoCentavos, long CustoCentavos, bool CustoCompleto);

/// <summary><c>Comandas</c>: closed ones that launched something in the window (the only ones in <c>Produtos</c>); <c>ComandasAbertas</c>: the ones still open.</summary>
public sealed record VendasDaJanela(int Comandas, int ComandasAbertas, IReadOnlyList<ProdutoVendidoNaJanela> Produtos);

/// <summary>Port: what a unit LAUNCHED in a window, read from the comandas themselves (F4-0363). Runs inside a unit of work; RLS filters the organization and the unit comes from the session.</summary>
public interface ILeituraDeVendasDaJanela
{
    /// <summary>Lines sent in [<paramref name="desde"/>, <paramref name="ate"/>), whenever their comanda opened or closed. Cancelled lines, cancelled comandas, courtesies and gifts stay out, as in the sales reports.</summary>
    Task<VendasDaJanela> LerAsync(Guid organizationId, Guid unitId, DateTimeOffset desde, DateTimeOffset ate, CancellationToken cancellationToken);
}
