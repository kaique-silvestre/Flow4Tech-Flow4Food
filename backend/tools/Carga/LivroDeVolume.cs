using Flow4Tech.Estoque.Domain;

namespace Flow4Tech.Carga;

internal sealed record MovimentoDeVolume(Guid Id, int InsumoIndice, long Sequencia, string Tipo, decimal Quantidade, long ValorCentavos, long? ValorPagoCentavos, decimal SaldoQuantidade, long SaldoValorCentavos, string Motivo, string Chave, DateTimeOffset CriadoEm);

/// <summary>
/// The stock ledger of a house, built day by day from what the day sold: one exit per consumed item (<c>saida-venda</c>) and, when the balance would not cover it, one purchase entry first
/// (<c>entrada-compra</c>). Balances move with the product's own rule (<c>RegrasDeSaldo</c>), so a movement is exactly the difference between the balance before and after and the balance is the sum
/// of the movements. History is written as ONE exit per item and day (the day's total), not one per sold line: the balance is the same, the row count is the one the ledger holds in practice.
/// </summary>
internal sealed class LivroDeVolume(CatalogoDeVolume catalogo, int semente)
{
    private readonly Posicao[] _posicao = [.. Enumerable.Repeat(new Posicao(0, 0), catalogo.Insumos.Count)];
    private readonly long[] _sequencia = new long[catalogo.Insumos.Count];

    public IReadOnlyList<Posicao> Posicoes => _posicao;

    public IReadOnlyList<long> Sequencias => _sequencia;

    public List<MovimentoDeVolume> Avancar(int diaIndice, DateOnly dia, IReadOnlyDictionary<int, decimal> consumo)
    {
        ArgumentNullException.ThrowIfNull(consumo);
        var prng = Prng.Para(semente, catalogo.Casa.Indice, 100_000 + diaIndice);
        var movimentos = new List<MovimentoDeVolume>();
        var entrada = CurvaDeVolume.Instante(dia, 9);
        var saida = CurvaDeVolume.Instante(dia, 28.6);
        foreach (var (indice, quantidade) in consumo.OrderBy(p => p.Key))
        {
            var insumo = catalogo.Insumos[indice];
            if (_posicao[indice].Quantidade < quantidade)
            {
                var lote = Math.Max(quantidade * 14, insumo.UnidadeBase == "un" ? 50m : 5000m);
                var pago = (long)Math.Round(lote * insumo.CustoPorMilUnidades / 1000m, MidpointRounding.AwayFromZero);
                movimentos.Add(Mover(prng, dia, indice, "entrada-compra", RegrasDeSaldo.Entrar(_posicao[indice], lote, pago), pago, entrada, "e", "Reposicao de estoque"));
            }

            movimentos.Add(Mover(prng, dia, indice, "saida-venda", RegrasDeSaldo.Sair(_posicao[indice], quantidade), null, saida, "s", "Baixa das vendas do dia"));
        }

        return movimentos;
    }

    private MovimentoDeVolume Mover(Prng prng, DateOnly dia, int indice, string tipo, Posicao depois, long? pago, DateTimeOffset em, string marca, string motivo)
    {
        var antes = _posicao[indice];
        _posicao[indice] = depois;
        _sequencia[indice]++;
        return new MovimentoDeVolume(
            prng.ProximoGuid(em),
            indice,
            _sequencia[indice],
            tipo,
            depois.Quantidade - antes.Quantidade,
            depois.ValorCentavos - antes.ValorCentavos,
            pago,
            depois.Quantidade,
            depois.ValorCentavos,
            motivo,
            string.Create(System.Globalization.CultureInfo.InvariantCulture, $"carga-{dia:yyyyMMdd}-{indice:0000}-{marca}"),
            em);
    }
}
