namespace Flow4Tech.Carga;

internal sealed record LinhaDeVendasDoDia(DateOnly Dia, Guid Operador, string Metodo, int Pagamentos, long Aplicado, long Gorjeta);

internal sealed record LinhaDeItemVendido(Guid ItemId, Guid ComandaId, DateOnly Dia, Guid ProdutoId, string ProdutoNome, int Quantidade, long Receita, long? Custo, bool CustoCompleto);

/// <summary>
/// The read base (<c>relatorio_*</c>) rows of one generated day, derived from the facts with the same rules the report consumers apply to the events: every event falls on the operating day of the
/// instant it happened, the closing hour is the local hour of the closing. The checks then compare this against both the operational tables and the real rebuild from the outbox.
/// </summary>
internal static class Projecao
{
    public static IReadOnlyList<LinhaDeVendasDoDia> VendasDoDia(ContextoDeGeracao contexto, DiaGerado dia)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        ArgumentNullException.ThrowIfNull(dia);
        return [.. dia.Comandas.SelectMany(c => c.Pagamentos)
            .GroupBy(p => (Dia: CurvaDeVolume.DiaOperacional(p.Em), Operador: contexto.Pessoas.Caixas[p.CaixaIndice], p.Metodo))
            .Select(g => new LinhaDeVendasDoDia(g.Key.Dia, g.Key.Operador, g.Key.Metodo, g.Count(), g.Sum(p => p.Aplicado), g.Sum(p => p.Gorjeta)))];
    }

    public static IReadOnlyList<LinhaDeItemVendido> ItensVendidos(ContextoDeGeracao contexto, DiaGerado dia)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        ArgumentNullException.ThrowIfNull(dia);
        var produtos = contexto.Catalogo.Produtos;
        return [.. dia.Comandas.Where(c => c.Fechada).SelectMany(c => c.Rodadas.SelectMany(r => r.Itens).Where(i => !i.Cancelado).Select(i =>
        {
            var produto = produtos[i.ProdutoIndice];
            return new LinhaDeItemVendido(i.Id, c.Id, CurvaDeVolume.DiaOperacional(c.EncerradaEm), produto.Id, produto.Nome, i.Quantidade, i.Quantidade * produto.PrecoCentavos, produto.TemFicha ? i.Quantidade * produto.CustoCentavos : null, produto.TemFicha);
        }))];
    }
}
