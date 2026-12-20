using System.Globalization;

namespace Flow4Tech.Legado;

/// <summary>The summarized history (<c>dia;tipo;nome;quantidade;valor</c>): one total per operating day and, per view (product, method, waiter), the rows that add up to it to the cent.</summary>
internal static partial class Planejador
{
    private static readonly string[] ColunasDoHistorico = ["dia", "tipo", "nome", "quantidade", "valor"];

    /// <summary>The id the reconciliation uses for a day: yyyyMMdd.</summary>
    internal static long IdDoDia(DateOnly dia) => (dia.Year * 10_000L) + (dia.Month * 100L) + dia.Day;

    private sealed record LinhaDaVisao(string Nome, string Chave, long Quantidade, long Valor);

    private sealed record Visao(string Tipo, List<LinhaDaVisao> Linhas, string? Omitida);

    private static Planilha Historico(Contexto c)
    {
        var d = c.Dados;
        var incluidas = new List<(ComandaAntiga Comanda, long Total, DateOnly Dia)>();
        foreach (var comanda in d.Comandas.OrderBy(x => x.Id))
        {
            var estado = Texto.Chave(comanda.Status);
            var item = $"comanda {comanda.Id}";
            if (estado is "ABERTA" or "REABERTA")
            {
                c.Recusar("comanda", comanda.Id, item, "comanda aberta no antigo: feche ou cancele antes da virada (comandas abertas não migram)");
            }
            else if (estado != "FECHADA" && estado != "CANCELADA")
            {
                c.Recusar("comanda", comanda.Id, item, $"status desconhecido ({(c.Rotulos.Anonimo ? "oculto" : comanda.Status.Trim())}): o novo não sabe o que fazer com ele; decida antes da virada");
            }
            else if (estado == "FECHADA")
            {
                var centavos = comanda.Total is { } valor ? Texto.Centavos(valor) : null;
                if (comanda.Total is null || comanda.Fechamento is not { } fechamento)
                {
                    c.Recusar("comanda", comanda.Id, item, "fechada sem total ou sem data de fechamento: fica fora do histórico");
                }
                else if (centavos is null or < 0)
                {
                    c.Recusar("comanda", comanda.Id, item, "total negativo ou com mais de 2 casas: fica fora do histórico");
                }
                else
                {
                    try
                    {
                        incluidas.Add((comanda, centavos.Value, c.Regras.DiaOperacional(fechamento)));
                    }
                    catch (ArgumentException)
                    {
                        c.Recusar("comanda", comanda.Id, item, "data de fechamento inválida no fuso do banco: fica fora do histórico");
                    }
                }
            }
        }

        foreach (var grupo in d.Comandas.GroupBy(x => EstadoConhecido(x.Status)).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var destino = grupo.Key switch
            {
                "FECHADA" => "historico",
                "CANCELADA" => "nao-migrado (declarada por contagem e soma)",
                "DESCONHECIDO" => "pendencia (status desconhecido)",
                _ => "pendencia (comanda aberta)",
            };
            c.ComandasPorStatus.Add(new ComandasDoStatus(grupo.Key, grupo.Count(), (long)(grupo.Sum(x => x.Total ?? 0m) * 100m), destino));
        }

        if (d.CaixasAbertos > 0)
        {
            c.Recusar("caixa", 0, "caixa", $"{d.CaixasAbertos} sessão(ões) de caixa aberta(s) no antigo: feche antes da virada");
        }

        var produtos = d.Produtos.ToDictionary(p => p.Id);
        var metodos = d.Metodos.ToDictionary(m => m.Id);
        var garcons = d.Garcons.ToDictionary(g => g.Id);
        var itensPorComanda = d.Itens.ToLookup(i => i.ComandaId);
        var pagamentosPorComanda = d.Pagamentos.ToLookup(p => p.ComandaId);
        var blocos = new List<IReadOnlyList<string[]>>();
        foreach (var dia in incluidas.GroupBy(x => x.Dia).OrderBy(g => g.Key))
        {
            var id = IdDoDia(dia.Key);
            var rotulo = Texto.Data(dia.Key);
            var total = dia.Sum(x => x.Total);
            var comandas = dia.Select(x => x.Comanda).ToList();
            if (dia.Key >= c.Regras.Hoje)
            {
                c.Recusar(Entidades.Dia, id, rotulo, "o dia ainda não terminou: importe só dias anteriores a hoje", total);
            }
            else if (total > 100_000_000)
            {
                c.Recusar(Entidades.Dia, id, rotulo, "total do dia acima de R$ 1.000.000,00 (limite do importador)", total);
            }

            if (c.Recusado(Entidades.Dia, id))
            {
                c.Concluir(Entidades.Dia, id, rotulo, total, null);
                continue;
            }

            var pagoNoDia = comandas.Sum(x => pagamentosPorComanda[x.Id].Sum(p => Texto.Centavos(p.Valor) ?? 0));
            c.PagamentosPorDia.Add(new PagamentosDoDia(dia.Key, total, pagoNoDia));
            var visoes = new List<Visao>
            {
                PorGarcom(comandas, garcons, c),
                PorMetodo(comandas, pagamentosPorComanda, metodos, c),
                PorProduto(comandas, itensPorComanda, produtos, c),
            };
            var entram = new List<Visao>();
            foreach (var visao in visoes)
            {
                var soma = visao.Linhas.Sum(l => l.Valor);
                var motivo = visao.Omitida ?? (soma != total ? $"a soma ({Texto.Reais(soma)}) não fecha com o total do dia ({Texto.Reais(total)}): diferença de {Texto.Reais(total - soma)}, nada foi ajustado. Causas: {Causas(visao.Tipo, comandas, itensPorComanda, pagamentosPorComanda)}" : null);
                if (motivo is not null)
                {
                    c.Avisar(Entidades.Dia, id, rotulo, $"visão por {visao.Tipo} fora do arquivo: {motivo}");
                    continue;
                }

                entram.Add(visao);
            }

            // A day travels whole in one file: when its views do not fit the row limit, the largest views stay out (the day total always goes).
            while (entram.Count > 0 && 1 + entram.Sum(v => v.Linhas.Count) > c.Regras.MaximoDeLinhas)
            {
                var maior = entram.MaxBy(v => v.Linhas.Count)!;
                _ = entram.Remove(maior);
                c.Avisar(Entidades.Dia, id, rotulo, $"visão por {maior.Tipo} fora do arquivo: o dia teria mais de {c.Regras.MaximoDeLinhas} linhas (limite do importador)");
            }

            var linhas = new List<string[]> { new[] { rotulo, "dia", string.Empty, comandas.Count.ToString(CultureInfo.InvariantCulture), Texto.Reais(total) } };
            foreach (var visao in entram)
            {
                linhas.AddRange(visao.Linhas.Select(l => new[] { rotulo, visao.Tipo, l.Nome, (l.Quantidade < 0) ? string.Empty : l.Quantidade.ToString(CultureInfo.InvariantCulture), Texto.Reais(l.Valor) }));
            }

            blocos.Add(linhas);
            c.Concluir(Entidades.Dia, id, rotulo, total, linhas.Count - 1);
        }

        return new Planilha("06-historico", ColunasDoHistorico, blocos);
    }

