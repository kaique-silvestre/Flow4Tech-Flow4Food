using System.Diagnostics;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Kernel;
using NpgsqlTypes;

namespace Flow4Tech.Carga;

/// <summary>What one house of the history holds, as the generator knows it: compared by the checks with what the database answers.</summary>
internal sealed record TotaisDaCasa(int Comandas, int Fechadas, int Canceladas, int Itens, int ItensCancelados, int Pagamentos, int Eventos, int Turnos, long TotalFechado, long TotalAplicado, int MaximoNoDia, int Dias);

/// <summary>
/// Writes the history of the houses with binary COPY, one transaction per operating day (a failed run leaves whole days, never half of one, and a repeated run skips the days already there).
/// Same constraints, composite foreign keys and row-level security as any insert: the application credential, the organization context of the house. Along with the operational rows it writes what the
/// product itself writes for them: the processed outbox events (so a rebuild of the read base reproduces the history), the read base, the numbering and the stock ledger.
/// </summary>
internal sealed class EscritorDeHistorico(BancoDeCarga banco)
{
    private static readonly (string, NpgsqlDbType)[] ColunasDeTurno = [("id", NpgsqlDbType.Uuid), ("organizacao_id", NpgsqlDbType.Uuid), ("unidade_id", NpgsqlDbType.Uuid), ("operador_id", NpgsqlDbType.Uuid), ("aberto_em", NpgsqlDbType.TimestampTz), ("fundo_centavos", NpgsqlDbType.Bigint), ("fechado_em", NpgsqlDbType.TimestampTz), ("contado_centavos", NpgsqlDbType.Bigint), ("esperado_centavos", NpgsqlDbType.Bigint), ("diferenca_centavos", NpgsqlDbType.Bigint), ("recebido_dinheiro_centavos", NpgsqlDbType.Bigint), ("suprimentos_centavos", NpgsqlDbType.Bigint), ("sangrias_centavos", NpgsqlDbType.Bigint), ("situacao_conferencia", NpgsqlDbType.Text)];

    private static readonly (string, NpgsqlDbType)[] ColunasDeComanda = [("id", NpgsqlDbType.Uuid), ("organizacao_id", NpgsqlDbType.Uuid), ("unidade_id", NpgsqlDbType.Uuid), ("dia_operacional", NpgsqlDbType.Date), ("numero", NpgsqlDbType.Integer), ("identificacao", NpgsqlDbType.Text), ("mesa_id", NpgsqlDbType.Uuid), ("garcom_id", NpgsqlDbType.Uuid), ("pessoas", NpgsqlDbType.Integer), ("estado", NpgsqlDbType.Text), ("aberta_em", NpgsqlDbType.TimestampTz), ("fechada_em", NpgsqlDbType.TimestampTz), ("taxa_servico_percentual", NpgsqlDbType.Numeric), ("taxa_servico_removida", NpgsqlDbType.Boolean), ("versao", NpgsqlDbType.Integer), ("motivo_cancelamento", NpgsqlDbType.Text), ("cancelada_por", NpgsqlDbType.Uuid)];

    private static readonly (string, NpgsqlDbType)[] ColunasDeRodada = [("id", NpgsqlDbType.Uuid), ("organizacao_id", NpgsqlDbType.Uuid), ("unidade_id", NpgsqlDbType.Uuid), ("comanda_id", NpgsqlDbType.Uuid), ("enviada_por", NpgsqlDbType.Uuid), ("enviada_em", NpgsqlDbType.TimestampTz), ("comanda_versao", NpgsqlDbType.Integer)];

    private static readonly (string, NpgsqlDbType)[] ColunasDeItem = [("id", NpgsqlDbType.Uuid), ("organizacao_id", NpgsqlDbType.Uuid), ("comanda_id", NpgsqlDbType.Uuid), ("rodada_id", NpgsqlDbType.Uuid), ("posicao", NpgsqlDbType.Integer), ("produto_id", NpgsqlDbType.Uuid), ("produto_nome", NpgsqlDbType.Text), ("preco_centavos", NpgsqlDbType.Bigint), ("quantidade", NpgsqlDbType.Integer), ("estado", NpgsqlDbType.Text), ("motivo_cancelamento", NpgsqlDbType.Text), ("cancelado_por", NpgsqlDbType.Uuid), ("cancelado_em", NpgsqlDbType.TimestampTz), ("ficha_quantidade", NpgsqlDbType.Integer), ("custo_centavos", NpgsqlDbType.Bigint), ("custo_completo", NpgsqlDbType.Boolean)];

