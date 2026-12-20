namespace Flow4Tech.Legado;

/// <summary>Stock supplies, suppliers and opening balances of the stock sheet, and the recipes sheet.</summary>
internal static partial class Planejador
{
    private static readonly string[] ColunasDoEstoque = ["tipo", "nome", "categoria", "unidade", "codigo_de_barras", "cnpj", "contato", "telefone", "email", "quantidade", "medida", "valor_total"];

    private static readonly string[] ColunasDasFichas = ["produto", "insumo", "quantidade", "unidade"];

    /// <summary>What the old unit becomes and how a quantity converts: the sent supplies, by old id.</summary>
    internal sealed record InsumoEnviado(string Rotulo, string Base, decimal Fator);

    private static (Dictionary<long, InsumoEnviado> Insumos, Planilha Folha) Estoque(Contexto c)
    {
        var d = c.Dados;
        var categorias = d.Categorias.ToDictionary(x => x.Id);
        var barrasUsadas = d.Insumos.Where(i => i.Ativo && ValidaBarras(i.Ean)).GroupBy(i => i.Ean!.Trim()).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
        foreach (var i in d.Insumos.OrderBy(x => x.Id))
        {
            var item = c.Rotulos.Insumo(i.Id, i.Nome);
            if (!i.Ativo)
            {
                c.Recusar(Entidades.Insumo, i.Id, item, "inativo");
                continue;
            }

            if (Texto.Nome(i.Nome, 2, 80, out var motivoDoNome) is null)
            {
                c.Recusar(Entidades.Insumo, i.Id, item, motivoDoNome);
            }

            if (string.IsNullOrWhiteSpace(i.Unidade))
            {
                c.Recusar(Entidades.Insumo, i.Id, item, "sem unidade");
            }
            else if (Texto.Unidade(i.Unidade) is null)
            {
                c.Recusar(Entidades.Insumo, i.Id, item, c.Rotulos.Anonimo ? "unidade que o novo sistema não tem (un, g, ml)" : $"unidade \"{i.Unidade.Trim()}\" que o novo sistema não tem (un, g, ml)");
            }

            if (i.CategoriaId is not { } categoriaId)
            {
                c.Recusar(Entidades.Insumo, i.Id, item, "sem categoria (o novo exige uma para o insumo)");
            }
            else if (!categorias.TryGetValue(categoriaId, out var categoria))
            {
                c.Recusar(Entidades.Insumo, i.Id, item, $"categoria {categoriaId} não existe");
            }
            else if (Texto.Nome(categoria.Nome, 1, 60, out var motivoDaCategoria) is null)
            {
                c.Recusar(Entidades.Insumo, i.Id, item, "categoria do insumo: " + motivoDaCategoria);
            }
        }

        foreach (var grupo in d.Insumos.Where(i => !c.Recusado(Entidades.Insumo, i.Id)).GroupBy(i => Texto.Chave(i.Nome)).Where(g => g.Count() > 1))
        {
            var ids = string.Join(", ", grupo.Select(i => i.Id));
            foreach (var i in grupo)
            {
                c.Recusar(Entidades.Insumo, i.Id, c.Rotulos.Insumo(i.Id, i.Nome), $"nome repetido (ids {ids}): o novo acha o insumo pelo nome");
            }
        }

        var enviados = new Dictionary<long, InsumoEnviado>();
        var blocos = new List<IReadOnlyList<string[]>>();
        foreach (var i in d.Insumos.OrderBy(x => x.Id))
        {
            var item = c.Rotulos.Insumo(i.Id, i.Nome);
            if (c.Recusado(Entidades.Insumo, i.Id))
            {
                c.Concluir(Entidades.Insumo, i.Id, item, null, null);
                continue;
            }

            var (novaBase, fator) = Texto.Unidade(i.Unidade)!.Value;
            enviados[i.Id] = new InsumoEnviado(item, novaBase, fator);
            if (fator != 1m)
            {
                c.Conversoes.Add($"insumo {item}: unidade {(c.Rotulos.Anonimo ? "antiga" : i.Unidade!.Trim())} vira {novaBase} (quantidades e fichas x{Texto.Numero(fator)}; o valor em reais não muda)");
            }

            string? barras = null;
            if (!string.IsNullOrWhiteSpace(i.Ean))
            {
                if (!ValidaBarras(i.Ean))
                {
                    c.Avisar(Entidades.Insumo, i.Id, item, "código de barras fora do formato (8 a 14 números), não enviado");
                }
                else if (barrasUsadas.Contains(i.Ean.Trim()))
                {
                    c.Avisar(Entidades.Insumo, i.Id, item, "código de barras repetido em outro insumo, não enviado");
                }
                else
                {
                    barras = c.Rotulos.Livre(i.Ean.Trim());
                }
            }

            if (i.SaldoDoUltimoMovimento is { } ultimo && ultimo != i.Estoque)
            {
                c.Avisar(Entidades.Insumo, i.Id, item, $"estoque atual {Texto.Numero(i.Estoque)} difere do saldo do último movimento ({Texto.Numero(ultimo)}): confira a contagem");
            }

            if (i.Reservado != 0)
            {
                c.Avisar(Entidades.Insumo, i.Id, item, $"estoque reservado {Texto.Numero(i.Reservado)} no antigo: deveria ser zero na virada (comandas abertas seguram estoque); feche as comandas antes");
            }

            var categoriaDoInsumo = categorias[i.CategoriaId!.Value];
            blocos.Add([["insumo", item, c.Rotulos.Categoria(categoriaDoInsumo.Id, categoriaDoInsumo.Nome), novaBase, barras ?? string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty]]);
            c.Concluir(Entidades.Insumo, i.Id, item, null, null);
        }

        blocos.AddRange(Fornecedores(c));
        blocos.AddRange(Saldos(c, enviados));
        return (enviados, new Planilha("02-estoque", ColunasDoEstoque, blocos));
    }

