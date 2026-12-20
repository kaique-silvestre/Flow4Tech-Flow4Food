using System.Globalization;
using System.Text.Json;

namespace Flow4Tech.Legado;

internal sealed record Divergencia(string Entidade, string Chave, string Tipo, string Causa, string Antigo, string Novo);

internal sealed record LinhaDaConferencia(string Entidade, string Medida, long Antigo, long Pendentes, long Esperado, long Novo, long Diferenca);

/// <summary>An item typed by hand in the new system that the old one cannot vouch for (no old value to compare, or no value at all): the operator confirms it in a file.</summary>
internal sealed record AConfirmar(string Entidade, string Item, string ValorNovo, string ValorAntigo);

internal sealed record ResultadoDaConferencia(IReadOnlyList<LinhaDaConferencia> Linhas, IReadOnlyList<Divergencia> Divergencias, IReadOnlyList<string> Resolvidas, IReadOnlyList<string[]> MapaConferido, IReadOnlyList<AConfirmar> AConfirmar, IReadOnlyList<string> Informacoes)
{
    /// <summary>Closed with zero difference: no divergence AND nothing typed by hand waiting for the operator.</summary>
    public bool Fechou => Divergencias.Count == 0 && AConfirmar.Count == 0;
}

/// <summary>
/// The reconciliation: counts and sums of registers and balances, old against new. The old side is read again from the restored copy with queries of its own (not the extractor's code), the new side from the new
/// database. The difference per entity is <c>old - pending - new</c> and must be zero; every item is compared by its natural key, so a divergence comes with its cause. Report totals are not here (F4-0238).
/// </summary>
internal static class Conferencia
{
    private static readonly string[] ComSoma = [Entidades.Produto, Entidades.Saldo, Entidades.Comissao, Entidades.Conta, Entidades.Dia];

