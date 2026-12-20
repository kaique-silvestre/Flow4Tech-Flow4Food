namespace Flow4Tech.Legado.Tests;

/// <summary>The final shape of the old system's tables (Alembic 0001 to 0078 on branch main), the ones the extractor reads plus the ones it must never read. Row-level security as the old system has it, when asked.</summary>
internal static class SchemaAntigo
{
    public const string Tabelas = """
        CREATE TABLE tenants (id serial PRIMARY KEY, nome_fantasia varchar(200) NOT NULL, cnpj varchar(18), endereco varchar(300), telefone varchar(30), status varchar(20) NOT NULL DEFAULT 'ativo');
        CREATE TABLE categorias (id serial PRIMARY KEY, tenant_id bigint NOT NULL, nome varchar NOT NULL, parent_id integer, ativo boolean NOT NULL DEFAULT true);
        CREATE TABLE insumos (id serial PRIMARY KEY, tenant_id bigint NOT NULL, nome varchar(150) NOT NULL, categoria_id integer REFERENCES categorias (id), unidade_base varchar NOT NULL,
          quantidade_caixa integer, custo_medio numeric(10,4), estoque_atual numeric(12,4) NOT NULL DEFAULT 0, estoque_reservado numeric(12,4) NOT NULL DEFAULT 0, nivel_critico numeric(12,4),
          ativo boolean NOT NULL DEFAULT true, ean varchar(14));
        CREATE TABLE produtos (id serial PRIMARY KEY, tenant_id bigint NOT NULL, nome varchar(150) NOT NULL, categoria_id integer REFERENCES categorias (id), preco_venda numeric(10,2), ativo boolean NOT NULL DEFAULT true);
        CREATE TABLE ficha_tecnica (id serial PRIMARY KEY, tenant_id bigint NOT NULL, produto_id integer NOT NULL REFERENCES produtos (id), insumo_id integer NOT NULL REFERENCES insumos (id), quantidade numeric(10,4) NOT NULL);
        CREATE TABLE fornecedores (id serial PRIMARY KEY, tenant_id bigint NOT NULL, nome varchar NOT NULL, telefone varchar, email varchar, ativo boolean NOT NULL DEFAULT true, cnpj varchar(14));
        CREATE TABLE garcons (id serial PRIMARY KEY, tenant_id bigint NOT NULL, nome varchar NOT NULL, ativo boolean NOT NULL DEFAULT true);
        CREATE TABLE metodos_pagamento (id serial PRIMARY KEY, tenant_id bigint NOT NULL, nome varchar NOT NULL, ativo boolean NOT NULL DEFAULT true, tipo varchar NOT NULL DEFAULT 'outro', padrao boolean NOT NULL DEFAULT false);
        CREATE TABLE profiles (id serial PRIMARY KEY, tenant_id bigint NOT NULL, name varchar(100) NOT NULL, description varchar(300), is_system boolean NOT NULL DEFAULT false, is_active boolean NOT NULL DEFAULT true);
        CREATE TABLE system_users (id serial PRIMARY KEY, tenant_id bigint NOT NULL, profile_id integer REFERENCES profiles (id), name varchar(200) NOT NULL, username varchar(100) NOT NULL, email varchar(254),
          password_hash varchar(200) NOT NULL, is_active boolean NOT NULL DEFAULT true, is_owner boolean NOT NULL DEFAULT false, last_login timestamptz);
        CREATE TABLE comandas (id serial PRIMARY KEY, tenant_id bigint NOT NULL, numero_dia integer, identificacao varchar(150) NOT NULL, tipo_identificacao varchar(10) NOT NULL, garcom_id integer NOT NULL REFERENCES garcons (id),
          status varchar(15) NOT NULL DEFAULT 'aberta', version integer NOT NULL DEFAULT 1, pessoas text, desconto_percentual numeric(5,2), desconto_valor numeric(10,2), total numeric(10,2), saldo_pendente numeric(10,2),
          data_fechamento timestamp, created_at timestamp NOT NULL DEFAULT now(), updated_at timestamp NOT NULL DEFAULT now());
        CREATE TABLE itens_comanda (id serial PRIMARY KEY, tenant_id bigint NOT NULL, comanda_id integer NOT NULL REFERENCES comandas (id), produto_id integer NOT NULL, quantidade numeric(10,3) NOT NULL,
          preco_unitario numeric(10,2) NOT NULL, pessoa_associada varchar(100), observacao varchar(300), cortesia boolean NOT NULL DEFAULT false, cancelado boolean NOT NULL DEFAULT false,
          motivo_cancelamento varchar(30), estornado boolean NOT NULL DEFAULT false, created_at timestamp NOT NULL DEFAULT now());
        CREATE TABLE pagamentos (id serial PRIMARY KEY, tenant_id bigint NOT NULL, comanda_id integer NOT NULL REFERENCES comandas (id), metodo_id integer NOT NULL REFERENCES metodos_pagamento (id),
          valor numeric(10,2) NOT NULL, valor_nota numeric(10,2), troco numeric(10,2), created_at timestamp NOT NULL DEFAULT now());
        CREATE TABLE comissoes_garcom (id serial PRIMARY KEY, tenant_id bigint NOT NULL, garcom_id integer NOT NULL REFERENCES garcons (id), comanda_id integer NOT NULL REFERENCES comandas (id),
          valor numeric(10,2) NOT NULL, percentual numeric(5,2) NOT NULL DEFAULT 10.00, pago boolean NOT NULL DEFAULT false, created_at timestamp NOT NULL DEFAULT now());
        CREATE TABLE compras (id serial PRIMARY KEY, tenant_id bigint NOT NULL, fornecedor_id integer REFERENCES fornecedores (id), data_compra date NOT NULL, numero_nota varchar(50),
          total numeric(12,2) NOT NULL DEFAULT 0, status varchar(20) NOT NULL DEFAULT 'recebido', tipo_compra varchar(20) NOT NULL DEFAULT 'imediata', data_prevista_recebimento date,
          hora_prevista_recebimento time, data_real_recebimento date, data_prevista_pagamento date, created_at timestamp NOT NULL DEFAULT now());
        CREATE TABLE itens_compra (id serial PRIMARY KEY, tenant_id bigint NOT NULL, compra_id integer NOT NULL REFERENCES compras (id), insumo_id integer NOT NULL REFERENCES insumos (id),
          quantidade numeric(12,4) NOT NULL, custo_unitario numeric(10,4) NOT NULL, custo_total numeric(12,2) NOT NULL);
        CREATE TABLE contas_pagar (id serial PRIMARY KEY, tenant_id bigint NOT NULL, compra_id integer REFERENCES compras (id), fornecedor_id integer REFERENCES fornecedores (id), valor numeric(12,2) NOT NULL,
          data_vencimento date NOT NULL, data_pagamento date, status varchar(20) NOT NULL DEFAULT 'pendente', metodo_pagamento_id integer REFERENCES metodos_pagamento (id), observacao varchar(500),
          created_at timestamp NOT NULL DEFAULT now());
        CREATE TABLE movimentos_estoque (id serial PRIMARY KEY, tenant_id bigint NOT NULL, insumo_id integer NOT NULL REFERENCES insumos (id), tipo varchar NOT NULL, quantidade numeric(12,4) NOT NULL,
          custo_unitario numeric(10,4), saldo_apos numeric(12,4) NOT NULL, motivo varchar(30), observacao varchar(500), compra_id integer REFERENCES compras (id), created_at timestamp NOT NULL DEFAULT now());
        CREATE TABLE caixa_sessoes (id serial PRIMARY KEY, tenant_id bigint NOT NULL, status varchar NOT NULL DEFAULT 'aberta', valor_abertura numeric(10,2) NOT NULL, observacao text);
        CREATE TABLE notificacoes (id serial PRIMARY KEY, tenant_id bigint NOT NULL, tipo varchar(50) NOT NULL, mensagem varchar(500) NOT NULL);
        CREATE TABLE promocoes (id serial PRIMARY KEY, tenant_id bigint NOT NULL, nome varchar NOT NULL);
        CREATE TABLE promocao_produtos (id serial PRIMARY KEY, promocao_id integer NOT NULL REFERENCES promocoes (id), produto_id integer);
        CREATE TABLE itens_consumo_interno (id serial PRIMARY KEY, tenant_id bigint NOT NULL, produto_id integer, observacao varchar);
        CREATE TABLE caixa_movimentos (id serial PRIMARY KEY, tenant_id bigint NOT NULL, sessao_id integer, valor numeric(10,2));
        CREATE TABLE eventos_comanda (id serial PRIMARY KEY, tenant_id bigint NOT NULL, comanda_id integer, tipo varchar);
        CREATE TABLE tenant_eventos (id serial PRIMARY KEY, tenant_id bigint NOT NULL, tipo varchar);
        CREATE TABLE audit_logs (id serial PRIMARY KEY, tenant_id bigint NOT NULL, acao varchar);
        CREATE TABLE assinaturas (id serial PRIMARY KEY, tenant_id bigint NOT NULL, plano varchar);
        CREATE TABLE assinatura_history (id serial PRIMARY KEY, assinatura_id integer NOT NULL REFERENCES assinaturas (id));
        CREATE TABLE pagamentos_assinatura (id serial PRIMARY KEY, tenant_id bigint NOT NULL, valor numeric(10,2));
        CREATE TABLE tenant_features (id serial PRIMARY KEY, tenant_id bigint NOT NULL, feature varchar);
        CREATE TABLE platform_announcements (id serial PRIMARY KEY, titulo varchar);
        CREATE TABLE announcement_targets (id serial PRIMARY KEY, tenant_id bigint NOT NULL, announcement_id integer);
        CREATE TABLE announcement_reads (id serial PRIMARY KEY, tenant_id bigint NOT NULL, announcement_id integer);
        CREATE TABLE planos (id serial PRIMARY KEY, nome varchar);
        CREATE TABLE platform_admins (id serial PRIMARY KEY, email varchar, password_hash varchar);
        CREATE TABLE platform_settings (id serial PRIMARY KEY, chave varchar);
        CREATE TABLE config_seguranca (id serial PRIMARY KEY, chave varchar);
        CREATE TABLE permission_templates (id serial PRIMARY KEY, tenant_id bigint, nome varchar);
        CREATE TABLE template_permissions (id serial PRIMARY KEY, template_id integer);
        CREATE TABLE profile_permissions (id serial PRIMARY KEY, tenant_id bigint NOT NULL, profile_id integer, permissao varchar);
        CREATE TABLE user_permissions (id serial PRIMARY KEY, tenant_id bigint NOT NULL, user_id integer, permissao varchar);
        CREATE TABLE refresh_tokens (id serial PRIMARY KEY, user_id integer NOT NULL, token_hash varchar);
        CREATE TABLE password_resets (id serial PRIMARY KEY, user_id integer NOT NULL, token_hash varchar);
        CREATE TABLE revoked_tokens (id serial PRIMARY KEY, jti varchar);
        CREATE TABLE alembic_version (version_num varchar(32) NOT NULL);

        """;

