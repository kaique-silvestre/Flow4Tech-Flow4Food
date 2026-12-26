using System.Globalization;
using Flow4Tech.Financeiro.Application;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Kernel;
using Flow4Tech.Relatorios.Application;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Carga;

/// <summary>
/// The financial side of the history (F4-0321): what the outbox consumers and the finance screens would have written for the sales already in the database. Set-based SQL over the rows of the generator, under the
/// application credential and RLS: the operator receivable of every card payment (fee and term of the method), the settlement of the ones already due (one lot per day), the cash of every closed shift, the bills of each month
/// (paid ones with their posting, the ones after the last day still open) and the balances. The months that ended are then closed by the product's own service. Ids derive from the rows (md5), so a repeated run adds nothing.
/// </summary>
internal sealed class HistoricoFinanceiro(BancoDeCarga banco)
{
    /// <summary>Bills a month of every house: enough rows for the lists and the statement by group to be the size of a real house.</summary>
    public const int ContasPorMes = 60;

    private const string Fuso = "America/Sao_Paulo";

    public async Task EscreverAsync(PerfilDeVolume perfil, CasaSemeada casa, IServiceProvider servicos)
    {
        ArgumentNullException.ThrowIfNull(perfil);
        ArgumentNullException.ThrowIfNull(casa);
        ArgumentNullException.ThrowIfNull(servicos);
        var org = new OrganizationContext(casa.Catalogo.OrganizacaoId, casa.Catalogo.UnidadeId);
        var categorias = await servicos.GetRequiredService<GestaoDeCategoriasDeDespesa>().ListarAsync(new SemeadorDaCasa.PedidoDeSemente(casa.Pessoas.DonoId, org));
        await using (var tx = await banco.Tenant.BeginAsync(org))
        {
            await EscreverAsync(tx, perfil, casa, [.. categorias.OrderBy(c => c.Nome, StringComparer.Ordinal).Select(c => c.Id)]);
            await tx.CommitAsync();
        }

        _ = await servicos.GetRequiredService<GestaoDeAgregadosMensais>().FecharMesesEncerradosAsync(org);
    }

    /// <summary>The finance rows against the sales, with queries of their own: receivables against card payments, balances against the ledger, closed months against the days.</summary>
    public async Task<List<Verificacao>> VerificarAsync(PerfilDeVolume perfil, CasaSemeada casa)
    {
        ArgumentNullException.ThrowIfNull(perfil);
        ArgumentNullException.ThrowIfNull(casa);
        var resultado = new List<Verificacao>();
        await using var tx = await banco.Tenant.BeginAsync(new OrganizationContext(casa.Catalogo.OrganizacaoId, casa.Catalogo.UnidadeId));
        async Task Igual(string nome, string obtidoSql, string esperadoSql)
        {
            var obtido = await Sql.EscalarAsync(tx, obtidoSql, ("ate", perfil.UltimoDia));
            var esperado = await Sql.EscalarAsync(tx, esperadoSql, ("ate", perfil.UltimoDia));
            resultado.Add(new Verificacao(casa.Catalogo.Casa.Nome, nome, esperado.ToString(CultureInfo.InvariantCulture), obtido.ToString(CultureInfo.InvariantCulture), obtido == esperado));
        }

        await Igual("financeiro: bruto dos repasses = pagamentos em cartao (centavos)", "SELECT COALESCE(sum(bruto_centavos + abatido_centavos), 0) FROM contas_receber WHERE origem = 'repasse'", "SELECT COALESCE(sum(recebido_centavos), 0) FROM pagamentos WHERE metodo IN ('credito', 'debito')");
        await Igual("financeiro: saldo das contas = soma dos lancamentos", "SELECT COALESCE(sum(saldo_centavos - saldo_inicial_centavos), 0) FROM contas_financeiras", "SELECT COALESCE(sum(valor_centavos), 0) FROM lancamentos_financeiros");
        await Igual("financeiro: repasses lancados = liquido baixado", "SELECT COALESCE(sum(valor_centavos), 0) FROM lancamentos_financeiros WHERE origem = 'repasse'", "SELECT COALESCE(sum(liquido_centavos), 0) FROM contas_receber_baixas");
        await Igual("financeiro: contas vencidas ate o ultimo dia estao pagas", "SELECT COALESCE(sum(pago_centavos), 0) FROM contas_pagar WHERE vence_em <= @ate", "SELECT COALESCE(sum(valor_centavos), 0) FROM contas_pagar WHERE vence_em <= @ate");
        await Igual("financeiro: meses encerrados fechados = meses com venda", "SELECT count(*) FROM relatorio_mes", "SELECT count(DISTINCT date_trunc('month', dia)) FROM relatorio_vendas_dia WHERE dia < date_trunc('month', now() AT TIME ZONE 'America/Sao_Paulo')::date");
        return resultado;
    }