    private static bool ValidaBarras(string? ean) => ean?.Trim() is { Length: >= 8 and <= 14 } texto && texto.All(char.IsAsciiDigit);

    private static List<IReadOnlyList<string[]>> Fornecedores(Contexto c)
    {
        var d = c.Dados;
        foreach (var f in d.Fornecedores.OrderBy(x => x.Id))
        {
            var item = c.Rotulos.Fornecedor(f.Id, f.Nome);
            if (!f.Ativo)
            {
                c.Recusar(Entidades.Fornecedor, f.Id, item, "inativo");
            }
            else if (Texto.Nome(f.Nome, 2, 80, out var motivo) is null)
            {
                c.Recusar(Entidades.Fornecedor, f.Id, item, motivo);
            }
        }

        foreach (var grupo in d.Fornecedores.Where(f => !c.Recusado(Entidades.Fornecedor, f.Id)).GroupBy(f => Texto.Chave(f.Nome)).Where(g => g.Count() > 1))
        {
            var ids = string.Join(", ", grupo.Select(f => f.Id));
            foreach (var f in grupo)
            {
                c.Recusar(Entidades.Fornecedor, f.Id, c.Rotulos.Fornecedor(f.Id, f.Nome), $"nome repetido (ids {ids}): o novo acha o fornecedor pelo nome");
            }
        }

        var blocos = new List<IReadOnlyList<string[]>>();
        foreach (var f in d.Fornecedores.OrderBy(x => x.Id))
        {
            var item = c.Rotulos.Fornecedor(f.Id, f.Nome);
            if (!c.Recusado(Entidades.Fornecedor, f.Id))
            {
                string? cnpj = null;
                if (!string.IsNullOrWhiteSpace(f.Cnpj))
                {
                    cnpj = Texto.Cnpj(f.Cnpj);
                    if (cnpj is null)
                    {
                        c.Avisar(Entidades.Fornecedor, f.Id, item, "CNPJ inválido, não enviado");
                    }
                }

                var telefone = Texto.Opcional(f.Telefone, 30, out var telefoneOk);
                var email = Texto.Opcional(f.Email, 120, out var emailOk);
                if (!telefoneOk)
                {
                    c.Avisar(Entidades.Fornecedor, f.Id, item, "telefone não cabe no novo (30 letras), não enviado");
                }

                if (!emailOk)
                {
                    c.Avisar(Entidades.Fornecedor, f.Id, item, "e-mail não cabe no novo (120 letras), não enviado");
                }

                blocos.Add([["fornecedor", item, string.Empty, string.Empty, string.Empty, c.Rotulos.Livre(cnpj) ?? string.Empty, string.Empty, c.Rotulos.Livre(telefoneOk ? telefone : null) ?? string.Empty, c.Rotulos.Livre(emailOk ? email : null) ?? string.Empty, string.Empty, string.Empty, string.Empty]]);
            }

            c.Concluir(Entidades.Fornecedor, f.Id, item, null, null);
        }

        return blocos;
    }

