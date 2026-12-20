using System.Globalization;
using Npgsql;

namespace Flow4Tech.Legado;

/// <summary>
/// The old database, opened the way the database itself keeps it read-only: the session starts with <c>default_transaction_read_only=on</c>, everything runs in ONE <c>REPEATABLE READ</c> transaction (a single
/// snapshot, so the lists agree with each other) that is checked to be read-only before the first query, and the transaction is always rolled back. A write attempt, from here or from a bug, is answered by PostgreSQL
/// itself (SQLSTATE 25006). Every query filters by tenant in its own text, tables that have no tenant column of their own through the parent they belong to. The session also sets <c>app.tenant_id</c>, which
/// the old system's row-level security policies read (a restored copy keeps them), so the read works with a plain role as well as with a privileged one.
/// </summary>
internal sealed class BancoAntigo : IAsyncDisposable
{
    private readonly NpgsqlConnection _conexao;
    private readonly NpgsqlTransaction _transacao;
    private readonly long _tenant;

    private BancoAntigo(NpgsqlConnection conexao, NpgsqlTransaction transacao, long tenant)
    {
        _conexao = conexao;
        _transacao = transacao;
        _tenant = tenant;
    }

    internal NpgsqlConnection Conexao => _conexao;

    public static async Task<BancoAntigo> AbrirAsync(string url, long tenant, Func<string, string?> ambiente, string copiaRestaurada)
    {
        var construtor = Flow4Tech.Legado.Conexao.Construir(url);
        Flow4Tech.Legado.Conexao.ExigirLocal(construtor, ambiente);
        Flow4Tech.Legado.Conexao.ExigirCopia(construtor, copiaRestaurada);
        construtor.Options = "-c default_transaction_read_only=on";
        construtor.ApplicationName = "flow4tech-legado";
        construtor.Pooling = false;
        var conexao = new NpgsqlConnection(construtor.ConnectionString);
        await conexao.OpenAsync();
        try
        {
            var transacao = await conexao.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead);
            await using (var somenteLeitura = new NpgsqlCommand("SET TRANSACTION READ ONLY", conexao, transacao))
            {
                _ = await somenteLeitura.ExecuteNonQueryAsync();
            }

            var banco = new BancoAntigo(conexao, transacao, tenant);
            if (await Flow4Tech.Legado.Conexao.LerAsync(conexao, transacao, "SHOW transaction_read_only", l => l.GetString(0)) is not ["on"])
            {
                throw new ErroDeUsoException("O banco antigo não ficou em modo somente leitura: nada foi lido.");
            }

            _ = await Flow4Tech.Legado.Conexao.EscalarAsync(conexao, transacao, "SELECT 1 FROM set_config('app.tenant_id', @t, true)", ("t", tenant.ToString(CultureInfo.InvariantCulture)));
            return banco;
        }
        catch
        {
            await conexao.DisposeAsync();
            throw;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _transacao.RollbackAsync();
        await _transacao.DisposeAsync();
        await _conexao.DisposeAsync();
    }

    private Task<List<T>> LerAsync<T>(string texto, Func<NpgsqlDataReader, T> mapear) =>
        Flow4Tech.Legado.Conexao.LerAsync(_conexao, _transacao, texto, mapear, ("t", _tenant));

    internal Task<long> EscalarAsync(string texto, params (string Nome, object? Valor)[] parametros) =>
        Flow4Tech.Legado.Conexao.EscalarAsync(_conexao, _transacao, texto, [("t", _tenant), .. parametros]);

    internal Task<List<T>> LerAsync<T>(string texto, Func<NpgsqlDataReader, T> mapear, params (string Nome, object? Valor)[] parametros) =>
        Flow4Tech.Legado.Conexao.LerAsync(_conexao, _transacao, texto, mapear, [("t", _tenant), .. parametros]);

    private static string? Texto(NpgsqlDataReader l, int i) => l.IsDBNull(i) ? null : l.GetString(i);

    private static long? Longo(NpgsqlDataReader l, int i) => l.IsDBNull(i) ? null : l.GetInt64(i);

    private static decimal? Decimal(NpgsqlDataReader l, int i) => l.IsDBNull(i) ? null : l.GetDecimal(i);

    private static DateTime? Instante(NpgsqlDataReader l, int i) => l.IsDBNull(i) ? null : l.GetDateTime(i);

