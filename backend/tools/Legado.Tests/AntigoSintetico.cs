using Flow4Tech.Isolation.Tests;
using Npgsql;

namespace Flow4Tech.Legado.Tests;

/// <summary>
/// A synthetic copy of the old database, awkward on purpose: nulls, duplicate names (with and without case and accents), inactive registers, units the new system lacks, recipes with missing or inactive
/// supplies, days whose breakdown does not add up, accents, quantities with three and four decimals, a bill without supplier. Tenant 4 is the restaurant; tenants 1 to 3 carry the "OUTRO" markers that must never leave.
/// Free-text columns carry recognizable "SEGREDO" values, and every table has a row of another tenant that points into tenant 4 (or the other way round).
/// </summary>
internal sealed class AntigoSintetico
{
    public const long Tenant = 4;

    public const string HashDaSenha = "$2b$12$HASHSECRETOVALORBCRYPTnaoDeveSairNuncaXYZ";

    public const string MarcadorDeOutros = "OUTRO-T2";

    public required string DonoUrl { get; init; }

    public required string Banco { get; init; }

    public static async Task<AntigoSintetico> CriarAsync(PostgresFixture postgres, bool comRls = false)
    {
        ArgumentNullException.ThrowIfNull(postgres);
        var banco = await postgres.CreateEmptyDatabaseAsync();
        await using var conexao = new NpgsqlConnection(banco.OwnerConnectionString);
        await conexao.OpenAsync();
        foreach (var texto in new[] { SchemaAntigo.Tabelas, Dados, comRls ? SchemaAntigo.Rls : "SELECT 1" })
        {
            await using var comando = Sql.Comando(conexao, texto);
            _ = await comando.ExecuteNonQueryAsync();
        }

        return new AntigoSintetico { DonoUrl = banco.OwnerConnectionString, Banco = new NpgsqlConnectionStringBuilder(banco.OwnerConnectionString).Database! };
    }

    /// <summary>Runs a literal SQL text as the owner (a change of the synthetic data a test needs).</summary>
    public async Task ExecutarAsync(string sql)
    {
        await using var conexao = new NpgsqlConnection(DonoUrl);
        await conexao.OpenAsync();
        await using var comando = Sql.Comando(conexao, sql);
        _ = await comando.ExecuteNonQueryAsync();
    }

    /// <summary>A fingerprint of every row of every table, read as the owner (RLS off in the variant that uses it): equal before and after means nothing was written.</summary>
    public async Task<string> ImpressaoAsync()
    {
        await using var conexao = new NpgsqlConnection(DonoUrl);
        await conexao.OpenAsync();
        var partes = new List<string>();
        foreach (var tabela in new[] { "tenants", "categorias", "insumos", "produtos", "ficha_tecnica", "fornecedores", "garcons", "metodos_pagamento", "profiles", "system_users", "comandas", "itens_comanda", "pagamentos", "comissoes_garcom", "compras", "itens_compra", "contas_pagar", "movimentos_estoque", "caixa_sessoes", "notificacoes" })
        {
            await using var comando = Sql.Comando(conexao, $"SELECT md5(coalesce(string_agg(x::text, '|' ORDER BY x::text), '')) FROM {tabela} x");
            partes.Add(tabela + "=" + (string)(await comando.ExecuteScalarAsync())!);
        }

        return string.Join(';', partes);
    }

