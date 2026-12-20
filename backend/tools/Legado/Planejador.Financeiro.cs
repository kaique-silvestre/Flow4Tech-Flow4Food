namespace Flow4Tech.Legado;

/// <summary>Open commissions (<c>garcom;origem;valor;data</c>) and open bills to pay (<c>fornecedor;documento;vencimento;valor;categoria;descricao</c>).</summary>
internal static partial class Planejador
{
    private static readonly string[] ColunasDasComissoes = ["garcom", "origem", "valor", "data"];

    private static readonly string[] ColunasDasContas = ["fornecedor", "documento", "vencimento", "valor", "categoria", "descricao"];

    private static string Pessoa(GarcomAntigo g, Contexto c) => c.Rotulos.Pessoa("G" + g.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), g.Nome);

    private static Planilha Comissoes(Contexto c)
    {
        var d = c.Dados;
        var garcons = d.Garcons.ToDictionary(g => g.Id);
        var ambiguos = d.Garcons.GroupBy(g => Texto.Chave(g.Nome)).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
        var blocos = new List<IReadOnlyList<string[]>>();
        var candidatas = d.Comissoes.Where(x => !x.Pago).OrderBy(x => x.Id).ToList();
        var origemDe = (ComissaoAntiga x) => $"comanda legado {x.ComandaId}";
        var linhasPorComanda = d.Comissoes.GroupBy(x => x.ComandaId).ToDictionary(g => g.Key, g => g.Count());
        foreach (var x in candidatas)
        {
            var existe = garcons.TryGetValue(x.GarcomId, out var garcom);
            var pessoa = existe ? Pessoa(garcom!, c) : $"garçom {x.GarcomId}";
            var item = $"{pessoa} / {origemDe(x)}";
            var valor = Texto.Centavos(x.Valor);
            var motivos = new List<string>();
            if (!existe)
            {
                motivos.Add("o garçom não existe");
            }
            else if (Texto.Nome(garcom!.Nome, 2, 80, out var motivoDoNome) is null)
            {
                motivos.Add("garçom: " + motivoDoNome);
            }
            else if (ambiguos.Contains(Texto.Chave(garcom.Nome)))
            {
                motivos.Add("há dois garçons com o mesmo nome: o novo acha o colaborador pelo nome");
            }

            if (valor is null or < 1 or > 100_000_000)
            {
                motivos.Add("valor zero, negativo, acima de R$ 1.000.000,00 ou com mais de 2 casas");
            }

            var estadoDaComanda = Texto.Chave(x.ComandaStatus);
            if (estadoDaComanda == "CANCELADA")
            {
                motivos.Add($"a comanda {x.ComandaId} foi cancelada: o antigo não apaga a comissão, mas ela não é devida");
            }
            else if (estadoDaComanda is "ABERTA" or "REABERTA")
            {
                motivos.Add($"a comanda {x.ComandaId} está {(estadoDaComanda == "ABERTA" ? "aberta" : "reaberta")}: a comissão só vale quando ela fecha");
            }
            else if (estadoDaComanda != "FECHADA")
            {
                motivos.Add($"a comanda {x.ComandaId} tem status desconhecido: não se sabe se a comissão é devida");
            }
            else if (x.ComandaFechamento is null)
            {
                motivos.Add($"a comanda {x.ComandaId} está fechada sem data de fechamento");
            }

            if (linhasPorComanda[x.ComandaId] > 1)
            {
                motivos.Add($"a comanda {x.ComandaId} tem mais de uma linha de comissão (reaberta e fechada de novo, ou lançada duas vezes): o antigo não diz qual vale");
            }

            foreach (var m in motivos)
            {
                c.Recusar(Entidades.Comissao, x.Id, item, m, valor);
            }

            if (motivos.Count == 0)
            {
                if (!garcom!.Ativo)
                {
                    c.Avisar(Entidades.Comissao, x.Id, item, "o garçom está inativo no antigo: o colaborador do novo precisa estar ativo e com usuário para receber");
                }

                blocos.Add([[pessoa, origemDe(x), Texto.Reais(valor!.Value), Texto.Data(c.Regras.DiaOperacional(x.Criada))]]);
            }

            c.Concluir(Entidades.Comissao, x.Id, Texto.Chave(pessoa) + "|" + Texto.Chave(origemDe(x)), valor, null);
        }

        return new Planilha("04-comissoes", ColunasDasComissoes, blocos);
    }

    private static Planilha Contas(Contexto c)
    {
        var d = c.Dados;
        var fornecedores = d.Fornecedores.ToDictionary(f => f.Id);
        var compras = d.Compras.ToDictionary(x => x.Id);
        var candidatas = d.Contas.Where(x => Texto.Chave(x.Status) is not ("PAGO" or "CANCELADO")).OrderBy(x => x.Id).ToList();
        var linhas = new List<(ContaAntiga Conta, string Fornecedor, string? Documento, string? Descricao, long Valor)>();
        foreach (var x in candidatas)
        {
            var valor = Texto.Centavos(x.Valor);
            var fornecedor = x.FornecedorId is { } fid && fornecedores.TryGetValue(fid, out var f) ? f : null;
            var item = fornecedor is null ? $"conta {x.Id}" : $"{c.Rotulos.Fornecedor(fornecedor.Id, fornecedor.Nome)} / {Texto.Data(x.Vencimento)}";
            var motivos = new List<string>();
            if (Texto.Chave(x.Status) is not ("PENDENTE" or "VENCIDO"))
            {
                motivos.Add(c.Rotulos.Anonimo ? "situação desconhecida" : $"situação \"{x.Status.Trim()}\" desconhecida (só pendente e vencido entram)");
            }

            if (fornecedor is null)
            {
                motivos.Add("sem fornecedor: o importador exige o nome do fornecedor");
            }
            else if (Texto.Nome(fornecedor.Nome, 2, 80, out var motivoDoNome) is null)
            {
                motivos.Add("fornecedor: " + motivoDoNome);
            }

            if (valor is null or < 1 or > 100_000_000)
            {
                motivos.Add("valor zero, negativo, acima de R$ 1.000.000,00 ou com mais de 2 casas");
            }

            if (x.Vencimento < c.Regras.Hoje.AddYears(-10) || x.Vencimento > c.Regras.Hoje.AddYears(5))
            {
                motivos.Add("vencimento fora da janela do importador (10 anos para trás, 5 para frente)");
            }

            string? documento = null;
            if (x.CompraId is { } compraId && compras.TryGetValue(compraId, out var compra) && !string.IsNullOrWhiteSpace(compra.Nota))
            {
                documento = Texto.Opcional(compra.Nota, 40, out var documentoOk);
                if (!documentoOk)
                {
                    c.Avisar(Entidades.Conta, x.Id, item, "número da nota não cabe no novo (40 letras), não enviado");
                }
                else
                {
                    documento = c.Rotulos.Documento(x.Id, documento);
                }
            }

            var descricao = Texto.Opcional(x.Observacao, 120, out var descricaoOk);
            if (!descricaoOk)
            {
                c.Avisar(Entidades.Conta, x.Id, item, "observação não cabe no novo (120 letras, sem controle), não enviada");
            }

            foreach (var m in motivos)
            {
                c.Recusar(Entidades.Conta, x.Id, item, m, valor);
            }

            if (motivos.Count == 0)
            {
                linhas.Add((x, c.Rotulos.Fornecedor(fornecedor!.Id, fornecedor.Nome), documento, c.Rotulos.Livre(descricao), valor!.Value));
            }
        }

        foreach (var grupo in linhas.GroupBy(l => ChaveDaConta(l.Fornecedor, l.Documento, l.Conta.Vencimento)).Where(g => g.Count() > 1))
        {
            var ids = string.Join(", ", grupo.Select(l => l.Conta.Id));
            foreach (var l in grupo)
            {
                c.Recusar(Entidades.Conta, l.Conta.Id, $"{l.Fornecedor} / {Texto.Data(l.Conta.Vencimento)}", $"mesmo fornecedor, documento e vencimento em mais de uma conta (ids {ids}): o importador as tomaria por uma só", Texto.Centavos(l.Conta.Valor));
            }
        }

        var blocos = new List<IReadOnlyList<string[]>>();
        foreach (var x in candidatas)
        {
            var valor = Texto.Centavos(x.Valor);
            var linha = linhas.FirstOrDefault(l => l.Conta.Id == x.Id);
            if (linha.Conta is not null && !c.Recusado(Entidades.Conta, x.Id))
            {
                blocos.Add([[linha.Fornecedor, linha.Documento ?? string.Empty, Texto.Data(x.Vencimento), Texto.Reais(linha.Valor), string.Empty, linha.Descricao ?? string.Empty]]);
                c.Concluir(Entidades.Conta, x.Id, ChaveDaConta(linha.Fornecedor, linha.Documento, x.Vencimento), valor, null);
            }
            else
            {
                c.Concluir(Entidades.Conta, x.Id, $"conta {x.Id}", valor, null);
            }
        }

        return new Planilha("05-contas-a-pagar", ColunasDasContas, blocos);
    }

    /// <summary>The natural key the importer uses for a bill: supplier, document and due date.</summary>
    internal static string ChaveDaConta(string fornecedor, string? documento, DateOnly vencimento) =>
        Texto.Chave(fornecedor) + "|" + Texto.Chave(documento) + "|" + vencimento.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
}