    public static async Task<ResultadoDaConferencia> ExecutarAsync(string pastaDaExtracao, BancoAntigo antigo, IReadOnlyDictionary<string, List<ItemNovo>> novo, Regras regrasDaConferencia, IReadOnlySet<string> confirmadas)
    {
        ArgumentNullException.ThrowIfNull(antigo);
        ArgumentNullException.ThrowIfNull(novo);
        var resumo = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(pastaDaExtracao, "resumo.json")));
        ArgumentNullException.ThrowIfNull(regrasDaConferencia);
        ArgumentNullException.ThrowIfNull(confirmadas);
        var regras = resumo.RootElement.GetProperty("regras");
        ExigirIguais("fuso", regras.GetProperty("fuso").GetString()!, regrasDaConferencia.Fuso);
        ExigirIguais("virada", regras.GetProperty("virada").GetString()!, regrasDaConferencia.Virada.ToString("HH:mm", CultureInfo.InvariantCulture));
        ExigirIguais("fuso-do-banco", regras.GetProperty("fusoDoBanco").GetString()!, regrasDaConferencia.FusoDoBanco);
        var fusoDoBanco = regrasDaConferencia.FusoDoBanco;
        var fuso = regrasDaConferencia.Fuso;
        var virada = regrasDaConferencia.Virada;
        var anonimo = resumo.RootElement.GetProperty("anonimizado").GetBoolean();
        var mapa = Csv.Ler(await File.ReadAllTextAsync(Path.Combine(pastaDaExtracao, "mapeamento.csv"))).Skip(1)
            .Select(c => new Mapeamento(c[0], long.Parse(c[1], CultureInfo.InvariantCulture), Texto.Desfazer(c[2]), c[3] == "sim", Longo(c[4]), c[5].Length == 0 ? null : decimal.Parse(c[5].Replace(',', '.'), CultureInfo.InvariantCulture)))
            .ToList();
        var pendencias = Csv.Ler(await File.ReadAllTextAsync(Path.Combine(pastaDaExtracao, "pendencias.csv"))).Skip(1)
            .Select(c => new Pendencia(c[0], long.Parse(c[1], CultureInfo.InvariantCulture), Texto.Desfazer(c[2]), c[3], c[4], Longo(c[5])))
            .ToList();

        var doAntigo = await LerDoAntigoAsync(antigo, fusoDoBanco, fuso, virada);
        var linhas = new List<LinhaDaConferencia>();
        var divergencias = new List<Divergencia>();
        var resolvidas = new List<string>();
        var conferido = new List<string[]>();
        var aConfirmar = new List<AConfirmar>();
        foreach (var entidade in Entidades.Todas)
        {
            var velhos = doAntigo[entidade];
            var doMapa = mapa.Where(m => m.Entidade == entidade).ToList();
            var naoEnviados = pendencias.Where(p => p.Entidade == entidade && p.Situacao == Situacoes.NaoEnviado).ToList();
            Cobertura(entidade, velhos, doMapa, divergencias);

            var enviados = doMapa.Where(m => m.Enviado).ToList();
            var novos = novo.GetValueOrDefault(entidade, []).GroupBy(n => n.Chave, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
            var achados = new List<(Mapeamento Mapa, ItemNovo Novo)>();
            foreach (var m in enviados)
            {
                var chave = ChaveDeComparacao(entidade, m.Chave);
                if (!novos.TryGetValue(chave, out var existente))
                {
                    divergencias.Add(new Divergencia(entidade, m.Chave, "falta-no-novo", $"Enviado em planilha (legado {m.LegadoId}) e ausente no novo: a planilha não foi carregada, foi desfeita ou o registro foi apagado.", Valor(m.Valor), "-"));
                    continue;
                }

                achados.Add((m, existente));
                if (m.Valor is { } esperadoValor && existente.Valor is { } valorNovo && esperadoValor != valorNovo)
                {
                    divergencias.Add(new Divergencia(entidade, m.Chave, "valor-diferente", $"O valor no novo difere do antigo (legado {m.LegadoId}): alterado depois da carga ou a planilha carregada não é a desta extração.", Reais(esperadoValor, entidade), Reais(valorNovo, entidade)));
                }

                if (m.Quantidade is { } esperadaQtd && existente.Quantidade is { } qtdNova && esperadaQtd != qtdNova)
                {
                    divergencias.Add(new Divergencia(entidade, m.Chave, "quantidade-diferente", $"A quantidade no novo difere do antigo (legado {m.LegadoId}): contagem ou receita alterada depois da carga.", Texto.Numero(esperadaQtd), Texto.Numero(qtdNova)));
                }

                conferido.Add([entidade, m.LegadoId.ToString(CultureInfo.InvariantCulture), m.Chave, "sim", m.Valor?.ToString(CultureInfo.InvariantCulture) ?? string.Empty, m.Quantidade is { } q ? Texto.Numero(q) : string.Empty, existente.NovoId]);
            }

            foreach (var m in doMapa.Where(m => !m.Enviado))
            {
                conferido.Add([entidade, m.LegadoId.ToString(CultureInfo.InvariantCulture), m.Chave, "nao", m.Valor?.ToString(CultureInfo.InvariantCulture) ?? string.Empty, m.Quantidade is { } q ? Texto.Numero(q) : string.Empty, string.Empty]);
            }

            var chavesEnviadas = enviados.Select(m => ChaveDeComparacao(entidade, m.Chave)).ToHashSet(StringComparer.Ordinal);
            var nomesPendentes = naoEnviados.Select(p => Texto.Chave(p.Item)).ToHashSet(StringComparer.Ordinal);
            foreach (var extra in novos.Values.Where(n => !chavesEnviadas.Contains(n.Chave)))
            {
                var nome = anonimo ? $"novo {extra.NovoId}" : extra.Rotulo;
                var pendente = anonimo ? null : naoEnviados.FirstOrDefault(p => Texto.Chave(p.Item) == Texto.Chave(extra.Rotulo));
                if (pendente is null)
                {
                    divergencias.Add(new Divergencia(entidade, nome, "a-mais-no-novo", "Existe no novo e não veio desta extração nem era pendência: duplicado por outra carga ou criado à mão. A organização de destino deve estar sem estes cadastros antes da primeira carga.", "-", extra.NovoId));
                }
                else if (pendente.ValorCentavos is { } esperado && extra.Valor is { } digitado)
                {
                    var qtdAntiga = doMapa.FirstOrDefault(m => m.LegadoId == pendente.LegadoId)?.Quantidade;
                    if (esperado != digitado)
                    {
                        divergencias.Add(new Divergencia(entidade, nome, "digitada-diferente", $"Item digitado à mão com valor diferente do antigo (legado {pendente.LegadoId}).", Reais(esperado, entidade), Reais(digitado, entidade)));
                    }
                    else if (qtdAntiga is { } qa && extra.Quantidade is { } qn && qa != qn)
                    {
                        divergencias.Add(new Divergencia(entidade, nome, "digitada-diferente", $"Item digitado à mão com o valor certo e quantidade diferente do antigo (legado {pendente.LegadoId}).", Texto.Numero(qa), Texto.Numero(qn)));
                    }
                    else
                    {
                        resolvidas.Add($"{entidade}: \"{nome}\" digitada à mão com o valor e a quantidade do antigo ({Reais(esperado, entidade)})");
                    }
                }
                else if (confirmadas.Contains(entidade + "|" + Texto.Chave(extra.Rotulo)))
                {
                    resolvidas.Add($"{entidade}: \"{nome}\" digitada à mão e confirmada pelo operador");
                }
                else
                {
                    aConfirmar.Add(new AConfirmar(entidade, nome, extra.Valor is { } v ? Reais(v, entidade) : "-", pendente.ValorCentavos is { } a ? Reais(a, entidade) : (entidade == Entidades.Ficha ? "sem valor no antigo: a receita só pode ser confirmada por uma pessoa" : "sem valor no antigo")));
                }
            }

            var antigoContagem = velhos.Count;
            var pendentesContagem = naoEnviados.Count;
            var esperadoContagem = antigoContagem - pendentesContagem;
            linhas.Add(new LinhaDaConferencia(entidade, "contagem", antigoContagem, pendentesContagem, esperadoContagem, achados.Count, esperadoContagem - achados.Count));
            if (enviados.Count != esperadoContagem)
            {
                divergencias.Add(new Divergencia(entidade, "-", "contagem", $"O mapeamento diz {enviados.Count} enviado(s), mas antigo menos pendências dá {esperadoContagem}.", antigoContagem.ToString(CultureInfo.InvariantCulture), enviados.Count.ToString(CultureInfo.InvariantCulture)));
            }

            if (ComSoma.Contains(entidade))
            {
                var antigoSoma = velhos.Values.Sum(v => v ?? 0);
                var pendentesSoma = naoEnviados.Sum(p => p.ValorCentavos ?? 0);
                var esperadoSoma = antigoSoma - pendentesSoma;
                var novoSoma = achados.Sum(a => a.Novo.Valor ?? 0);
                linhas.Add(new LinhaDaConferencia(entidade, "soma", antigoSoma, pendentesSoma, esperadoSoma, novoSoma, esperadoSoma - novoSoma));
            }
        }

        foreach (var linha in linhas.Where(l => l.Diferenca != 0 && !divergencias.Any(d => d.Entidade == l.Entidade && d.Tipo is "falta-no-novo" or "valor-diferente" or "contagem" or "cobertura")))
        {
            divergencias.Add(new Divergencia(linha.Entidade, "-", linha.Medida, $"A {linha.Medida} no novo difere do esperado em {linha.Diferenca.ToString(CultureInfo.InvariantCulture)} sem item que explique.", linha.Esperado.ToString(CultureInfo.InvariantCulture), linha.Novo.ToString(CultureInfo.InvariantCulture)));
        }

        await ConferirComandasAsync(pastaDaExtracao, antigo, resumo, divergencias, linhas);
        var informacoes = await InformacoesDoDiaAsync(antigo, fusoDoBanco, fuso, virada);
        return new ResultadoDaConferencia(linhas, divergencias, resolvidas, conferido, aConfirmar, informacoes);
    }

    private static void ExigirIguais(string nome, string daExtracao, string daConferencia)
    {
        if (!string.Equals(daExtracao, daConferencia, StringComparison.Ordinal))
        {
            throw new ErroDeUsoException($"--{nome} da conferência ({daConferencia}) difere do da extração ({daExtracao}, em resumo.json): passe os mesmos valores da extração.");
        }
    }

    /// <summary>The comandas by status, read again from the old copy, against what the extraction declared: none disappears silently.</summary>
    private static async Task ConferirComandasAsync(string pastaDaExtracao, BancoAntigo antigo, JsonDocument resumo, List<Divergencia> divergencias, List<LinhaDaConferencia> linhas)
    {
        _ = pastaDaExtracao;
        var declaradas = resumo.RootElement.GetProperty("comandasPorStatus").EnumerateArray()
            .ToDictionary(e => e.GetProperty("status").GetString()!, e => (Quantidade: e.GetProperty("quantidade").GetInt64(), Total: e.GetProperty("totalCentavos").GetInt64()), StringComparer.Ordinal);
        var doAntigo = (await antigo.LerAsync(
            "SELECT CASE WHEN upper(trim(status)) IN ('ABERTA', 'FECHADA', 'CANCELADA', 'REABERTA') THEN upper(trim(status)) ELSE 'DESCONHECIDO' END, count(*)::bigint, (coalesce(sum(total), 0) * 100)::bigint FROM comandas WHERE tenant_id = @t GROUP BY 1",
            l => (Status: l.GetString(0), Quantidade: l.GetInt64(1), Total: l.GetInt64(2)))).ToDictionary(x => x.Status, x => (x.Quantidade, x.Total), StringComparer.Ordinal);
        foreach (var status in doAntigo.Keys.Union(declaradas.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            var velho = doAntigo.GetValueOrDefault(status);
            var declarada = declaradas.GetValueOrDefault(status);
            linhas.Add(new LinhaDaConferencia("comanda " + status.ToUpperInvariant(), "contagem", velho.Quantidade, 0, declarada.Quantidade, velho.Quantidade, declarada.Quantidade - velho.Quantidade));
            if (velho != declarada)
            {
                divergencias.Add(new Divergencia("comanda", status, "cobertura", "As comandas deste status no antigo mudaram depois da extração, ou a extração perdeu comandas.", $"{velho.Quantidade} / {Texto.Reais(velho.Total)}", $"{declarada.Quantidade} / {Texto.Reais(declarada.Total)}"));
            }
        }
    }

    /// <summary>Information only (never a divergence): per operating day, the comanda totals against the payments. The old total is after the discount and before the 10% service charge; the payments carry it.</summary>
    private static async Task<List<string>> InformacoesDoDiaAsync(BancoAntigo antigo, string fusoDoBanco, string fuso, TimeOnly virada)
    {
        var dias = await antigo.LerAsync(
            "SELECT d.dia, (sum(d.total) * 100)::bigint, (sum(d.pago) * 100)::bigint FROM ("
            + "SELECT ((c.data_fechamento AT TIME ZONE @fb) AT TIME ZONE @fz - make_interval(hours => @h, mins => @m))::date AS dia, c.total, "
            + "coalesce((SELECT sum(p.valor) FROM pagamentos p WHERE p.comanda_id = c.id AND p.tenant_id = @t), 0) AS pago "
            + "FROM comandas c WHERE c.tenant_id = @t AND lower(trim(c.status)) = 'fechada' AND c.total IS NOT NULL AND c.data_fechamento IS NOT NULL) d GROUP BY d.dia ORDER BY d.dia",
            l => (Dia: DateOnly.FromDateTime(l.GetDateTime(0)), Totais: l.GetInt64(1), Pagos: l.GetInt64(2)),
            ("fb", fusoDoBanco),
            ("fz", fuso),
            ("h", virada.Hour),
            ("m", virada.Minute));
        var comDiferenca = dias.Where(x => x.Totais != x.Pagos).ToList();
        return
        [
            $"informação: {comDiferenca.Count} de {dias.Count} dia(s) têm pagamentos diferentes dos totais (taxa de serviço de 10% fora do total, gorjeta, troco, pagamento parcial): soma dos pagamentos menos soma dos totais = {Texto.Reais(comDiferenca.Sum(x => x.Pagos - x.Totais))}; o novo só guarda o total (ver historico-pagamentos-por-dia.csv da extração)",
        ];
    }

    private static void Cobertura(string entidade, Dictionary<long, long?> velhos, List<Mapeamento> doMapa, List<Divergencia> divergencias)
    {
        var ids = doMapa.Select(m => m.LegadoId).ToHashSet();
        foreach (var id in velhos.Keys.Where(id => !ids.Contains(id)).OrderBy(id => id))
        {
            divergencias.Add(new Divergencia(entidade, id.ToString(CultureInfo.InvariantCulture), "cobertura", "Registro do antigo que não está na extração (nem enviado nem pendente): o antigo mudou depois de extrair, ou a extração perdeu o registro.", Valor(velhos[id]), "-"));
        }

        foreach (var m in doMapa.Where(m => !velhos.ContainsKey(m.LegadoId)).OrderBy(m => m.LegadoId))
        {
            divergencias.Add(new Divergencia(entidade, m.LegadoId.ToString(CultureInfo.InvariantCulture), "cobertura", "A extração tem um registro que não existe mais no antigo: o antigo mudou depois de extrair.", "-", m.Chave));
        }

        foreach (var m in doMapa.Where(m => velhos.TryGetValue(m.LegadoId, out var v) && v != m.Valor && !(v is null && m.Valor is null)))
        {
            divergencias.Add(new Divergencia(entidade, m.LegadoId.ToString(CultureInfo.InvariantCulture), "cobertura", "O valor do antigo mudou depois de extrair.", Valor(velhos[m.LegadoId]), Valor(m.Valor)));
        }
    }

    private static string ChaveDeComparacao(string entidade, string chave) => entidade is Entidades.Produto or Entidades.Comissao or Entidades.Conta or Entidades.Dia ? chave : Texto.Chave(chave);

    private static string Valor(long? valor) => valor?.ToString(CultureInfo.InvariantCulture) ?? "-";

    private static string Reais(long centavos, string entidade) => entidade == Entidades.Ficha ? centavos.ToString(CultureInfo.InvariantCulture) : Texto.Reais(centavos);

    private static long? Longo(string texto) => texto.Length == 0 ? null : long.Parse(texto, CultureInfo.InvariantCulture);

    /// <summary>The old side, with queries written for this check: ids and amounts in cents of every register of the tenant, by entity.</summary>
    private static async Task<Dictionary<string, Dictionary<long, long?>>> LerDoAntigoAsync(BancoAntigo banco, string fusoDoBanco, string fuso, TimeOnly virada)
    {
        static Dictionary<long, long?> Paraver(List<(long Id, long? Valor)> lista) => lista.ToDictionary(x => x.Id, x => x.Valor);
        static (long, long?) Par(Npgsql.NpgsqlDataReader l) => (l.GetInt64(0), l.IsDBNull(1) ? null : l.GetInt64(1));

        var resultado = new Dictionary<string, Dictionary<long, long?>>(StringComparer.Ordinal)
        {
            [Entidades.Categoria] = Paraver(await banco.LerAsync("SELECT id::bigint, NULL::bigint FROM categorias WHERE tenant_id = @t", l => (l.GetInt64(0), (long?)null))),
            [Entidades.Produto] = Paraver(await banco.LerAsync("SELECT id::bigint, (preco_venda * 100)::bigint FROM produtos WHERE tenant_id = @t", Par)),
            [Entidades.Insumo] = Paraver(await banco.LerAsync("SELECT id::bigint, NULL::bigint FROM insumos WHERE tenant_id = @t", l => (l.GetInt64(0), (long?)null))),
            [Entidades.Saldo] = Paraver(await banco.LerAsync(
                "SELECT id::bigint, CASE WHEN custo_medio IS NOT NULL THEN round(estoque_atual * custo_medio * 100)::bigint END FROM insumos WHERE tenant_id = @t AND estoque_atual <> 0",
                Par)),
            [Entidades.Ficha] = Paraver(await banco.LerAsync(
                "SELECT f.produto_id::bigint, count(*)::bigint FROM ficha_tecnica f JOIN produtos p ON p.id = f.produto_id AND p.tenant_id = @t WHERE f.tenant_id = @t GROUP BY f.produto_id",
                Par)),
            [Entidades.Fornecedor] = Paraver(await banco.LerAsync("SELECT id::bigint, NULL::bigint FROM fornecedores WHERE tenant_id = @t", l => (l.GetInt64(0), (long?)null))),
            [Entidades.Comissao] = Paraver(await banco.LerAsync(
                "SELECT m.id::bigint, (m.valor * 100)::bigint FROM comissoes_garcom m JOIN comandas c ON c.id = m.comanda_id AND c.tenant_id = @t WHERE m.tenant_id = @t AND NOT m.pago",
                Par)),
            [Entidades.Conta] = Paraver(await banco.LerAsync(
                "SELECT id::bigint, (valor * 100)::bigint FROM contas_pagar WHERE tenant_id = @t AND upper(trim(status)) NOT IN ('PAGO', 'CANCELADO')",
                Par)),
            [Entidades.Dia] = Paraver(await banco.LerAsync(
                "SELECT to_char(dia, 'YYYYMMDD')::bigint, (total * 100)::bigint FROM ("
                + "SELECT ((c.data_fechamento AT TIME ZONE @fb) AT TIME ZONE @fz - make_interval(hours => @h, mins => @m))::date AS dia, sum(c.total) AS total "
                + "FROM comandas c WHERE c.tenant_id = @t AND lower(trim(c.status)) = 'fechada' AND c.total IS NOT NULL AND c.data_fechamento IS NOT NULL GROUP BY 1) d",
                Par,
                ("fb", fusoDoBanco),
                ("fz", fuso),
                ("h", virada.Hour),
                ("m", virada.Minute))),
        };
        return resultado;
    }

    public static void Escrever(string pasta, ResultadoDaConferencia resultado)
    {
        ArgumentNullException.ThrowIfNull(resultado);
        _ = Directory.CreateDirectory(pasta);
        File.WriteAllText(
            Path.Combine(pasta, "conferencia.csv"),
            Csv.Linha(["entidade", "medida", "antigo", "pendentes", "esperado", "novo", "diferenca"]) + string.Concat(resultado.Linhas.Select(l => Csv.Linha([l.Entidade, l.Medida, N(l.Antigo), N(l.Pendentes), N(l.Esperado), N(l.Novo), N(l.Diferenca)]))),
            Escritor.Utf8);
        File.WriteAllText(
            Path.Combine(pasta, "divergencias.csv"),
            Csv.Linha(["entidade", "chave", "tipo", "causa", "antigo", "novo"]) + string.Concat(resultado.Divergencias.Select(d => Csv.Linha([d.Entidade, Texto.Segura(d.Chave), d.Tipo, d.Causa, d.Antigo, d.Novo]))),
            Escritor.Utf8);
        File.WriteAllText(
            Path.Combine(pasta, "mapeamento-conferido.csv"),
            Csv.Linha(["entidade", "legado_id", "chave", "enviado", "valor", "quantidade", "novo_id"]) + string.Concat(resultado.MapaConferido.Select(l => Csv.Linha(l.Select(Texto.Segura)))),
            Escritor.Utf8);
        File.WriteAllText(
            Path.Combine(pasta, "a-confirmar.csv"),
            Csv.Linha(["entidade", "item", "valor_novo", "valor_antigo"]) + string.Concat(resultado.AConfirmar.Select(a => Csv.Linha([a.Entidade, Texto.Segura(a.Item), a.ValorNovo, a.ValorAntigo]))),
            Escritor.Utf8);
        File.WriteAllText(Path.Combine(pasta, "informacoes.csv"), Csv.Linha(["informacao"]) + string.Concat(resultado.Informacoes.Select(i => Csv.Linha([i]))), Escritor.Utf8);
        File.WriteAllText(Path.Combine(pasta, "resolvidas-a-mao.csv"), Csv.Linha(["observacao"]) + string.Concat(resultado.Resolvidas.Select(r => Csv.Linha([Texto.Segura(r)]))), Escritor.Utf8);
    }

    private static string N(long valor) => valor.ToString(CultureInfo.InvariantCulture);
}