    private static Visao PorGarcom(List<ComandaAntiga> comandas, Dictionary<long, GarcomAntigo> garcons, Contexto c)
    {
        var linhas = new List<LinhaDaVisao>();
        foreach (var grupo in comandas.GroupBy(x => x.GarcomId).OrderBy(g => g.Key))
        {
            if (!garcons.TryGetValue(grupo.Key, out var garcom))
            {
                return new Visao("garcom", [], $"o garçom {grupo.Key} não existe neste cliente ({ComandasTexto(grupo.Select(x => x.Id))})");
            }

            if (Texto.Nome(garcom.Nome, 1, 120, out var motivo) is null)
            {
                return new Visao("garcom", [], $"garçom {grupo.Key}: {motivo} ({ComandasTexto(grupo.Select(x => x.Id))})");
            }

            linhas.Add(new LinhaDaVisao(Pessoa(garcom, c), Texto.Chave(garcom.Nome), grupo.Count(), grupo.Sum(x => Texto.Centavos(x.Total!.Value)!.Value)));
        }

        return Repetidos("garcom", linhas);
    }

    private static Visao PorMetodo(List<ComandaAntiga> comandas, ILookup<long, PagamentoAntigo> pagamentos, Dictionary<long, MetodoAntigo> metodos, Contexto c)
    {
        var linhas = new List<LinhaDaVisao>();
        foreach (var grupo in comandas.SelectMany(x => pagamentos[x.Id]).GroupBy(p => p.MetodoId).OrderBy(g => g.Key))
        {
            if (!metodos.TryGetValue(grupo.Key, out var metodo))
            {
                return new Visao("metodo", [], $"o método {grupo.Key} não existe neste cliente ({ComandasTexto(grupo.Select(p => p.ComandaId))})");
            }

            if (Texto.Nome(metodo.Nome, 1, 120, out var motivo) is null)
            {
                return new Visao("metodo", [], $"método {grupo.Key}: {motivo} ({ComandasTexto(grupo.Select(p => p.ComandaId))})");
            }

            var cents = grupo.Select(p => Texto.Centavos(p.Valor)).ToList();
            if (cents.Any(v => v is null))
            {
                return new Visao("metodo", [], $"pagamento com mais de 2 casas ({ComandasTexto(grupo.Select(p => p.ComandaId))})");
            }

            linhas.Add(new LinhaDaVisao(c.Rotulos.Metodo(metodo.Id, metodo.Nome), Texto.Chave(metodo.Nome), -1, cents.Sum(v => v!.Value)));
        }

        return Repetidos("metodo", linhas);
    }

