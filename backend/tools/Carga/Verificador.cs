using System.Globalization;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Kernel;

namespace Flow4Tech.Carga;

internal sealed record Verificacao(string Casa, string Nome, string Esperado, string Obtido, bool Ok);

/// <summary>
/// Checks the volume set against itself, with queries that do not share code with the generator: the bill of every closed comanda equals its payments, the read base equals the operational tables
/// (totals, counts and day by day), the stock balance is the sum of its movements and the stored balance is the last one, the numbering has no gap, and the outbox holds no pending event. Also compares the
/// database with what the generator says it wrote (counts and sums), and, on request, replays the real rebuild of the read base and requires it to give back the same rows.
/// </summary>
internal sealed class Verificador(BancoDeCarga banco)
{
    private static readonly string[] TabelasDaBaseDeLeitura = ["relatorio_vendas_dia", "relatorio_pagamentos", "relatorio_comandas", "relatorio_itens_vendidos", "relatorio_turnos_caixa"];

    public async Task<List<Verificacao>> VerificarAsync(ContextoDeGeracao contexto, TotaisDaCasa esperado)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        ArgumentNullException.ThrowIfNull(esperado);
        var catalogo = contexto.Catalogo;
        var nome = catalogo.Casa.Nome;
        var ultimo = contexto.Perfil.UltimoDia;
        var primeiro = contexto.Perfil.PrimeiroDia;
        var fim = CurvaDeVolume.Instante(ultimo.AddDays(1), 5);
        var resultado = new List<Verificacao>();
        await using var tx = await banco.Tenant.BeginAsync(new OrganizationContext(catalogo.OrganizacaoId, catalogo.UnidadeId));
        (string, object)[] janela = [("de", primeiro), ("ate", ultimo), ("fim", fim), ("ini", CurvaDeVolume.Instante(primeiro, 0))];

        async Task Igual(string quando, string sql, long esperadoValor)
        {
            var obtido = await Sql.EscalarAsync(tx, sql, janela);
            resultado.Add(new Verificacao(nome, quando, esperadoValor.ToString(CultureInfo.InvariantCulture), obtido.ToString(CultureInfo.InvariantCulture), obtido == esperadoValor));
        }

        async Task Zero(string quando, string sql) => await Igual(quando, sql, 0);

        // What the generator says it wrote is what is there.
        await Igual("comandas do periodo", "SELECT count(*) FROM comandas WHERE dia_operacional BETWEEN @de AND @ate", esperado.Comandas);
        await Igual("comandas fechadas", "SELECT count(*) FROM comandas WHERE estado = 'fechada' AND dia_operacional BETWEEN @de AND @ate", esperado.Fechadas);
        await Igual("comandas canceladas", "SELECT count(*) FROM comandas WHERE estado = 'cancelada' AND dia_operacional BETWEEN @de AND @ate", esperado.Canceladas);
        await Igual("itens", "SELECT count(*) FROM itens_comanda i JOIN comandas c ON c.organizacao_id = i.organizacao_id AND c.id = i.comanda_id WHERE c.dia_operacional BETWEEN @de AND @ate", esperado.Itens);
        await Igual("itens cancelados", "SELECT count(*) FROM itens_comanda i JOIN comandas c ON c.organizacao_id = i.organizacao_id AND c.id = i.comanda_id WHERE i.estado = 'cancelado' AND c.dia_operacional BETWEEN @de AND @ate", esperado.ItensCancelados);
        await Igual("pagamentos", "SELECT count(*) FROM pagamentos p JOIN comandas c ON c.organizacao_id = p.organizacao_id AND c.id = p.comanda_id WHERE c.dia_operacional BETWEEN @de AND @ate", esperado.Pagamentos);
        await Igual("turnos de caixa", "SELECT count(*) FROM turnos_caixa WHERE aberto_em < @fim AND fechado_em IS NOT NULL AND aberto_em >= @ini", esperado.Turnos);
        await Igual("eventos de venda e caixa do outbox no periodo", "SELECT count(*) FROM outbox_eventos WHERE tipo IN ('comanda.aberta', 'comanda.fechada', 'comanda.cancelada', 'comanda.itens-vendidos', 'pagamento.registrado', 'caixa.aberto', 'caixa.fechado') AND ocorrido_em < @fim AND ocorrido_em >= @ini", esperado.Eventos);
        await Igual("total das comandas fechadas (centavos)", "SELECT COALESCE(sum(t.total), 0) FROM (SELECT c.id, i.consumo + CASE WHEN c.taxa_servico_removida THEN 0 ELSE round(i.consumo * c.taxa_servico_percentual / 100) END AS total FROM comandas c JOIN LATERAL (SELECT COALESCE(sum(quantidade * preco_centavos) FILTER (WHERE estado = 'lancado'), 0) AS consumo FROM itens_comanda WHERE organizacao_id = c.organizacao_id AND comanda_id = c.id) i ON true WHERE c.estado = 'fechada' AND c.dia_operacional BETWEEN @de AND @ate) t", esperado.TotalFechado);
        await Igual("total aplicado nos pagamentos (centavos)", "SELECT COALESCE(sum(p.aplicado_centavos), 0) FROM pagamentos p JOIN comandas c ON c.organizacao_id = p.organizacao_id AND c.id = p.comanda_id WHERE c.dia_operacional BETWEEN @de AND @ate", esperado.TotalAplicado);
        await Igual("maior dia (comandas)", "SELECT COALESCE(max(n), 0) FROM (SELECT count(*) AS n FROM comandas WHERE dia_operacional BETWEEN @de AND @ate GROUP BY dia_operacional) d", esperado.MaximoNoDia);