    private static async Task EscreverAsync(TenantTransaction tx, PerfilDeVolume perfil, CasaSemeada casa, IReadOnlyList<Guid> categorias)
    {
        (string, object)[] p =
        [
            ("o", casa.Catalogo.OrganizacaoId), ("u", casa.Catalogo.UnidadeId), ("dono", casa.Pessoas.DonoId), ("ini", perfil.PrimeiroDia), ("ate", perfil.UltimoDia), ("fuso", Fuso),
            ("cats", categorias.ToArray()), ("n", ContasPorMes), ("base", casa.Catalogo.Casa.ComandasPorDia * 100L),
        ];
        Task<int> Rodar(string sql) => Sql.ExecutarAsync(tx, sql, p);

        _ = await Rodar("UPDATE metodos_pagamento SET operadora = 'Stone', taxa_bp = CASE chave WHEN 'credito' THEN 290 ELSE 130 END, prazo_dias = CASE chave WHEN 'credito' THEN 30 ELSE 1 END WHERE chave IN ('credito', 'debito')");
        _ = await Rodar(
            """
            INSERT INTO contas_financeiras (id, organizacao_id, unidade_id, tipo, nome, saldo_inicial_centavos, saldo_inicial_em, saldo_centavos, criada_por, criada_em, atualizada_em)
            SELECT md5(@u::uuid || v.tipo)::uuid, @o, @u, v.tipo, v.nome, v.saldo, @ini, v.saldo, @dono, @ini::date, @ini::date FROM (VALUES ('caixa', 'Caixa da carga', 0::bigint), ('banco', 'Banco da carga', 100000000::bigint)) AS v (tipo, nome, saldo)
            ON CONFLICT (id) DO NOTHING
            """);

        // One receivable per card payment, as the consumer writes it; due ones are settled, the rest is the projection.
        _ = await Rodar(
            """
            INSERT INTO contas_receber (id, organizacao_id, unidade_id, origem, pagamento_id, operadora, metodo_nome, bruto_centavos, taxa_bp, taxa_fixa_centavos, taxa_centavos, liquido_centavos, prazo_dias, prazo_util, previsto_em, situacao, criada_em, atualizada_em)
            SELECT md5(p.id || 'r')::uuid, p.organizacao_id, p.unidade_id, 'repasse', p.id, m.operadora, m.nome, p.recebido_centavos, m.taxa_bp, 0, t.taxa, p.recebido_centavos - t.taxa, m.prazo_dias, false, t.previsto,
                   CASE WHEN t.previsto <= @ate THEN 'baixada' ELSE 'aberta' END, p.registrado_em, p.registrado_em
              FROM pagamentos p
              JOIN metodos_pagamento m ON m.organizacao_id = p.organizacao_id AND m.id = p.metodo_id
              CROSS JOIN LATERAL (SELECT round(p.recebido_centavos * m.taxa_bp / 10000.0)::bigint AS taxa, (p.registrado_em AT TIME ZONE @fuso)::date + m.prazo_dias AS previsto) t
             WHERE p.metodo IN ('credito', 'debito') AND p.recebido_centavos > 0
            ON CONFLICT DO NOTHING
            """);
        _ = await Rodar(
            """
            INSERT INTO contas_receber_baixas (id, organizacao_id, conta_receber_id, lote_id, liquido_centavos, recebido_em, conta_financeira_id, usuario_id, criada_em)
            SELECT md5(id || 'b')::uuid, organizacao_id, id, md5(@u::uuid || previsto_em::text)::uuid, liquido_centavos, previsto_em, md5(@u::uuid || 'banco')::uuid, @dono, previsto_em + interval '15 hours'
              FROM contas_receber WHERE origem = 'repasse' AND situacao = 'baixada'
            ON CONFLICT DO NOTHING
            """);

        // The bills: ids, amounts and dates from the month and the ordinal; two months after the last day stay open.
        _ = await Rodar(
            """
            INSERT INTO contas_pagar (id, organizacao_id, unidade_id, grupo_id, parcela, parcelas, tipo, descricao, categoria_id, valor_centavos, vence_em, pago_centavos, situacao, criada_por, criada_em, atualizada_em, competencia)
            SELECT c.id, @o, @u, c.id, 1, 1, 'avulsa', 'Conta ' || c.n || ' de ' || to_char(c.vence, 'MM/YYYY'), (@cats::uuid[])[1 + c.n % cardinality(@cats::uuid[])], c.valor, c.vence, CASE WHEN c.vence <= @ate THEN c.valor ELSE 0 END,
                   CASE WHEN c.vence <= @ate THEN 'paga' ELSE 'aberta' END, @dono, c.vence - 20, c.vence - 20, date_trunc('month', c.vence)::date
              FROM (SELECT md5(@u::uuid || m::date::text || n)::uuid AS id, n, m::date + (n * 7) % 28 AS vence, @base * (5 + n % 17) AS valor
                      FROM generate_series(date_trunc('month', @ini::date), date_trunc('month', @ate::date) + interval '2 months', interval '1 month') m CROSS JOIN generate_series(1, @n) n) c
            ON CONFLICT DO NOTHING
            """);
        _ = await Rodar(
            """
            INSERT INTO contas_pagar_pagamentos (id, organizacao_id, conta_id, valor_centavos, metodo, pago_em, usuario_id, criado_em, conta_financeira_id)
            SELECT md5(id || 'p')::uuid, organizacao_id, id, valor_centavos, 'boleto', vence_em, @dono, vence_em + interval '14 hours', md5(@u::uuid || 'banco')::uuid FROM contas_pagar WHERE situacao = 'paga'
            ON CONFLICT DO NOTHING
            """);

        // The ledger: one posting per settled lot, per closed shift and per paid bill, with the keys the product uses.
        _ = await Rodar(
            """
            INSERT INTO lancamentos_financeiros (id, organizacao_id, conta_id, valor_centavos, competencia, caixa_em, categoria_id, unidade_id, origem, origem_id, chave, motivo, usuario_id, criado_em)
            SELECT md5(l.chave || @u::uuid)::uuid, @o, l.conta, l.valor, l.dia, l.dia, l.categoria, @u, l.origem, l.origem_id, l.chave, l.motivo, @dono, l.dia + interval '16 hours'
              FROM (SELECT 'repasse' AS origem, lote_id AS origem_id, 'repasse:' || replace(lote_id::text, '-', '') AS chave, 'Repasse da operadora' AS motivo, md5(@u::uuid || 'banco')::uuid AS conta, sum(liquido_centavos)::bigint AS valor, recebido_em AS dia, NULL::uuid AS categoria
                      FROM contas_receber_baixas GROUP BY lote_id, recebido_em
                    UNION ALL
                    SELECT 'turno-caixa', id, 'turno-caixa:' || replace(id::text, '-', ''), 'Fechamento do turno de caixa', md5(@u::uuid || 'caixa')::uuid, contado_centavos, (fechado_em AT TIME ZONE @fuso)::date, NULL
                      FROM turnos_caixa WHERE contado_centavos > 0
                    UNION ALL
                    SELECT 'conta-pagar', g.id, 'conta-pagar:' || replace(g.id::text, '-', ''), c.descricao, g.conta_financeira_id, -g.valor_centavos, g.pago_em, c.categoria_id
                      FROM contas_pagar_pagamentos g JOIN contas_pagar c ON c.organizacao_id = g.organizacao_id AND c.id = g.conta_id) l
            ON CONFLICT DO NOTHING
            """);
        _ = await Rodar("UPDATE contas_financeiras c SET saldo_centavos = saldo_inicial_centavos + COALESCE((SELECT sum(valor_centavos) FROM lancamentos_financeiros l WHERE l.organizacao_id = c.organizacao_id AND l.conta_id = c.id), 0)");
    }
}