    private static Visao PorProduto(List<ComandaAntiga> comandas, ILookup<long, ItemAntigo> itens, Dictionary<long, ProdutoAntigo> produtos, Contexto c)
    {
        var linhas = new List<LinhaDaVisao>();
        var vendidos = comandas.SelectMany(x => itens[x.Id]).Where(i => !i.Cancelado && !i.Estornado && !i.Cortesia).GroupBy(i => i.ProdutoId).OrderBy(g => g.Key);
        foreach (var grupo in vendidos)
        {
            if (!produtos.TryGetValue(grupo.Key, out var produto))
            {
                return new Visao("produto", [], $"o produto {grupo.Key} não existe neste cliente ({ComandasTexto(grupo.Select(i => i.ComandaId))})");
            }

            if (Texto.Nome(produto.Nome, 1, 120, out var motivo) is null)
            {
                return new Visao("produto", [], $"produto {grupo.Key}: {motivo} ({ComandasTexto(grupo.Select(i => i.ComandaId))})");
            }

            var quantidade = grupo.Sum(i => i.Quantidade);
            var valor = Texto.Centavos(grupo.Sum(i => i.Quantidade * i.PrecoUnitario));
            if (quantidade != decimal.Truncate(quantidade))
            {
                return new Visao("produto", [], $"quantidade fracionada de {c.Rotulos.Produto(produto.Id, produto.Nome)} ({Texto.Numero(quantidade)}): o histórico aceita só inteiros ({ComandasTexto(grupo.Select(i => i.ComandaId))})");
            }

            if (valor is null)
            {
                return new Visao("produto", [], $"valor de {c.Rotulos.Produto(produto.Id, produto.Nome)} não é um número exato de centavos ({ComandasTexto(grupo.Select(i => i.ComandaId))})");
            }

            linhas.Add(new LinhaDaVisao(c.Rotulos.Produto(produto.Id, produto.Nome), Texto.Chave(produto.Nome), (long)quantidade, valor.Value));
        }

        return Repetidos("produto", linhas);
    }

    private static Visao Repetidos(string tipo, List<LinhaDaVisao> linhas)
    {
        var repetido = linhas.GroupBy(l => l.Chave).FirstOrDefault(g => g.Count() > 1);
        return repetido is null ? new Visao(tipo, linhas, null) : new Visao(tipo, [], $"dois registros com o mesmo nome no dia ({repetido.First().Nome})");
    }