    private static readonly (string, NpgsqlDbType)[] ColunasDePagamento = [("id", NpgsqlDbType.Uuid), ("organizacao_id", NpgsqlDbType.Uuid), ("unidade_id", NpgsqlDbType.Uuid), ("comanda_id", NpgsqlDbType.Uuid), ("turno_id", NpgsqlDbType.Uuid), ("metodo", NpgsqlDbType.Text), ("recebido_centavos", NpgsqlDbType.Bigint), ("aplicado_centavos", NpgsqlDbType.Bigint), ("troco_centavos", NpgsqlDbType.Bigint), ("operador_id", NpgsqlDbType.Uuid), ("registrado_em", NpgsqlDbType.TimestampTz), ("saldo_apos_centavos", NpgsqlDbType.Bigint), ("comanda_versao", NpgsqlDbType.Integer), ("metodo_id", NpgsqlDbType.Uuid), ("metodo_nome", NpgsqlDbType.Text), ("gorjeta_centavos", NpgsqlDbType.Bigint), ("estado", NpgsqlDbType.Text)];

    private static readonly (string, NpgsqlDbType)[] ColunasDeEvento = [("id", NpgsqlDbType.Uuid), ("organizacao_id", NpgsqlDbType.Uuid), ("tipo", NpgsqlDbType.Text), ("payload", NpgsqlDbType.Jsonb), ("ocorrido_em", NpgsqlDbType.TimestampTz), ("processado_em", NpgsqlDbType.TimestampTz)];

    private static readonly (string, NpgsqlDbType)[] ColunasDeMovimento = [("id", NpgsqlDbType.Uuid), ("organizacao_id", NpgsqlDbType.Uuid), ("unidade_id", NpgsqlDbType.Uuid), ("insumo_id", NpgsqlDbType.Uuid), ("sequencia", NpgsqlDbType.Bigint), ("tipo", NpgsqlDbType.Text), ("quantidade", NpgsqlDbType.Numeric), ("valor_centavos", NpgsqlDbType.Bigint), ("valor_pago_centavos", NpgsqlDbType.Bigint), ("saldo_quantidade", NpgsqlDbType.Numeric), ("saldo_valor_centavos", NpgsqlDbType.Bigint), ("motivo", NpgsqlDbType.Text), ("chave", NpgsqlDbType.Text), ("usuario_id", NpgsqlDbType.Uuid), ("criado_em", NpgsqlDbType.TimestampTz)];

    public async Task<TotaisDaCasa> EscreverAsync(ContextoDeGeracao contexto, Action<string> avisar)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        ArgumentNullException.ThrowIfNull(avisar);
        var perfil = contexto.Perfil;
        var catalogo = contexto.Catalogo;
        var livro = new LivroDeVolume(catalogo, perfil.Semente);
        var relogio = Stopwatch.StartNew();
        int comandas = 0, fechadas = 0, canceladas = 0, itens = 0, cancelados = 0, pagamentos = 0, eventos = 0, turnos = 0, maximo = 0;
        long totalFechado = 0, totalAplicado = 0;
        var ja = await DiasJaEscritosAsync(catalogo);
        var escritos = 0;
        for (var d = 0; d < perfil.Dias; d++)
        {
            var dia = GeradorDeDia.Gerar(contexto, d);
            var movimentos = livro.Avancar(d, dia.Dia, dia.ConsumoPorInsumo);
            comandas += dia.Comandas.Count;
            fechadas += dia.Comandas.Count(c => c.Fechada);
            canceladas += dia.Comandas.Count(c => !c.Fechada);
            itens += dia.Comandas.Sum(c => c.Rodadas.Sum(r => r.Itens.Count));
            cancelados += dia.Comandas.Sum(c => c.Rodadas.Sum(r => r.Itens.Count(i => i.Cancelado)));
            pagamentos += dia.Comandas.Sum(c => c.Pagamentos.Count);
            eventos += dia.Eventos.Count;
            turnos += dia.Turnos.Count;
            totalFechado += dia.Comandas.Where(c => c.Fechada).Sum(c => c.Total);
            totalAplicado += dia.Comandas.Sum(c => c.Pagamentos.Sum(p => p.Aplicado));
            maximo = Math.Max(maximo, dia.Comandas.Count);
            if (ja.Contains(dia.Dia))
            {
                continue;
            }

            await EscreverDiaAsync(contexto, dia, movimentos);
            escritos++;
            if (escritos % 10 == 0 || d == perfil.Dias - 1)
            {
                avisar($"  {catalogo.Casa.Nome}: dia {d + 1}/{perfil.Dias} ({dia.Dia:yyyy-MM-dd}), {comandas:N0} comandas, {relogio.Elapsed.TotalSeconds:F0}s");
            }
        }