        // Internal consistency, valid for history and for what the load scenarios add afterwards.
        await Zero("comandas fechadas cuja soma dos pagamentos difere da conta", "SELECT count(*) FROM comandas c JOIN LATERAL (SELECT COALESCE(sum(quantidade * preco_centavos) FILTER (WHERE estado = 'lancado'), 0) AS consumo FROM itens_comanda WHERE organizacao_id = c.organizacao_id AND comanda_id = c.id) i ON true WHERE c.estado = 'fechada' AND i.consumo + CASE WHEN c.taxa_servico_removida THEN 0 ELSE round(i.consumo * c.taxa_servico_percentual / 100) END <> COALESCE((SELECT sum(aplicado_centavos) FROM pagamentos WHERE organizacao_id = c.organizacao_id AND comanda_id = c.id), 0)");
        await Zero("dias com numeracao com buraco ou diferente da tabela de numeracao", "SELECT count(*) FROM (SELECT c.dia_operacional, count(*) AS n, max(c.numero) AS maior, min(c.numero) AS menor FROM comandas c GROUP BY c.dia_operacional) d LEFT JOIN comanda_numeracao u ON u.dia_operacional = d.dia_operacional WHERE d.n <> d.maior OR d.menor <> 1 OR u.ultimo IS DISTINCT FROM d.maior");