    /// <summary>The status as the planner knows it: the four of the old system, anything else is "DESCONHECIDO" (its text is never carried into a file).</summary>
    internal static string EstadoConhecido(string status)
    {
        var estado = Texto.Chave(status);
        return estado is "ABERTA" or "FECHADA" or "CANCELADA" or "REABERTA" ? estado : "DESCONHECIDO";
    }

    private static string ComandasTexto(IEnumerable<long> ids)
    {
        var lista = ids.Distinct().Order().ToList();
        return "comanda" + (lista.Count == 1 ? " " : "s ") + string.Join(", ", lista.Take(10)) + (lista.Count > 10 ? $" (e mais {lista.Count - 10})" : string.Empty);
    }

    /// <summary>Why a view does not add up to the day total, comanda by comanda (the old total is after the discount and before the 10% service charge; the payments carry the charge). Nothing is adjusted.</summary>
    private static string Causas(string tipo, List<ComandaAntiga> comandas, ILookup<long, ItemAntigo> itens, ILookup<long, PagamentoAntigo> pagamentos)
    {
        var achados = new List<(long Id, string Texto)>();
        foreach (var comanda in comandas)
        {
            var total = Flow4Tech.Legado.Texto.Centavos(comanda.Total ?? 0m) ?? 0;
            if (tipo == "metodo")
            {
                var pagos = pagamentos[comanda.Id].ToList();
                var pago = pagos.Sum(p => Flow4Tech.Legado.Texto.Centavos(p.Valor) ?? 0);
                var repetido = pagos.GroupBy(p => (p.MetodoId, p.Valor)).Any(g => g.Count() > 1);
                if (repetido)
                {
                    achados.Add((comanda.Id, $"pagamentos repetidos (mesmo método e valor mais de uma vez; pago {Flow4Tech.Legado.Texto.Reais(pago)} contra total {Flow4Tech.Legado.Texto.Reais(total)})"));
                }
                else if (pago > total)
                {
                    var taxa = pago == (long)decimal.Round(total * 1.10m, 0, MidpointRounding.AwayFromZero);
                    achados.Add((comanda.Id, taxa ? $"taxa de serviço de 10% dentro dos pagamentos (pago {Flow4Tech.Legado.Texto.Reais(pago)} contra total {Flow4Tech.Legado.Texto.Reais(total)})" : $"pagamento acima do total (pago {Flow4Tech.Legado.Texto.Reais(pago)} contra total {Flow4Tech.Legado.Texto.Reais(total)}): troco ou gorjeta"));
                }
                else if (pago < total)
                {
                    achados.Add((comanda.Id, $"pagamento parcial (pago {Flow4Tech.Legado.Texto.Reais(pago)} contra total {Flow4Tech.Legado.Texto.Reais(total)})"));
                }
            }
            else if (tipo == "produto")
            {
                var vendido = itens[comanda.Id].Where(i => !i.Cancelado && !i.Estornado && !i.Cortesia).Sum(i => Flow4Tech.Legado.Texto.Centavos(i.Quantidade * i.PrecoUnitario) ?? 0);
                if (vendido != total)
                {
                    var desconto = comanda.DescontoPercentual is > 0 || comanda.DescontoValor is > 0;
                    achados.Add((comanda.Id, desconto ? $"desconto na comanda (itens somam {Flow4Tech.Legado.Texto.Reais(vendido)} antes do desconto, total {Flow4Tech.Legado.Texto.Reais(total)})" : $"itens somam {Flow4Tech.Legado.Texto.Reais(vendido)} e o total é {Flow4Tech.Legado.Texto.Reais(total)}"));
                }
            }
        }

        return achados.Count == 0
            ? "não identificada (confira as comandas do dia)"
            : string.Join("; ", achados.OrderBy(a => a.Id).Take(10).Select(a => $"comanda {a.Id}: {a.Texto}")) + (achados.Count > 10 ? $" (e mais {achados.Count - 10})" : string.Empty);
    }
}
