namespace Flow4Tech.Legado;

/// <summary>Categories and products of the menu sheet (<c>tipo;codigo;nome;preco;categoria;grupo;minimo;maximo</c>).</summary>
internal static partial class Planejador
{
    private static readonly string[] ColunasDoCardapio = ["tipo", "codigo", "nome", "preco", "categoria", "grupo", "minimo", "maximo"];

    private static (Dictionary<long, string> Categorias, Dictionary<long, string> Produtos, Planilha Folha) Cardapio(Contexto c)
    {
        var d = c.Dados;
        var categorias = d.Categorias.ToDictionary(x => x.Id);
        var produtosAtivos = d.Produtos.Where(p => p.Ativo).ToList();
        var usadas = new HashSet<long>();
        foreach (var produto in produtosAtivos.Where(p => p.CategoriaId is not null))
        {
            for (var atual = produto.CategoriaId; atual is { } id && categorias.TryGetValue(id, out var cat) && usadas.Add(id); atual = cat.PaiId)
            {
            }
        }

        var dosInsumos = d.Insumos.Where(i => i.CategoriaId is not null).Select(i => i.CategoriaId!.Value).ToHashSet();
        foreach (var cat in d.Categorias.OrderBy(x => x.Id))
        {
            var item = c.Rotulos.Categoria(cat.Id, cat.Nome);
            if (Texto.Nome(cat.Nome, 1, 80, out var motivo) is null)
            {
                c.Recusar(Entidades.Categoria, cat.Id, item, motivo);
            }
            else if (!usadas.Contains(cat.Id) && !cat.Ativo)
            {
                c.Recusar(Entidades.Categoria, cat.Id, item, "inativa e sem produto ativo");
            }
            else if (!usadas.Contains(cat.Id) && dosInsumos.Contains(cat.Id))
            {
                c.Recusar(Entidades.Categoria, cat.Id, item, "usada só por insumos: o nome segue como categoria do insumo e não vira categoria do cardápio");
            }
            else if (!cat.Ativo)
            {
                c.Avisar(Entidades.Categoria, cat.Id, item, "inativa no antigo, enviada como ativa porque produtos ativos a usam");
            }
        }

        foreach (var grupo in d.Categorias.Where(x => !c.Recusado(Entidades.Categoria, x.Id)).GroupBy(x => Texto.Chave(x.Nome)).Where(g => g.Count() > 1))
        {
            var ids = string.Join(", ", grupo.Select(x => x.Id));
            foreach (var cat in grupo)
            {
                c.Recusar(Entidades.Categoria, cat.Id, c.Rotulos.Categoria(cat.Id, cat.Nome), $"nome repetido (ids {ids}): o cardápio novo não aceita duas categorias com o mesmo nome");
            }
        }

        bool mudou;
        do
        {
            mudou = false;
            foreach (var cat in d.Categorias.Where(x => x.PaiId is not null && !c.Recusado(Entidades.Categoria, x.Id)))
            {
                var pai = cat.PaiId!.Value;
                var motivo = pai == cat.Id ? "é pai dela mesma"
                    : !categorias.TryGetValue(pai, out var achado) ? $"categoria pai {pai} não existe"
                    : c.Recusado(Entidades.Categoria, pai) ? "a categoria pai está pendente"
                    : achado.PaiId is not null ? "o cardápio novo tem no máximo dois níveis e o pai já é subcategoria"
                    : null;
                if (motivo is not null)
                {
                    c.Recusar(Entidades.Categoria, cat.Id, c.Rotulos.Categoria(cat.Id, cat.Nome), motivo);
                    mudou = true;
                }
            }
        }
        while (mudou);

        var enviadas = d.Categorias.Where(x => !c.Recusado(Entidades.Categoria, x.Id)).ToDictionary(x => x.Id, x => c.Rotulos.Categoria(x.Id, x.Nome));
        var linhas = new List<IReadOnlyList<string[]>>();
        foreach (var cat in d.Categorias.Where(x => enviadas.ContainsKey(x.Id)).OrderBy(x => x.PaiId is null ? 0 : 1).ThenBy(x => x.Id))
        {
            linhas.Add([["categoria", string.Empty, enviadas[cat.Id], string.Empty, cat.PaiId is { } pai ? enviadas[pai] : string.Empty, string.Empty, string.Empty, string.Empty]]);
            c.Concluir(Entidades.Categoria, cat.Id, enviadas[cat.Id], null, null);
        }

        foreach (var cat in d.Categorias.Where(x => !enviadas.ContainsKey(x.Id)))
        {
            c.Concluir(Entidades.Categoria, cat.Id, c.Rotulos.Categoria(cat.Id, cat.Nome), null, null);
        }

        var produtos = new Dictionary<long, string>();
        foreach (var p in d.Produtos.OrderBy(x => x.Id))
        {
            var item = c.Rotulos.Produto(p.Id, p.Nome);
            long? centavos = null;
            if (!p.Ativo)
            {
                c.Recusar(Entidades.Produto, p.Id, item, "inativo", p.Preco is { } inativo ? Texto.Centavos(inativo) : null);
                c.Concluir(Entidades.Produto, p.Id, Codigo(p.Id), Texto.Centavos(p.Preco ?? 0m), null);
                continue;
            }

            if (p.Preco is { } preco)
            {
                centavos = Texto.Centavos(preco);
            }

            var motivos = new List<string>();
            if (Texto.Nome(p.Nome, 1, 120, out var motivoDoNome) is null)
            {
                motivos.Add(motivoDoNome);
            }

            if (p.Preco is null)
            {
                motivos.Add("sem preço");
            }
            else if (centavos is null or < 0 or > 100_000_000)
            {
                motivos.Add("preço negativo, acima de R$ 1.000.000,00 ou com mais de 2 casas");
            }

            if (p.CategoriaId is not { } categoriaId)
            {
                motivos.Add("sem categoria (o novo exige uma para o produto)");
            }
            else if (!enviadas.TryGetValue(categoriaId, out var rotuloDaCategoria))
            {
                motivos.Add(categorias.ContainsKey(categoriaId) ? "a categoria está pendente" : $"categoria {categoriaId} não existe");
            }

            if (motivos.Count > 0)
            {
                foreach (var m in motivos)
                {
                    c.Recusar(Entidades.Produto, p.Id, item, m, centavos);
                }

                c.Concluir(Entidades.Produto, p.Id, Codigo(p.Id), centavos, null);
                continue;
            }

            produtos[p.Id] = item;
            linhas.Add([["produto", Codigo(p.Id), item, Texto.Reais(centavos!.Value), enviadas[p.CategoriaId!.Value], string.Empty, string.Empty, string.Empty]]);
            c.Concluir(Entidades.Produto, p.Id, Codigo(p.Id), centavos, null);
        }

        return (enviadas, produtos, new Planilha("01-cardapio", ColunasDoCardapio, linhas));
    }

    /// <summary>The short code of a product in the new menu: "L" and the old id. The old system has no code, and the code is what the importer matches a product by, so it is also the key of the id mapping.</summary>
    internal static string Codigo(long id) => $"L{id}";
}