    public async Task<DadosDoAntigo> LerTudoAsync() => new(
        _tenant,
        await LerAsync("SELECT id::bigint, nome, parent_id::bigint, ativo FROM categorias WHERE tenant_id = @t ORDER BY id", l => new CategoriaAntiga(l.GetInt64(0), Texto(l, 1), Longo(l, 2), l.GetBoolean(3))),
        await LerAsync(
            "SELECT i.id::bigint, i.nome, i.categoria_id::bigint, i.unidade_base, i.custo_medio, i.estoque_atual, i.ativo, i.ean, "
            + "(SELECT m.saldo_apos FROM movimentos_estoque m WHERE m.insumo_id = i.id AND m.tenant_id = @t ORDER BY m.id DESC LIMIT 1), i.estoque_reservado "
            + "FROM insumos i WHERE i.tenant_id = @t ORDER BY i.id",
            l => new InsumoAntigo(l.GetInt64(0), Texto(l, 1), Longo(l, 2), Texto(l, 3), Decimal(l, 4), l.GetDecimal(5), l.GetBoolean(6), Texto(l, 7), Decimal(l, 8), l.GetDecimal(9))),
        await LerAsync("SELECT id::bigint, nome, categoria_id::bigint, preco_venda, ativo FROM produtos WHERE tenant_id = @t ORDER BY id", l => new ProdutoAntigo(l.GetInt64(0), Texto(l, 1), Longo(l, 2), Decimal(l, 3), l.GetBoolean(4))),
        await LerAsync(
            "SELECT f.id::bigint, f.produto_id::bigint, f.insumo_id::bigint, f.quantidade FROM ficha_tecnica f JOIN produtos p ON p.id = f.produto_id AND p.tenant_id = @t WHERE f.tenant_id = @t ORDER BY f.id",
            l => new FichaAntiga(l.GetInt64(0), l.GetInt64(1), l.GetInt64(2), l.GetDecimal(3))),
        await LerAsync("SELECT id::bigint, nome, telefone, email, cnpj, ativo FROM fornecedores WHERE tenant_id = @t ORDER BY id", l => new FornecedorAntigo(l.GetInt64(0), Texto(l, 1), Texto(l, 2), Texto(l, 3), Texto(l, 4), l.GetBoolean(5))),
        await LerAsync("SELECT id::bigint, nome, tipo, padrao, ativo FROM metodos_pagamento WHERE tenant_id = @t ORDER BY id", l => new MetodoAntigo(l.GetInt64(0), Texto(l, 1), Texto(l, 2), l.GetBoolean(3), l.GetBoolean(4))),
        await LerAsync("SELECT id::bigint, nome, ativo FROM garcons WHERE tenant_id = @t ORDER BY id", l => new GarcomAntigo(l.GetInt64(0), Texto(l, 1), l.GetBoolean(2))),
        await LerAsync(
            "SELECT u.id::bigint, u.name, u.username, u.email, u.is_active, u.is_owner, p.name FROM system_users u LEFT JOIN profiles p ON p.id = u.profile_id AND p.tenant_id = @t WHERE u.tenant_id = @t ORDER BY u.id",
            l => new UsuarioAntigo(l.GetInt64(0), Texto(l, 1), Texto(l, 2), Texto(l, 3), l.GetBoolean(4), l.GetBoolean(5), Texto(l, 6))),
        await LerAsync("SELECT id::bigint, status, total, data_fechamento, garcom_id::bigint, desconto_percentual, desconto_valor FROM comandas WHERE tenant_id = @t ORDER BY id", l => new ComandaAntiga(l.GetInt64(0), l.GetString(1), Decimal(l, 2), Instante(l, 3), l.GetInt64(4), Decimal(l, 5), Decimal(l, 6))),
        await LerAsync(
            "SELECT i.comanda_id::bigint, i.produto_id::bigint, i.quantidade, i.preco_unitario, i.cortesia, i.cancelado, i.estornado FROM itens_comanda i JOIN comandas c ON c.id = i.comanda_id AND c.tenant_id = @t WHERE i.tenant_id = @t ORDER BY i.id",
            l => new ItemAntigo(l.GetInt64(0), l.GetInt64(1), l.GetDecimal(2), l.GetDecimal(3), l.GetBoolean(4), l.GetBoolean(5), l.GetBoolean(6))),
        await LerAsync(
            "SELECT p.comanda_id::bigint, p.metodo_id::bigint, p.valor FROM pagamentos p JOIN comandas c ON c.id = p.comanda_id AND c.tenant_id = @t WHERE p.tenant_id = @t ORDER BY p.id",
            l => new PagamentoAntigo(l.GetInt64(0), l.GetInt64(1), l.GetDecimal(2))),
        await LerAsync(
            "SELECT m.id::bigint, m.garcom_id::bigint, m.comanda_id::bigint, m.valor, m.pago, m.created_at, c.status, c.data_fechamento FROM comissoes_garcom m JOIN comandas c ON c.id = m.comanda_id AND c.tenant_id = @t WHERE m.tenant_id = @t ORDER BY m.id",
            l => new ComissaoAntiga(l.GetInt64(0), l.GetInt64(1), l.GetInt64(2), l.GetDecimal(3), l.GetBoolean(4), l.GetDateTime(5), l.GetString(6), Instante(l, 7))),
        await LerAsync(
            "SELECT id::bigint, fornecedor_id::bigint, data_compra, numero_nota, total, status, tipo_compra, data_prevista_recebimento, data_real_recebimento FROM compras WHERE tenant_id = @t ORDER BY id",
            l => new CompraAntiga(l.GetInt64(0), Longo(l, 1), l.GetFieldValue<DateOnly>(2), Texto(l, 3), l.GetDecimal(4), l.GetString(5), l.GetString(6), l.IsDBNull(7) ? null : l.GetFieldValue<DateOnly>(7), l.IsDBNull(8) ? null : l.GetFieldValue<DateOnly>(8))),
        await LerAsync(
            "SELECT i.compra_id::bigint, i.insumo_id::bigint, i.quantidade, i.custo_unitario, i.custo_total FROM itens_compra i JOIN compras c ON c.id = i.compra_id AND c.tenant_id = @t WHERE i.tenant_id = @t ORDER BY i.id",
            l => new ItemDeCompraAntigo(l.GetInt64(0), l.GetInt64(1), l.GetDecimal(2), l.GetDecimal(3), l.GetDecimal(4))),
        await LerAsync("SELECT id::bigint, compra_id::bigint, fornecedor_id::bigint, valor, data_vencimento, status, observacao FROM contas_pagar WHERE tenant_id = @t ORDER BY id", l => new ContaAntiga(l.GetInt64(0), Longo(l, 1), Longo(l, 2), l.GetDecimal(3), l.GetFieldValue<DateOnly>(4), l.GetString(5), Texto(l, 6))),
        (int)await EscalarAsync("SELECT count(*) FROM caixa_sessoes WHERE tenant_id = @t AND status = 'aberta'"));
}
