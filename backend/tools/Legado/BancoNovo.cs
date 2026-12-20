using System.Globalization;
using Npgsql;

namespace Flow4Tech.Legado;

/// <summary>One register of the new system, by the same natural key the mapping uses.</summary>
internal sealed record ItemNovo(string Chave, string NovoId, string Rotulo, long? Valor, decimal? Quantidade);

/// <summary>
/// The new system, read through its own application credential (row-level security limits it to the organization) in a read-only transaction. It never writes: the load is done by the product's importers.
/// </summary>
internal static class BancoNovo
{
    public static async Task<Dictionary<string, List<ItemNovo>>> LerAsync(string url, Guid organizacao, Guid unidade)
    {
        var construtor = Conexao.Construir(url);
        construtor.Options = "-c default_transaction_read_only=on";
        construtor.ApplicationName = "flow4tech-legado-conferencia";
        construtor.Pooling = false;
        await using var conexao = new NpgsqlConnection(construtor.ConnectionString);
        await conexao.OpenAsync();
        await using var tx = await conexao.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead);
        if (await Conexao.LerAsync(conexao, tx, "SHOW transaction_read_only", l => l.GetString(0)) is not ["on"])
        {
            throw new ErroDeUsoException("O banco novo não ficou em modo somente leitura: nada foi lido.");
        }

        _ = await Conexao.EscalarAsync(conexao, tx, "SELECT 1 FROM set_config('app.organizacao_id', @o, true)", ("o", organizacao.ToString("D")));
        var u = ("u", (object?)unidade);
        var resultado = new Dictionary<string, List<ItemNovo>>(StringComparer.Ordinal)
        {
            [Entidades.Categoria] = await Conexao.LerAsync(conexao, tx, "SELECT id, nome FROM categorias ORDER BY nome", l => new ItemNovo(Texto.Chave(l.GetString(1)), l.GetGuid(0).ToString("D"), l.GetString(1), null, null)),
            [Entidades.Produto] = await Conexao.LerAsync(conexao, tx, "SELECT id, codigo, nome, preco_centavos FROM produtos ORDER BY codigo", l => new ItemNovo(l.GetString(1), l.GetGuid(0).ToString("D"), l.GetString(2), l.GetInt64(3), null)),
            [Entidades.Insumo] = await Conexao.LerAsync(conexao, tx, "SELECT id, nome FROM insumos ORDER BY nome", l => new ItemNovo(Texto.Chave(l.GetString(1)), l.GetGuid(0).ToString("D"), l.GetString(1), null, null)),
            [Entidades.Saldo] = await Conexao.LerAsync(
                conexao,
                tx,
                "SELECT i.id, i.nome, s.quantidade, s.valor_centavos FROM estoque_saldos s JOIN insumos i ON i.organizacao_id = s.organizacao_id AND i.id = s.insumo_id WHERE s.unidade_id = @u AND s.quantidade <> 0 ORDER BY i.nome",
                l => new ItemNovo(Texto.Chave(l.GetString(1)), l.GetGuid(0).ToString("D"), l.GetString(1), l.GetInt64(3), l.GetDecimal(2)),
                u),
            [Entidades.Fornecedor] = await Conexao.LerAsync(conexao, tx, "SELECT id, nome FROM fornecedores ORDER BY nome", l => new ItemNovo(Texto.Chave(l.GetString(1)), l.GetGuid(0).ToString("D"), l.GetString(1), null, null)),
            [Entidades.Ficha] = await Conexao.LerAsync(
                conexao,
                tx,
                "SELECT f.id, p.nome, (SELECT count(*) FROM ficha_itens x WHERE x.organizacao_id = f.organizacao_id AND x.ficha_id = f.id), (SELECT coalesce(sum(x.quantidade), 0) FROM ficha_itens x WHERE x.organizacao_id = f.organizacao_id AND x.ficha_id = f.id) "
                + "FROM fichas f JOIN produtos p ON p.organizacao_id = f.organizacao_id AND p.id = f.id WHERE f.tipo = 'produto' ORDER BY p.nome",
                l => new ItemNovo(Texto.Chave(l.GetString(1)), l.GetGuid(0).ToString("D"), l.GetString(1), l.GetInt64(2), l.GetDecimal(3))),
            [Entidades.Comissao] = await Conexao.LerAsync(
                conexao,
                tx,
                "SELECT l.id, c.nome, l.origem_chave, l.valor_centavos FROM comissoes_lancamentos l JOIN colaboradores c ON c.organizacao_id = l.organizacao_id AND c.usuario_id = l.garcom_id WHERE l.tipo = 'legado' AND l.situacao <> 'excluida' ORDER BY l.id",
                l => new ItemNovo(Texto.Chave(l.GetString(1)) + "|" + l.GetString(2), l.GetGuid(0).ToString("D"), l.GetString(1), l.GetInt64(3), null)),
            [Entidades.Conta] = await Conexao.LerAsync(
                conexao,
                tx,
                "SELECT p.id, i.chave, p.valor_centavos FROM contas_pagar_importadas i JOIN contas_pagar p ON p.organizacao_id = i.organizacao_id AND p.id = i.conta_id WHERE p.situacao <> 'cancelada' ORDER BY i.chave",
                l => new ItemNovo(l.GetString(1), l.GetGuid(0).ToString("D"), l.GetString(1), l.GetInt64(2), null)),
            [Entidades.Dia] = await Conexao.LerAsync(
                conexao,
                tx,
                "SELECT d.dia, d.total_centavos, (SELECT count(*) FROM relatorio_legado_linhas l WHERE l.organizacao_id = d.organizacao_id AND l.unidade_id = d.unidade_id AND l.dia = d.dia) FROM relatorio_legado_dias d WHERE d.unidade_id = @u ORDER BY d.dia",
                l => new ItemNovo(Texto.Data(l.GetFieldValue<DateOnly>(0)), l.GetFieldValue<DateOnly>(0).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Texto.Data(l.GetFieldValue<DateOnly>(0)), l.GetInt64(1), l.GetInt64(2)),
                u),
        };
        await tx.RollbackAsync();
        return resultado;
    }
}