    private static List<IReadOnlyList<string[]>> Saldos(Contexto c, Dictionary<long, InsumoEnviado> enviados)
    {
        var blocos = new List<IReadOnlyList<string[]>>();
        foreach (var i in c.Dados.Insumos.Where(x => x.Estoque != 0).OrderBy(x => x.Id))
        {
            var item = c.Rotulos.Insumo(i.Id, i.Nome);
            var exato = i.CustoMedio is { } custo ? i.Estoque * custo : (decimal?)null;
            var valor = exato is { } e ? Texto.CentavosArredondados(e) : null;
            if (!enviados.TryGetValue(i.Id, out var insumo))
            {
                c.Recusar(Entidades.Saldo, i.Id, item, "o insumo não foi enviado", valor);
                c.Concluir(Entidades.Saldo, i.Id, item, valor, null);
                continue;
            }

            var naBase = i.Estoque * insumo.Fator;
            var motivos = new List<string>();
            if (i.Estoque < 0)
            {
                motivos.Add($"estoque negativo ({Texto.Numero(i.Estoque)})");
            }

            if (i.CustoMedio is null)
            {
                motivos.Add("sem custo médio: o valor do saldo inicial não pode ser inventado");
            }
            else if (valor is null or < 0 or > 1_000_000_000)
            {
                motivos.Add("valor do saldo fora do limite do importador");
            }

            if (i.Estoque > 0 && (naBase > 1_000_000m || decimal.Round(naBase, 3) != naBase))
            {
                motivos.Add($"quantidade {Texto.Numero(naBase)} {insumo.Base} passa de 1.000.000 ou tem mais de 3 casas: nada é arredondado");
            }

            if (motivos.Count > 0)
            {
                foreach (var m in motivos)
                {
                    c.Recusar(Entidades.Saldo, i.Id, item, m, valor);
                }
            }
            else
            {
                if (valor!.Value != exato * 100m)
                {
                    c.Arredondamentos.Add(new Arredondamento(Entidades.Saldo, i.Id, item, exato!.Value, valor.Value / 100m));
                }

                blocos.Add([["saldo", item, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, Texto.Numero(naBase), string.Empty, Texto.Reais(valor!.Value)]]);
            }

            c.Concluir(Entidades.Saldo, i.Id, item, valor, i.Estoque > 0 ? naBase : null);
        }

        return blocos;
    }

    private static Planilha Fichas(Contexto c, Dictionary<long, string> produtos, Dictionary<long, InsumoEnviado> insumos)
    {
        var d = c.Dados;
        var produtoPorId = d.Produtos.ToDictionary(p => p.Id);
        var nomesRepetidos = produtos.Keys.Select(id => Texto.Chave(produtoPorId[id].Nome)).GroupBy(k => k).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
        var blocos = new List<IReadOnlyList<string[]>>();
        foreach (var grupo in d.Fichas.GroupBy(f => f.ProdutoId).OrderBy(g => g.Key))
        {
            var produtoId = grupo.Key;
            var existe = produtoPorId.TryGetValue(produtoId, out var produto);
            var item = existe ? c.Rotulos.Produto(produtoId, produto!.Nome) : $"produto {produtoId}";
            var motivos = new List<string>();
            if (!existe)
            {
                motivos.Add("o produto não existe");
            }
            else if (!produtos.ContainsKey(produtoId))
            {
                motivos.Add("o produto não foi enviado (veja a pendência do produto)");
            }
            else if (nomesRepetidos.Contains(Texto.Chave(produto!.Nome)))
            {
                motivos.Add("há outro produto enviado com o mesmo nome: a planilha de fichas acha o produto pelo nome");
            }

            var linhas = new List<string[]>();
            decimal total = 0;
            var vistos = new HashSet<long>();
            foreach (var linha in grupo.OrderBy(l => l.Id))
            {
                if (!insumos.TryGetValue(linha.InsumoId, out var insumo))
                {
                    var rotulo = d.Insumos.FirstOrDefault(i => i.Id == linha.InsumoId) is { } achado ? c.Rotulos.Insumo(achado.Id, achado.Nome) : $"insumo {linha.InsumoId}";
                    motivos.Add($"{rotulo} não foi enviado (inativo, pendente ou inexistente): uma ficha parcial mudaria o custo do prato");
                    continue;
                }

                if (!vistos.Add(linha.InsumoId))
                {
                    motivos.Add($"{insumo.Rotulo} aparece duas vezes: some as quantidades antes");
                    continue;
                }

                var naBase = linha.Quantidade * insumo.Fator;
                if (linha.Quantidade <= 0)
                {
                    motivos.Add($"quantidade de {insumo.Rotulo} não é maior que zero");
                }
                else if (naBase > 1_000_000m || decimal.Round(naBase, 3) != naBase)
                {
                    motivos.Add($"quantidade de {insumo.Rotulo} ({Texto.Numero(naBase)} {insumo.Base}) passa de 1.000.000 ou tem mais de 3 casas: nada é arredondado");
                }
                else
                {
                    linhas.Add([item, insumo.Rotulo, Texto.Numero(naBase), insumo.Base]);
                    total += naBase;
                }
            }

            if (motivos.Count == 0 && grupo.Count() > 50)
            {
                motivos.Add($"{grupo.Count()} linhas: uma ficha tem no máximo 50 insumos");
            }

            foreach (var m in motivos)
            {
                c.Recusar(Entidades.Ficha, produtoId, item, m);
            }

            if (motivos.Count == 0)
            {
                blocos.Add(linhas);
            }

            c.Concluir(Entidades.Ficha, produtoId, item, grupo.Count(), total);
        }

        return new Planilha("03-fichas", ColunasDasFichas, blocos);
    }
}