        await GravarSaldosAsync(catalogo, livro);
        return new TotaisDaCasa(comandas, fechadas, canceladas, itens, cancelados, pagamentos, eventos, turnos, totalFechado, totalAplicado, maximo, perfil.Dias);
    }

    private async Task<HashSet<DateOnly>> DiasJaEscritosAsync(CatalogoDeVolume catalogo)
    {
        await using var tx = await banco.Tenant.BeginAsync(new OrganizationContext(catalogo.OrganizacaoId, catalogo.UnidadeId));
        var linhas = await Sql.LerAsync(tx, "SELECT DISTINCT dia_operacional FROM comandas");
        return [.. linhas.Select(l => l[0] is DateOnly d ? d : DateOnly.FromDateTime((DateTime)l[0]!))];
    }

    private async Task EscreverDiaAsync(ContextoDeGeracao contexto, DiaGerado dia, List<MovimentoDeVolume> movimentos)
    {
        var catalogo = contexto.Catalogo;
        var org = catalogo.OrganizacaoId;
        var unidade = catalogo.UnidadeId;
        var pessoas = contexto.Pessoas;
        var produtos = catalogo.Produtos;
        var metodos = contexto.Metodos.ToDictionary(m => m.Chave, StringComparer.Ordinal);
        await using var tx = await banco.Tenant.BeginAsync(new OrganizationContext(org, unidade));

        _ = await Copia.EscreverAsync(tx, "turnos_caixa", ColunasDeTurno, dia.Turnos.Select(t => new object?[] { t.Id, org, unidade, pessoas.Caixas[t.CaixaIndice], t.AbertoEm, t.Fundo, t.FechadoEm, t.Esperado, t.Esperado, 0L, t.RecebidoDinheiro, 0L, 0L, "concluida" }));
        _ = await Copia.EscreverAsync(
            tx,
            "comandas",
            ColunasDeComanda,
            dia.Comandas.Select(c => new object?[]
            {
                c.Id, org, unidade, dia.Dia.ToDateTime(TimeOnly.MinValue), c.Numero, c.Identificacao, c.MesaIndice is { } m ? catalogo.Mesas[m].Id : null, pessoas.Garcons[c.GarcomIndice], c.Pessoas, c.Estado,
                c.AbertaEm, c.EncerradaEm, ComandaGerada.TaxaPercentual, c.TaxaRemovida, c.Versao, c.Fechada ? null : "Cliente desistiu", c.Fechada ? null : pessoas.Garcons[c.GarcomIndice],
            }));
        _ = await Copia.EscreverAsync(tx, "rodadas", ColunasDeRodada, dia.Comandas.SelectMany(c => c.Rodadas.Select(r => new object?[] { r.Id, org, unidade, c.Id, pessoas.Garcons[c.GarcomIndice], r.EnviadaEm, r.ComandaVersao })));
        _ = await Copia.EscreverAsync(
            tx,
            "itens_comanda",
            ColunasDeItem,
            dia.Comandas.SelectMany(c => c.Rodadas.SelectMany(r => r.Itens.Select(i =>
            {
                var p = produtos[i.ProdutoIndice];
                return new object?[]
                {
                    i.Id, org, c.Id, r.Id, i.Posicao, p.Id, p.Nome, p.PrecoCentavos, i.Quantidade, i.Cancelado ? "cancelado" : "lancado", i.Cancelado ? "Pedido errado" : null, i.Cancelado ? pessoas.Garcons[c.GarcomIndice] : null, i.CanceladoEm,
                    p.TemFicha ? i.Quantidade : null, p.TemFicha ? i.Quantidade * p.CustoCentavos : null, p.TemFicha ? true : null,
                };
            }))));
        _ = await Copia.EscreverAsync(
            tx,
            "pagamentos",
            ColunasDePagamento,
            dia.Comandas.SelectMany(c => c.Pagamentos.Select(p => new object?[] { p.Id, org, unidade, c.Id, p.TurnoId, p.Metodo, p.Recebido, p.Aplicado, p.Troco, pessoas.Caixas[p.CaixaIndice], p.Em, p.SaldoApos, p.ComandaVersao, metodos[p.Metodo].Id, metodos[p.Metodo].Nome, p.Gorjeta, "confirmado" })));
        _ = await Sql.ExecutarAsync(tx, "INSERT INTO comanda_numeracao (organizacao_id, unidade_id, dia_operacional, ultimo) VALUES (@o, @u, @d, @n) ON CONFLICT (organizacao_id, unidade_id, dia_operacional) DO UPDATE SET ultimo = EXCLUDED.ultimo", ("o", org), ("u", unidade), ("d", dia.Dia), ("n", dia.Comandas.Count));

        _ = await Copia.EscreverAsync(tx, "outbox_eventos", ColunasDeEvento, dia.Eventos.Select(e => new object?[] { e.Id, org, e.Tipo, e.Payload, e.OcorridoEm, e.OcorridoEm.AddSeconds(1) }));
        await EscreverBaseDeLeituraAsync(tx, contexto, dia);
        _ = await Copia.EscreverAsync(tx, "estoque_movimentos", ColunasDeMovimento, movimentos.Select(m => new object?[] { m.Id, org, unidade, catalogo.Insumos[m.InsumoIndice].Id, m.Sequencia, m.Tipo, m.Quantidade, m.ValorCentavos, m.ValorPagoCentavos, m.SaldoQuantidade, m.SaldoValorCentavos, m.Motivo, m.Chave, pessoas.DonoId, m.CriadoEm }));
        await tx.CommitAsync();
    }

    private static async Task EscreverBaseDeLeituraAsync(TenantTransaction tx, ContextoDeGeracao contexto, DiaGerado dia)
    {
        var catalogo = contexto.Catalogo;
        var org = catalogo.OrganizacaoId;
        var unidade = catalogo.UnidadeId;
        var pessoas = contexto.Pessoas;
        _ = await Copia.EscreverAsync(
            tx,
            "relatorio_vendas_dia",
            [("organizacao_id", NpgsqlDbType.Uuid), ("unidade_id", NpgsqlDbType.Uuid), ("dia", NpgsqlDbType.Date), ("operador_id", NpgsqlDbType.Uuid), ("metodo", NpgsqlDbType.Text), ("pagamentos", NpgsqlDbType.Integer), ("aplicado_centavos", NpgsqlDbType.Bigint), ("gorjeta_centavos", NpgsqlDbType.Bigint)],
            Projecao.VendasDoDia(contexto, dia).Select(v => new object?[] { org, unidade, v.Dia.ToDateTime(TimeOnly.MinValue), v.Operador, v.Metodo, v.Pagamentos, v.Aplicado, v.Gorjeta }));
        _ = await Copia.EscreverAsync(
            tx,
            "relatorio_pagamentos",
            [("organizacao_id", NpgsqlDbType.Uuid), ("pagamento_id", NpgsqlDbType.Uuid), ("comanda_id", NpgsqlDbType.Uuid), ("unidade_id", NpgsqlDbType.Uuid), ("metodo", NpgsqlDbType.Text)],
            dia.Comandas.SelectMany(c => c.Pagamentos.Select(p => new object?[] { org, p.Id, c.Id, unidade, p.Metodo })));
        _ = await Copia.EscreverAsync(
            tx,
            "relatorio_comandas",
            [("organizacao_id", NpgsqlDbType.Uuid), ("comanda_id", NpgsqlDbType.Uuid), ("unidade_id", NpgsqlDbType.Uuid), ("numero", NpgsqlDbType.Integer), ("estado", NpgsqlDbType.Text), ("dia", NpgsqlDbType.Date), ("garcom_id", NpgsqlDbType.Uuid), ("encerrada_por", NpgsqlDbType.Uuid), ("total_centavos", NpgsqlDbType.Bigint), ("aberta_em", NpgsqlDbType.TimestampTz), ("encerrada_em", NpgsqlDbType.TimestampTz), ("hora_local", NpgsqlDbType.Smallint)],
            dia.Comandas.Select(c => new object?[]
            {
                org, c.Id, unidade, c.Numero, c.Estado, CurvaDeVolume.DiaOperacional(c.EncerradaEm).ToDateTime(TimeOnly.MinValue), pessoas.Garcons[c.GarcomIndice],
                c.Fechada ? pessoas.Caixas[c.FechadaPorCaixa!.Value] : pessoas.Garcons[c.GarcomIndice], c.Fechada ? c.Total : null, c.AbertaEm, c.EncerradaEm, c.Fechada ? (short)CurvaDeVolume.HoraLocal(c.EncerradaEm) : null,
            }));
        _ = await Copia.EscreverAsync(
            tx,
            "relatorio_itens_vendidos",
            [("organizacao_id", NpgsqlDbType.Uuid), ("item_id", NpgsqlDbType.Uuid), ("comanda_id", NpgsqlDbType.Uuid), ("unidade_id", NpgsqlDbType.Uuid), ("dia", NpgsqlDbType.Date), ("produto_id", NpgsqlDbType.Uuid), ("produto_nome", NpgsqlDbType.Text), ("tipo", NpgsqlDbType.Text), ("quantidade", NpgsqlDbType.Integer), ("receita_centavos", NpgsqlDbType.Bigint), ("custo_centavos", NpgsqlDbType.Bigint), ("custo_completo", NpgsqlDbType.Boolean)],
            Projecao.ItensVendidos(contexto, dia).Select(i => new object?[] { org, i.ItemId, i.ComandaId, unidade, i.Dia.ToDateTime(TimeOnly.MinValue), i.ProdutoId, i.ProdutoNome, "normal", i.Quantidade, i.Receita, i.Custo, i.CustoCompleto }));
        _ = await Copia.EscreverAsync(
            tx,
            "relatorio_turnos_caixa",
            [("organizacao_id", NpgsqlDbType.Uuid), ("turno_id", NpgsqlDbType.Uuid), ("unidade_id", NpgsqlDbType.Uuid), ("operador_id", NpgsqlDbType.Uuid), ("dia", NpgsqlDbType.Date), ("aberto_em", NpgsqlDbType.TimestampTz), ("fechado_em", NpgsqlDbType.TimestampTz), ("fundo_centavos", NpgsqlDbType.Bigint), ("esperado_centavos", NpgsqlDbType.Bigint), ("contado_centavos", NpgsqlDbType.Bigint), ("diferenca_centavos", NpgsqlDbType.Bigint), ("situacao", NpgsqlDbType.Text)],
            dia.Turnos.Select(t => new object?[] { org, t.Id, unidade, pessoas.Caixas[t.CaixaIndice], CurvaDeVolume.DiaOperacional(t.FechadoEm).ToDateTime(TimeOnly.MinValue), t.AbertoEm, t.FechadoEm, t.Fundo, t.Esperado, t.Esperado, 0L, "concluida" }));
    }

    private async Task GravarSaldosAsync(CatalogoDeVolume catalogo, LivroDeVolume livro)
    {
        await using var tx = await banco.Tenant.BeginAsync(new OrganizationContext(catalogo.OrganizacaoId, catalogo.UnidadeId));
        for (var i = 0; i < catalogo.Insumos.Count; i++)
        {
            if (livro.Sequencias[i] == 0)
            {
                continue;
            }

            _ = await Sql.ExecutarAsync(
                tx,
                "INSERT INTO estoque_saldos (organizacao_id, unidade_id, insumo_id, quantidade, valor_centavos, reservado, ultima_sequencia) VALUES (@o, @u, @i, @q, @v, 0, @s) ON CONFLICT (organizacao_id, unidade_id, insumo_id) DO UPDATE SET quantidade = EXCLUDED.quantidade, valor_centavos = EXCLUDED.valor_centavos, ultima_sequencia = EXCLUDED.ultima_sequencia",
                ("o", catalogo.OrganizacaoId), ("u", catalogo.UnidadeId), ("i", catalogo.Insumos[i].Id), ("q", livro.Posicoes[i].Quantidade), ("v", livro.Posicoes[i].ValorCentavos), ("s", livro.Sequencias[i]));
        }

        await tx.CommitAsync();
    }
}