        // Read base against the operational tables, by total and day by day.
        await Igual("base de leitura: comandas", "SELECT count(*) FROM relatorio_comandas WHERE dia BETWEEN @de AND @ate", esperado.Comandas);
        await Igual("base de leitura: total das comandas fechadas", "SELECT COALESCE(sum(total_centavos), 0) FROM relatorio_comandas WHERE estado = 'fechada' AND dia BETWEEN @de AND @ate", esperado.TotalFechado);
        await Igual("base de leitura: pagamentos", "SELECT count(*) FROM relatorio_pagamentos rp JOIN comandas c ON c.organizacao_id = rp.organizacao_id AND c.id = rp.comanda_id WHERE c.dia_operacional BETWEEN @de AND @ate", esperado.Pagamentos);
        await Igual("base de leitura: vendas por dia (aplicado)", "SELECT COALESCE(sum(aplicado_centavos + estornado_centavos), 0) FROM relatorio_vendas_dia WHERE dia BETWEEN @de AND @ate", esperado.TotalAplicado);
        await Zero("dias em que a base de leitura difere dos pagamentos", "SELECT count(*) FROM (SELECT d.dia FROM (SELECT dia, sum(aplicado_centavos + estornado_centavos) AS v FROM relatorio_vendas_dia WHERE dia BETWEEN @de AND @ate GROUP BY dia) d FULL JOIN (SELECT ((registrado_em AT TIME ZONE 'America/Sao_Paulo') - interval '5 hours')::date AS dia, sum(aplicado_centavos) AS v FROM pagamentos WHERE registrado_em < @fim AND registrado_em >= @ini GROUP BY 1) p ON p.dia = d.dia WHERE d.v IS DISTINCT FROM p.v) x");
        await Zero("dias em que as comandas fechadas da base de leitura diferem do operacional", "SELECT count(*) FROM (SELECT d.dia FROM (SELECT dia, count(*) AS n, sum(total_centavos) AS v FROM relatorio_comandas WHERE estado = 'fechada' AND dia BETWEEN @de AND @ate GROUP BY dia) d FULL JOIN (SELECT ((fechada_em AT TIME ZONE 'America/Sao_Paulo') - interval '5 hours')::date AS dia, count(*) AS n FROM comandas WHERE estado = 'fechada' AND dia_operacional BETWEEN @de AND @ate GROUP BY 1) o ON o.dia = d.dia WHERE d.n IS DISTINCT FROM o.n) x");
        await Igual("base de leitura: itens vendidos (quantidade de linhas)", "SELECT count(*) FROM relatorio_itens_vendidos WHERE dia BETWEEN @de AND @ate", esperado.Itens - esperado.ItensCancelados - await ItensDeCanceladasAsync(tx, janela));
        await Igual("base de leitura: receita dos itens = total sem taxa das comandas fechadas", "SELECT COALESCE(sum(receita_centavos), 0) FROM relatorio_itens_vendidos WHERE dia BETWEEN @de AND @ate", await Sql.EscalarAsync(tx, "SELECT COALESCE(sum(i.quantidade * i.preco_centavos), 0) FROM itens_comanda i JOIN comandas c ON c.organizacao_id = i.organizacao_id AND c.id = i.comanda_id WHERE i.estado = 'lancado' AND c.estado = 'fechada' AND c.dia_operacional BETWEEN @de AND @ate", janela));
        await Igual("base de leitura: turnos de caixa", "SELECT count(*) FROM relatorio_turnos_caixa WHERE dia BETWEEN @de AND @ate", esperado.Turnos);
        await Igual("base de leitura: caixa esperado (centavos)", "SELECT COALESCE(sum(esperado_centavos), 0) FROM relatorio_turnos_caixa WHERE dia BETWEEN @de AND @ate", await Sql.EscalarAsync(tx, "SELECT COALESCE(sum(esperado_centavos), 0) FROM turnos_caixa WHERE fechado_em IS NOT NULL AND aberto_em < @fim AND aberto_em >= @ini", janela));

        // Stock: the balance is the sum of the movements, the stored balance is the last one, nothing negative, no gap in the sequence.
        await Zero("estoque: movimentos cujo saldo nao e o anterior mais a quantidade (ou sequencia com buraco)", "SELECT count(*) FROM (SELECT saldo_quantidade, quantidade, sequencia, saldo_valor_centavos, valor_centavos, lag(saldo_quantidade, 1, 0) OVER w AS ant, lag(sequencia, 1, 0) OVER w AS seq_ant, lag(saldo_valor_centavos, 1, 0) OVER w AS ant_valor FROM estoque_movimentos WINDOW w AS (PARTITION BY unidade_id, insumo_id ORDER BY sequencia)) m WHERE saldo_quantidade <> ant + quantidade OR sequencia <> seq_ant + 1 OR saldo_valor_centavos <> ant_valor + valor_centavos");
        await Zero("estoque: saldos guardados diferentes do ultimo movimento", "SELECT count(*) FROM estoque_saldos s JOIN LATERAL (SELECT saldo_quantidade, saldo_valor_centavos, sequencia FROM estoque_movimentos m WHERE m.organizacao_id = s.organizacao_id AND m.unidade_id = s.unidade_id AND m.insumo_id = s.insumo_id ORDER BY sequencia DESC LIMIT 1) u ON true WHERE u.saldo_quantidade <> s.quantidade OR u.saldo_valor_centavos <> s.valor_centavos OR u.sequencia <> s.ultima_sequencia");
        await Zero("estoque: insumos movimentados sem saldo guardado", "SELECT count(DISTINCT m.insumo_id) FROM estoque_movimentos m LEFT JOIN estoque_saldos s ON s.organizacao_id = m.organizacao_id AND s.unidade_id = m.unidade_id AND s.insumo_id = m.insumo_id WHERE s.insumo_id IS NULL");
        await Zero("estoque: saldos negativos", "SELECT count(*) FROM estoque_saldos WHERE quantidade < 0 OR valor_centavos < 0");