    /// <summary>The policies the old migrations 0043 to 0049 create: a tenant sees its rows through the session setting only (FORCE, so the table owner too).</summary>
    public const string Rls = """
        DO $$ DECLARE t text; BEGIN
          FOREACH t IN ARRAY ARRAY['categorias','insumos','produtos','ficha_tecnica','fornecedores','garcons','metodos_pagamento','profiles','system_users','comandas','itens_comanda','pagamentos','comissoes_garcom','compras','itens_compra','contas_pagar','movimentos_estoque','caixa_sessoes','notificacoes'] LOOP
            EXECUTE format('ALTER TABLE %I ENABLE ROW LEVEL SECURITY', t);
            EXECUTE format('ALTER TABLE %I FORCE ROW LEVEL SECURITY', t);
            EXECUTE format('CREATE POLICY tenant_isolation ON %I USING (tenant_id = NULLIF(current_setting(''app.tenant_id'', true), '''')::bigint)', t);
          END LOOP;
        END $$;
        """;
}

internal static class TabelasDoAntigoNaMain
{
    /// <summary>Every table of the old system's models and migrations on branch main (the 45 tables plus alembic_version): the tool must know each one.</summary>
    public static readonly string[] Todas =
    [
        "alembic_version", "announcement_reads", "announcement_targets", "assinatura_history", "assinaturas", "audit_logs", "caixa_movimentos", "caixa_sessoes", "categorias", "comandas", "comissoes_garcom", "compras",
        "config_seguranca", "contas_pagar", "eventos_comanda", "ficha_tecnica", "fornecedores", "garcons", "insumos", "itens_comanda", "itens_compra", "itens_consumo_interno", "metodos_pagamento", "movimentos_estoque",
        "notificacoes", "pagamentos", "pagamentos_assinatura", "password_resets", "permission_templates", "planos", "platform_admins", "platform_announcements", "platform_settings", "produtos", "profile_permissions",
        "profiles", "promocao_produtos", "promocoes", "refresh_tokens", "revoked_tokens", "system_users", "template_permissions", "tenant_eventos", "tenant_features", "tenants", "user_permissions",
    ];
}
