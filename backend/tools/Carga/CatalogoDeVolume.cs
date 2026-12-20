using System.Globalization;

namespace Flow4Tech.Carga;

internal sealed record CategoriaDaCasa(Guid Id, string Nome);

internal sealed record MesaDaCasa(Guid Id, string Identificacao);

/// <summary>A stock item. <see cref="CustoPorMilUnidades"/> is the cost in cents of 1,000 base units (1 kg, 1 L, 1,000 units): an integer, so no float ever reaches a stored amount.</summary>
internal sealed record InsumoDaCasa(Guid Id, string Nome, string Categoria, string UnidadeBase, long CustoPorMilUnidades);

internal sealed record LinhaDeFicha(int InsumoIndice, decimal Quantidade);

internal sealed record ProdutoDaCasa(Guid Id, string Codigo, string Nome, int CategoriaIndice, long PrecoCentavos, double Popularidade, IReadOnlyList<LinhaDeFicha> Ficha, long CustoCentavos)
{
    public bool TemFicha => Ficha.Count > 0;
}

/// <summary>The fixed part of a house (menu, tables, stock items, recipes). Everything, ids included, is a function of the seed and the house.</summary>
internal sealed record CatalogoDeVolume(OrganizacaoDeVolume Casa, Guid OrganizacaoId, Guid UnidadeId, IReadOnlyList<CategoriaDaCasa> Categorias, IReadOnlyList<ProdutoDaCasa> Produtos, IReadOnlyList<MesaDaCasa> Mesas, IReadOnlyList<InsumoDaCasa> Insumos)
{
    private static readonly DateTimeOffset Referencia = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static readonly (string Nome, double Parte, int De, int Ate, double Peso, string Singular)[] Tabela =
    [
        ("Cervejas", 0.20, 800, 1800, 9.0, "Cerveja"),
        ("Drinks", 0.12, 2000, 3400, 2.5, "Drink"),
        ("Refrigerantes e Aguas", 0.10, 500, 1000, 5.0, "Refrigerante"),
        ("Porcoes", 0.28, 2400, 5200, 2.0, "Porcao"),
        ("Pratos", 0.22, 3200, 6800, 1.0, "Prato"),
        ("Sobremesas", 0.08, 1600, 2800, 0.3, "Sobremesa"),
    ];

    private static readonly (string Unidade, int CustoDe, int CustoAte, int QtdDe, int QtdAte)[] Unidades =
    [
        ("g", 800, 6000, 30, 250),
        ("ml", 500, 4000, 30, 400),
        ("un", 50_000, 800_000, 1, 2),
    ];

    public static CatalogoDeVolume Gerar(PerfilDeVolume perfil, OrganizacaoDeVolume casa)
    {
        ArgumentNullException.ThrowIfNull(perfil);
        ArgumentNullException.ThrowIfNull(casa);
        var prng = Prng.Para(perfil.Semente, casa.Indice, -1);
        var organizacao = prng.ProximoGuid(Referencia);
        var unidade = prng.ProximoGuid(Referencia);

        var categorias = Tabela.Select(t => new CategoriaDaCasa(prng.ProximoGuid(Referencia), t.Nome)).ToList();
        var mesas = Enumerable.Range(1, casa.Mesas).Select(n => new MesaDaCasa(prng.ProximoGuid(Referencia), n.ToString(CultureInfo.InvariantCulture))).ToList();

        var insumos = new List<InsumoDaCasa>(casa.Insumos);
        for (var i = 0; i < casa.Insumos; i++)
        {
            var u = Unidades[prng.Ponderado([0.5, 0.3, 0.2])];
            insumos.Add(new InsumoDaCasa(
                prng.ProximoGuid(Referencia),
                string.Create(CultureInfo.InvariantCulture, $"Insumo {i + 1:0000}"),
                i % 3 == 0 ? "Bebidas" : i % 3 == 1 ? "Mercearia" : "Frios",
                u.Unidade,
                prng.Entre(u.CustoDe, u.CustoAte)));
        }

        var produtos = new List<ProdutoDaCasa>(casa.Produtos);
        for (var c = 0; c < Tabela.Length; c++)
        {
            var quantos = c == Tabela.Length - 1 ? casa.Produtos - produtos.Count : Math.Max(1, (int)Math.Round(casa.Produtos * Tabela[c].Parte));
            quantos = Math.Min(quantos, casa.Produtos - produtos.Count);
            for (var n = 0; n < quantos; n++)
            {
                var ficha = prng.ProximoDouble() < 0.8 ? NovaFicha(prng, insumos) : [];
                var custo = ficha.Sum(l => (long)Math.Round(l.Quantidade * insumos[l.InsumoIndice].CustoPorMilUnidades / 1000m, MidpointRounding.AwayFromZero));
                produtos.Add(new ProdutoDaCasa(
                    prng.ProximoGuid(Referencia),
                    string.Create(CultureInfo.InvariantCulture, $"P{produtos.Count + 1:000}"),
                    string.Create(CultureInfo.InvariantCulture, $"{Tabela[c].Singular} {n + 1:00}"),
                    c,
                    RoundToTen(prng.Entre(Tabela[c].De, Tabela[c].Ate)),
                    Tabela[c].Peso / Math.Pow(n + 1, 0.6),
                    ficha,
                    custo));
            }
        }

        return new CatalogoDeVolume(casa, organizacao, unidade, categorias, produtos, mesas, insumos);
    }

    private static long RoundToTen(int centavos) => (centavos / 10) * 10L;

    private static List<LinhaDeFicha> NovaFicha(Prng prng, List<InsumoDaCasa> insumos)
    {
        var linhas = new List<LinhaDeFicha>();
        var quantos = prng.Entre(1, 4);
        var usados = new HashSet<int>();
        while (linhas.Count < quantos && usados.Count < insumos.Count)
        {
            var indice = prng.Proximo(insumos.Count);
            if (!usados.Add(indice))
            {
                continue;
            }

            var u = Unidades.First(x => x.Unidade == insumos[indice].UnidadeBase);
            linhas.Add(new LinhaDeFicha(indice, prng.Entre(u.QtdDe, u.QtdAte)));
        }

        return linhas;
    }
}