        // Outbox: history is consumed; nothing pending from it.
        await Zero("outbox: eventos de venda e caixa do periodo ainda pendentes", "SELECT count(*) FROM outbox_eventos WHERE tipo IN ('comanda.aberta', 'comanda.fechada', 'comanda.cancelada', 'comanda.itens-vendidos', 'pagamento.registrado', 'caixa.aberto', 'caixa.fechado') AND processado_em IS NULL AND falhou_em IS NULL AND ocorrido_em < @fim");
        return resultado;
    }

    private static async Task<long> ItensDeCanceladasAsync(TenantTransaction tx, (string, object)[] janela) =>
        await Sql.EscalarAsync(tx, "SELECT count(*) FROM itens_comanda i JOIN comandas c ON c.organizacao_id = i.organizacao_id AND c.id = i.comanda_id WHERE i.estado = 'lancado' AND c.estado <> 'fechada' AND c.dia_operacional BETWEEN @de AND @ate", janela);

    /// <summary>
    /// Runs the product's own rebuild of the read base (<c>POST /relatorios/reconstruir</c>, the owner's session) and requires the six tables to come back identical to what the generator wrote.
    /// Needs the API of the same database; meant for the small profile (the rebuild replays every event of the organization in one request).
    /// </summary>
    public async Task<List<Verificacao>> ReconstruirEComparar(CasaSemeada casa, string apiBase, string senha)
    {
        ArgumentNullException.ThrowIfNull(casa);
        var catalogo = casa.Catalogo;
        var nome = catalogo.Casa.Nome;
        var antes = await InstantaneoAsync(catalogo);
        using var http = new HttpClient { BaseAddress = new Uri(apiBase), Timeout = TimeSpan.FromMinutes(30) };
        http.DefaultRequestHeaders.Add("X-F4T-Csrf", "1");
        using var login = await http.PostAsJsonAsync("/login", new { email = casa.EmailDoDono, senha });
        _ = login.EnsureSuccessStatusCode();
        var sessao = await login.Content.ReadFromJsonAsync<SessaoDoLogin>() ?? throw new InvalidOperationException("login without a body");
        using var pedido = new HttpRequestMessage(HttpMethod.Post, "/relatorios/reconstruir");
        pedido.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", sessao.AccessToken);
        var cronometro = System.Diagnostics.Stopwatch.StartNew();
        using var resposta = await http.SendAsync(pedido);
        var corpo = await resposta.Content.ReadAsStringAsync();
        cronometro.Stop();
        var resultado = new List<Verificacao> { new(nome, "reconstrucao da base de leitura respondeu 200", "200", ((int)resposta.StatusCode).ToString(CultureInfo.InvariantCulture) + " " + corpo, resposta.IsSuccessStatusCode) };
        if (!resposta.IsSuccessStatusCode)
        {
            return resultado;
        }

        var depois = await InstantaneoAsync(catalogo);
        foreach (var tabela in TabelasDaBaseDeLeitura)
        {
            resultado.Add(new Verificacao(nome, $"reconstrucao devolve as mesmas linhas de {tabela}", antes[tabela], depois[tabela], antes[tabela] == depois[tabela]));
        }

        resultado.Add(new Verificacao(nome, "tempo da reconstrucao (s)", "-", cronometro.Elapsed.TotalSeconds.ToString("F1", CultureInfo.InvariantCulture), true));
        return resultado;
    }

    private async Task<Dictionary<string, string>> InstantaneoAsync(CatalogoDeVolume catalogo)
    {
        await using var tx = await banco.Tenant.BeginAsync(new OrganizationContext(catalogo.OrganizacaoId, catalogo.UnidadeId));
        var consultas = new Dictionary<string, string>
        {
            ["relatorio_vendas_dia"] = "SELECT COALESCE(string_agg(t::text, '|' ORDER BY t::text), '') FROM relatorio_vendas_dia t",
            ["relatorio_pagamentos"] = "SELECT COALESCE(string_agg(t::text, '|' ORDER BY t::text), '') FROM relatorio_pagamentos t",
            ["relatorio_comandas"] = "SELECT COALESCE(string_agg(t::text, '|' ORDER BY t::text), '') FROM relatorio_comandas t",
            ["relatorio_itens_vendidos"] = "SELECT COALESCE(string_agg(t::text, '|' ORDER BY t::text), '') FROM relatorio_itens_vendidos t",
            ["relatorio_turnos_caixa"] = "SELECT COALESCE(string_agg(t::text, '|' ORDER BY t::text), '') FROM relatorio_turnos_caixa t",
        };
        var instantaneo = new Dictionary<string, string>();
        foreach (var (tabela, sql) in consultas)
        {
            var linhas = await Sql.LerAsync(tx, sql);
            instantaneo[tabela] = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes((string)linhas[0][0]!)));
        }

        return instantaneo;
    }

    private sealed record SessaoDoLogin(string AccessToken);
}