    /// <summary>Every text value of tenant 4 in a column that is free text or personal (not a status or a unit code): what the anonymous output must not contain.</summary>
    public async Task<List<string>> ValoresDeTextoAsync()
    {
        await using var conexao = new NpgsqlConnection(DonoUrl);
        await conexao.OpenAsync();
        var colunas = new List<(string Tabela, string Coluna)>();
        await using (var comando = Sql.Comando(conexao, "SELECT table_name, column_name FROM information_schema.columns WHERE table_schema = 'public' AND data_type IN ('character varying', 'text') AND table_name NOT IN ('tenants') AND table_name IN (SELECT table_name FROM information_schema.columns WHERE column_name = 'tenant_id') ORDER BY 1, 2"))
        await using (var leitor = await comando.ExecuteReaderAsync())
        {
            while (await leitor.ReadAsync())
            {
                colunas.Add((leitor.GetString(0), leitor.GetString(1)));
            }
        }

        var codigos = new HashSet<string>(["status", "tipo", "tipo_compra", "unidade_base", "tipo_identificacao", "motivo", "motivo_cancelamento", "password_hash"]);
        var valores = new List<string>();
        foreach (var (tabela, coluna) in colunas.Where(c => !codigos.Contains(c.Coluna)))
        {
            await using var comando = Sql.Comando(conexao, $"SELECT DISTINCT {coluna} FROM {tabela} WHERE tenant_id = {Tenant} AND {coluna} IS NOT NULL");
            await using var leitor = await comando.ExecuteReaderAsync();
            while (await leitor.ReadAsync())
            {
                valores.Add(leitor.GetString(0).Trim());
            }
        }

        return [.. valores.Where(v => v.Length >= 4).Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    private const string Dados = """
        INSERT INTO tenants (id, nome_fantasia, cnpj) VALUES (1, 'Padrao', NULL), (2, 'OUTRO-T2 Matchpoint', '11111111000111'), (3, 'Flow4Tech', NULL), (4, 'Matchpoint Real', '22222222000122');

        INSERT INTO categorias (id, tenant_id, nome, parent_id, ativo) VALUES
          (101, 4, 'Bebidas', NULL, true), (102, 4, 'Cervejas', 101, true), (103, 4, 'Sobremesas', NULL, true), (104, 4, 'Café da Manhã', NULL, true),
          (105, 4, 'Lanches', NULL, true), (106, 4, 'LANCHES ', NULL, true), (107, 4, 'Obsoleta Xyz', NULL, false), (108, 4, 'Descontinuada', NULL, false),
          (109, 4, 'Pratos', 102, true), (110, 4, 'Mercearia', NULL, true), (111, 4, 'Ocioso Dd', NULL, true), (112, 4, repeat('Z', 100), NULL, true),
          (901, 2, 'OUTRO-T2 Categoria', NULL, true), (902, 2, 'OUTRO-T2 Pai', 101, true);

        INSERT INTO insumos (id, tenant_id, nome, categoria_id, unidade_base, custo_medio, estoque_atual, ativo, ean) VALUES
          (301, 4, 'Farinha de trigo', 110, 'QUILOGRAMA', 4.5000, 12.5000, true, NULL),
          (302, 4, 'Queijo Muçarela', 110, 'GRAMA', 0.0450, 3000.0000, true, NULL),
          (303, 4, 'Limão', 110, 'UNIDADE', 0.8000, 40.0000, true, NULL),
          (304, 4, 'Óleo de Soja', 110, 'LITRO', 9.9000, 2.5000, true, NULL),
          (305, 4, 'Fermento', 110, 'CAIXA', 5.0000, 3.0000, true, NULL),
          (306, 4, 'Sal Fino', 110, '', 2.0000, 1.0000, true, NULL),
          (307, 4, 'Avulso Pl', NULL, 'UNIDADE', 1.0000, 1.0000, true, NULL),
          (308, 4, 'Açúcar', 110, 'GRAMA', 0.0033, 1111.0000, true, NULL),
          (309, 4, 'Manteiga', 110, 'UNIDADE', 8.0000, 0.1250, true, NULL),
          (310, 4, 'Creme de Leite', 110, 'UNIDADE', 3.0000, 2.5555, true, NULL),
          (311, 4, 'Aposentado Rt', 110, 'UNIDADE', 2.0000, 5.0000, false, NULL),
          (312, 4, 'Tomate', 110, 'UNIDADE', 1.0000, 10.0000, true, NULL),
          (313, 4, 'TOMATE', 110, 'UNIDADE', 1.0000, 10.0000, true, NULL),
          (314, 4, 'Saldo Devedor Xz', 110, 'UNIDADE', 1.0000, -3.0000, true, NULL),
          (315, 4, 'Brinde Xk', 110, 'UNIDADE', NULL, 4.0000, true, NULL),
          (316, 4, 'Conta Torta Zq', 110, 'UNIDADE', 2.0000, 10.0000, true, NULL),
          (317, 4, 'Vazio Qw', 110, 'UNIDADE', 1.0000, 0.0000, true, NULL),
          (318, 4, 'Café em Pó', 104, 'GRAMA', 0.0600, 500.0000, true, '7891234567895'),
          (319, 4, 'Codigo Torto Vb', 110, 'UNIDADE', 1.0000, 1.0000, true, 'ABC'),
          (320, 4, 'Meio Centavo', 110, 'UNIDADE', 0.0100, 0.5000, true, NULL),
          (911, 2, 'OUTRO-T2 Insumo', 901, 'UNIDADE', 1.0000, 99.0000, true, NULL);

        INSERT INTO produtos (id, tenant_id, nome, categoria_id, preco_venda, ativo) VALUES
          (201, 4, 'X-Burger', 105, 25.90, true), (202, 4, 'Chopp 300ml', 102, 9.50, true), (203, 4, 'Pudim', 103, 12.00, true), (204, 4, 'Pão de Queijo', 104, 19.00, true),
          (205, 4, 'Suco', 101, NULL, true), (206, 4, 'Café Expresso', 108, 6.50, true), (207, 4, 'Prato Feito', 109, 30.00, true), (208, 4, 'Solto Hj', NULL, 10.00, true),
          (209, 4, 'Retirado Mn', 101, 5.00, false), (210, 4, 'Chopp 300ml', 102, 9.90, true), (211, 4, 'Torta Cara', 103, 1000000.01, true), (212, 4, 'Água', 101, 0.00, true),
          (213, 4, '=SOMA(A1)', 103, 1.00, true), (214, 4, '+ Bacon', 103, 3.50, true), (215, 4, 'Pizza; Calabresa "G"', 103, 45.00, true),
          (921, 2, 'OUTRO-T2 Produto', 901, 1.00, true);

        INSERT INTO ficha_tecnica (id, tenant_id, produto_id, insumo_id, quantidade) VALUES
          (401, 4, 204, 301, 0.2500), (402, 4, 204, 302, 50.0000), (403, 4, 204, 303, 0.5000),
          (404, 4, 203, 309, 0.1250), (405, 4, 203, 303, 1.0000),
          (406, 4, 202, 304, 0.0050),
          (407, 4, 206, 318, 18.0000), (408, 4, 206, 311, 1.0000),
          (409, 4, 215, 305, 1.0000),
          (410, 4, 201, 303, 1.0000),
          (411, 4, 209, 303, 1.0000),
          (412, 4, 214, 911, 1.0000),
          (913, 2, 921, 911, 3.0000), (914, 2, 203, 301, 7.0000);

        INSERT INTO fornecedores (id, tenant_id, nome, telefone, email, ativo, cnpj) VALUES
          (501, 4, 'Distribuidora Boa Safra', '(11) 99999-0000', 'rui@boasafra.com', true, '11222333000181'),
          (502, 4, 'Hortifruti Santo Antônio', NULL, NULL, true, '12345678000100'),
          (503, 4, 'Fechada Ltda', NULL, NULL, false, NULL),
          (504, 4, 'A', NULL, NULL, true, NULL),
          (505, 4, 'Dupla Ltda', NULL, NULL, true, NULL),
          (506, 4, 'dupla  ltda', NULL, NULL, true, NULL),
          (507, 4, 'Fornecedor Telefone Longo', '1234567890123456789012345678901234567890', NULL, true, NULL),
          (931, 2, 'OUTRO-T2 Fornecedor', '(11) 90000-0000', 'outro@t2.com', true, '33333333000133');

        INSERT INTO garcons (id, tenant_id, nome, ativo) VALUES
          (601, 4, 'Maria Souza', true), (602, 4, 'João Pereira', true), (603, 4, 'Zé Saiu', false), (604, 4, 'Carla Dias', true), (605, 4, 'Ana Lima', true), (606, 4, 'ana lima', true),
          (941, 2, 'OUTRO-T2 Garçom', true);

        INSERT INTO metodos_pagamento (id, tenant_id, nome, ativo, tipo, padrao) VALUES
          (701, 4, 'Dinheiro Vivo', true, 'dinheiro', true), (702, 4, 'PIX da Casa', true, 'pix', true), (703, 4, 'Cartão Master Gold', true, 'credito', false), (704, 4, 'Vale Antigo', false, 'outro', false),
          (951, 2, 'OUTRO-T2 Método', true, 'outro', false);

        INSERT INTO profiles (id, tenant_id, name, description) VALUES (801, 4, 'Gerente Segredo', 'DESCRICAO-PERFIL-SEGREDO'), (961, 2, 'OUTRO-T2 Perfil', NULL);
        INSERT INTO system_users (id, tenant_id, profile_id, name, username, email, password_hash, is_active, is_owner) VALUES
          (901, 4, 801, 'Maria Souza', 'msouza.segredo', 'maria.segredo@exemplo.com', '$2b$12$HASHSECRETOVALORBCRYPTnaoDeveSairNuncaXYZ', true, false),
          (902, 4, NULL, 'Dono da Casa', 'dono.segredo', 'dono.segredo@casa.com', '$2b$12$HASHSECRETOVALORBCRYPTnaoDeveSairNuncaXYZ', true, true),
          (971, 2, NULL, 'OUTRO-T2 Usuário', 'outro.t2', 'outro@t2.com', '$2b$12$OUTROHASH', true, true);

        INSERT INTO comandas (id, tenant_id, numero_dia, identificacao, tipo_identificacao, garcom_id, status, pessoas, desconto_valor, total, data_fechamento) VALUES
          (1001, 4, 1, 'IDENT-SEGREDO-1001', 'nome', 601, 'fechada', 'PESSOAS-SEGREDO', NULL, 100.00, '2025-11-10 15:00:00'),
          (1002, 4, 2, 'Mesa 7 SEGREDO', 'mesa', 602, 'fechada', NULL, NULL, 15.00, '2025-11-10 18:00:00'),
          (1003, 4, 1, 'IDENT-SEGREDO-1003', 'nome', 601, 'fechada', NULL, 5.00, 50.00, '2025-11-11 20:00:00'),
          (1004, 4, 2, 'IDENT-SEGREDO-1004', 'nome', 602, 'fechada', NULL, NULL, 20.00, '2025-11-12 02:30:00'),
          (1005, 4, 3, 'IDENT-SEGREDO-1005', 'nome', 601, 'fechada', NULL, NULL, 30.00, '2025-11-12 06:00:00'),
          (1006, 4, 1, 'IDENT-SEGREDO-1006', 'nome', 602, 'fechada', NULL, NULL, 25.00, '2025-11-13 15:00:00'),
          (1008, 4, 1, 'IDENT-SEGREDO-1008', 'nome', 601, 'fechada', NULL, NULL, 40.00, '2026-12-18 15:00:00'),
          (1009, 4, 2, 'IDENT-SEGREDO-1009', 'nome', 601, 'aberta', NULL, NULL, NULL, NULL),
          (1010, 4, 3, 'IDENT-SEGREDO-1010', 'nome', 601, 'cancelada', NULL, NULL, NULL, NULL),
          (1011, 4, 4, 'IDENT-SEGREDO-1011', 'nome', 601, 'fechada', NULL, NULL, NULL, '2025-11-14 15:00:00'),
          (1012, 4, 5, 'IDENT-SEGREDO-1012', 'nome', 602, 'reaberta', NULL, NULL, NULL, NULL),
          (1090, 2, 1, 'OUTRO-T2 comanda', 'nome', 941, 'fechada', NULL, NULL, 7777.77, '2025-11-10 15:00:00');

        INSERT INTO itens_comanda (id, tenant_id, comanda_id, produto_id, quantidade, preco_unitario, pessoa_associada, observacao, cortesia, cancelado, estornado) VALUES
          (1, 4, 1001, 203, 2.000, 12.00, 'ASSOC-SEGREDO', 'OBS-SEGREDO-ITEM', false, false, false),
          (2, 4, 1001, 204, 4.000, 19.00, NULL, NULL, false, false, false),
          (3, 4, 1001, 212, 1.000, 3.00, NULL, 'cortesia da casa', true, false, false),
          (4, 4, 1001, 203, 1.000, 12.00, NULL, NULL, false, true, false),
          (5, 4, 1002, 212, 5.000, 3.00, NULL, NULL, false, false, false),
          (6, 4, 1003, 203, 5.000, 11.00, NULL, NULL, false, false, false),
          (7, 4, 1004, 212, 4.000, 5.00, NULL, NULL, false, false, false),
          (8, 4, 1005, 204, 2.000, 15.00, NULL, NULL, false, false, false),
          (9, 4, 1006, 203, 0.500, 50.00, NULL, NULL, false, false, false),
          (90, 2, 1090, 921, 1.000, 7777.77, NULL, 'OUTRO-T2 item', false, false, false),
          (91, 2, 1001, 203, 9.000, 99.00, NULL, 'OUTRO-T2 item na comanda alheia', false, false, false);

        INSERT INTO pagamentos (id, tenant_id, comanda_id, metodo_id, valor, valor_nota, troco) VALUES
          (1, 4, 1001, 702, 100.00, NULL, NULL), (2, 4, 1002, 701, 15.00, 20.00, 5.00), (3, 4, 1003, 702, 50.00, NULL, NULL), (4, 4, 1004, 701, 20.00, NULL, NULL), (5, 4, 1005, 703, 30.00, NULL, NULL),
          (6, 4, 1006, 702, 20.00, NULL, NULL), (90, 2, 1090, 951, 7777.77, NULL, NULL), (91, 2, 1001, 951, 1.00, NULL, NULL);

        INSERT INTO comissoes_garcom (id, tenant_id, garcom_id, comanda_id, valor, pago, created_at) VALUES
          (1, 4, 601, 1001, 10.00, false, '2025-11-10 15:00:00'), (2, 4, 602, 1002, 1.50, false, '2025-11-10 18:00:00'), (3, 4, 601, 1003, 5.00, true, '2025-11-11 20:00:00'),
          (4, 4, 605, 1005, 3.00, false, '2025-11-12 06:00:00'), (5, 4, 602, 1004, 0.00, false, '2025-11-12 02:30:00'), (6, 4, 603, 1006, 2.00, false, '2025-11-13 15:00:00'),
          (90, 2, 941, 1090, 777.00, false, '2025-11-10 15:00:00'), (91, 2, 941, 1001, 5.00, false, '2025-11-10 15:00:00');

        INSERT INTO compras (id, tenant_id, fornecedor_id, data_compra, numero_nota, total, status, tipo_compra, data_prevista_recebimento, data_real_recebimento) VALUES
          (1101, 4, 501, '2026-11-20', 'NF 4521', 1250.00, 'recebido', 'imediata', NULL, '2026-11-20'),
          (1102, 4, 501, '2026-12-15', 'NF 9000 SEGREDO', 125.00, 'confirmado', 'agendada', '2026-12-22', NULL),
          (1103, 4, 502, '2026-12-01', NULL, 10.00, 'recebido', 'imediata', NULL, '2026-12-01'),
          (1190, 2, 931, '2026-12-01', 'OUTRO-T2 nota', 999.00, 'confirmado', 'agendada', '2026-12-22', NULL);
        INSERT INTO itens_compra (id, tenant_id, compra_id, insumo_id, quantidade, custo_unitario, custo_total) VALUES
          (1, 4, 1102, 301, 10.0000, 4.5000, 45.00), (2, 4, 1102, 303, 100.0000, 0.8000, 80.00), (90, 2, 1190, 911, 5.0000, 1.0000, 5.00);

        INSERT INTO contas_pagar (id, tenant_id, compra_id, fornecedor_id, valor, data_vencimento, status, observacao) VALUES
          (1201, 4, 1101, 501, 1250.00, '2026-12-20', 'pendente', NULL),
          (1202, 4, NULL, 502, 300.50, '2026-11-01', 'vencido', 'aluguel sala SEGREDO'),
          (1203, 4, NULL, 501, 100.00, '2026-10-01', 'pago', NULL),
          (1204, 4, NULL, NULL, 50.00, '2026-12-25', 'pendente', NULL),
          (1205, 4, NULL, 502, 100.00, '2026-12-30', 'pendente', NULL),
          (1206, 4, NULL, 502, 100.00, '2026-12-30', 'pendente', NULL),
          (1207, 4, NULL, 501, 0.00, '2026-12-27', 'pendente', NULL),
          (1208, 4, NULL, 501, 10.00, '2000-01-01', 'pendente', NULL),
          (1209, 4, NULL, 501, 20.00, '2026-12-28', 'NEGOCIADO', NULL),
          (1210, 4, NULL, 501, 33.33, '2026-12-29', 'pendente', repeat('x', 130)),
          (1290, 2, NULL, 931, 4444.44, '2026-12-20', 'pendente', 'OUTRO-T2 conta');

        INSERT INTO movimentos_estoque (id, tenant_id, insumo_id, tipo, quantidade, custo_unitario, saldo_apos, observacao) VALUES
          (1, 4, 301, 'ENTRADA', 12.5, 4.5, 12.5, 'MOV-SEGREDO'), (2, 4, 316, 'ENTRADA', 10, 2, 9.0, NULL), (90, 2, 911, 'ENTRADA', 99, 1, 99, 'OUTRO-T2 mov');

        INSERT INTO caixa_sessoes (id, tenant_id, status, valor_abertura, observacao) VALUES (1301, 4, 'aberta', 100.00, 'CAIXA-SEGREDO'), (1390, 2, 'aberta', 1.00, 'OUTRO-T2 caixa');
        INSERT INTO notificacoes (id, tenant_id, tipo, mensagem) VALUES (1, 4, 'estoque', 'NOTIFICACAO-SEGREDO'), (2, 2, 'estoque', 'OUTRO-T2 notificacao');

        UPDATE insumos SET estoque_reservado = 2.0000 WHERE id = 303;
        INSERT INTO metodos_pagamento (id, tenant_id, nome, ativo, tipo, padrao) VALUES (705, 4, 'Cartao Ze', true, 'cartão do Zé SEGREDO-TIPO', false);

        INSERT INTO comandas (id, tenant_id, numero_dia, identificacao, tipo_identificacao, garcom_id, status, desconto_percentual, desconto_valor, total, data_fechamento, created_at) VALUES
          (1013, 4, 1, 'IDENT-SEGREDO-1013', 'nome', 601, 'fechada', NULL, NULL, 100.00, '2025-11-21 15:00:00', '2025-11-21 14:00:00'),
          (1014, 4, 1, 'IDENT-SEGREDO-1014', 'nome', 601, 'fechada', NULL, NULL, 50.00, '2025-11-22 15:00:00', '2025-11-22 14:00:00'),
          (1015, 4, 2, 'IDENT-SEGREDO-1015', 'nome', 601, 'em_analise', NULL, NULL, 10.00, NULL, '2025-11-22 14:00:00'),
          (1016, 4, 1, 'IDENT-SEGREDO-1016', 'nome', 602, 'fechada', NULL, NULL, 80.00, '2025-11-23 15:00:00', '2025-11-23 14:00:00'),
          (1017, 4, 1, 'IDENT-SEGREDO-1017', 'nome', 602, 'fechada', 10.00, NULL, 90.00, '2025-11-24 15:00:00', '2025-11-24 14:00:00'),
          (1018, 4, 1, 'IDENT-SEGREDO-1018', 'nome', 601, 'fechada', NULL, NULL, 40.00, '2025-11-20 04:00:00', '2025-11-20 03:00:00'),
          (1019, 4, 2, 'IDENT-SEGREDO-1019', 'nome', 601, 'fechada', NULL, NULL, 100.00, '2025-11-21 16:00:00', '2025-11-21 15:00:00');
        INSERT INTO itens_comanda (id, tenant_id, comanda_id, produto_id, quantidade, preco_unitario) VALUES
          (20, 4, 1013, 203, 10.000, 10.00), (21, 4, 1014, 203, 5.000, 10.00), (22, 4, 1016, 203, 8.000, 10.00), (23, 4, 1017, 203, 10.000, 10.00), (24, 4, 1018, 203, 4.000, 10.00), (25, 4, 1019, 203, 10.000, 10.00);
        INSERT INTO pagamentos (id, tenant_id, comanda_id, metodo_id, valor) VALUES
          (20, 4, 1013, 702, 110.00),
          (21, 4, 1014, 701, 50.00), (22, 4, 1014, 701, 50.00),
          (23, 4, 1016, 702, 30.00),
          (24, 4, 1017, 702, 90.00),
          (25, 4, 1018, 702, 40.00),
          (26, 4, 1019, 702, 130.00);
        INSERT INTO comissoes_garcom (id, tenant_id, garcom_id, comanda_id, valor, pago, created_at) VALUES
          (7, 4, 601, 1010, 2.00, false, '2025-11-12 15:00:00'),
          (8, 4, 602, 1012, 3.00, false, '2025-11-12 16:00:00'),
          (9, 4, 601, 1014, 5.00, false, '2025-11-22 15:00:00'),
          (10, 4, 601, 1014, 5.00, true, '2025-11-22 10:00:00'),
          (11, 4, 601, 1013, 10.00, false, '2025-11-21 15:00:00');
        INSERT INTO compras (id, tenant_id, fornecedor_id, data_compra, numero_nota, total, status, tipo_compra) VALUES (1104, 4, 501, '2026-12-02', 'NF-X', 7.00, 'confirmado', 'SEGREDO-TIPO'), (1105, 4, 501, '2026-12-03', 'NF-Y', 8.00, 'SEGREDO-STATUS', 'agendada');
        UPDATE comandas SET total = 12.00 WHERE id = 1010;
        INSERT INTO promocoes (id, tenant_id, nome) VALUES (1, 4, 'Happy Hour SEGREDO'), (2, 2, 'OUTRO-T2 promo');
        INSERT INTO promocao_produtos (promocao_id, produto_id) VALUES (1, 203), (2, 921);
        INSERT INTO eventos_comanda (tenant_id, comanda_id, tipo) VALUES (4, 1001, 'x'), (4, 1001, 'y'), (2, 1090, 'OUTRO-T2');
        INSERT INTO refresh_tokens (user_id, token_hash) VALUES (901, 'TOKEN-SEGREDO'), (971, 'OUTRO-T2');
        INSERT INTO caixa_sessoes (id, tenant_id, status, valor_abertura) VALUES (1302, 4, 'fechada', 50.00);
        INSERT INTO itens_comanda (id, tenant_id, comanda_id, produto_id, quantidade, preco_unitario) VALUES (30, 4, 1090, 921, 1.000, 1.00);
        INSERT INTO pagamentos (id, tenant_id, comanda_id, metodo_id, valor) VALUES (30, 4, 1090, 951, 1.00);
        INSERT INTO comissoes_garcom (id, tenant_id, garcom_id, comanda_id, valor, pago, created_at) VALUES (30, 4, 941, 1090, 1.00, false, '2025-11-10 15:00:00');
        INSERT INTO ficha_tecnica (id, tenant_id, produto_id, insumo_id, quantidade) VALUES (930, 4, 921, 911, 1.0000);
        INSERT INTO itens_compra (id, tenant_id, compra_id, insumo_id, quantidade, custo_unitario, custo_total) VALUES (30, 4, 1190, 911, 1.0000, 1.0000, 1.00);
        """;
}
