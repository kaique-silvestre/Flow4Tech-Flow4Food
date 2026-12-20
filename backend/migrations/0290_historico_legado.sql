-- Historico resumido do sistema antigo (F4-0254, opcao B do dono): totais por dia da unidade com as aberturas por produto, metodo de pagamento e garcom, em estrutura propria de Relatorios.
--   relatorio_legado_dias    uma linha por (unidade, dia) importado: o total vendido no dia (centavos) e, se a planilha trouxe, o numero de comandas.
--   relatorio_legado_linhas  as aberturas do dia. Produto, metodo e garcom sao VISOES SEPARADAS do mesmo total do dia: nunca se somam entre si (a importacao confere que cada uma fecha com o total).
--                            referencia_id e o produto, metodo ou conta atual que o nome encontrou (nulo = o nome fica so como texto); metodo_chave e a chave do metodo (o que relatorio_vendas_dia guarda).
-- NAO sao comandas, pagamentos, eventos de venda nem auditoria de venda: a base de leitura (relatorio_vendas_dia, relatorio_comandas, ...) nao as conhece, entao a reconstrucao (que apaga so aquelas) nunca as apaga.
-- Desfazer a importacao apaga os dias que ela criou (por isso DELETE continua concedido); nada e atualizado depois de gravado.
-- Tenant data: RLS desde a criacao (ADR-002) e chave estrangeira composta.
CREATE TABLE relatorio_legado_dias (
  organizacao_id uuid        NOT NULL REFERENCES organizacoes (id),
  unidade_id     uuid        NOT NULL,
  dia            date        NOT NULL,
  total_centavos bigint      NOT NULL CHECK (total_centavos >= 0),
  comandas       integer     CHECK (comandas IS NULL OR comandas >= 0),
  importado_por  uuid        NOT NULL,
  importado_em   timestamptz NOT NULL,
  PRIMARY KEY (organizacao_id, unidade_id, dia),
  FOREIGN KEY (organizacao_id, importado_por) REFERENCES contas (organizacao_id, id)
);

CREATE TABLE relatorio_legado_linhas (
  organizacao_id uuid   NOT NULL REFERENCES organizacoes (id),
  unidade_id     uuid   NOT NULL,
  dia            date   NOT NULL,
  dimensao       text   NOT NULL CHECK (dimensao IN ('produto', 'metodo', 'garcom')),
  nome_chave     text   NOT NULL CHECK (length(nome_chave) BETWEEN 1 AND 120),
  nome           text   NOT NULL CHECK (length(nome) BETWEEN 1 AND 120),
  referencia_id  uuid,
  metodo_chave   text   CHECK (metodo_chave IS NULL OR dimensao = 'metodo'),
  quantidade     bigint NOT NULL CHECK (quantidade >= 0),
  valor_centavos bigint NOT NULL CHECK (valor_centavos >= 0),
  PRIMARY KEY (organizacao_id, unidade_id, dia, dimensao, nome_chave),
  FOREIGN KEY (organizacao_id, unidade_id, dia) REFERENCES relatorio_legado_dias (organizacao_id, unidade_id, dia)
);

CREATE INDEX relatorio_legado_linhas_por_dimensao ON relatorio_legado_linhas (organizacao_id, unidade_id, dimensao, dia);

ALTER TABLE relatorio_legado_dias ENABLE ROW LEVEL SECURITY;
ALTER TABLE relatorio_legado_dias FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON relatorio_legado_dias
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

ALTER TABLE relatorio_legado_linhas ENABLE ROW LEVEL SECURITY;
ALTER TABLE relatorio_legado_linhas FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON relatorio_legado_linhas
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE UPDATE, TRUNCATE, REFERENCES, TRIGGER ON relatorio_legado_dias, relatorio_legado_linhas FROM flow4tech_app;
REVOKE ALL ON relatorio_legado_dias, relatorio_legado_linhas FROM PUBLIC;

-- The import engine of F4-0235 records every applied import by kind: the history joins the three registers.
-- The list is replaced whole, so it keeps the kind that migration 0280 (F4-0253, recipes) added.
ALTER TABLE importacoes_cadastros DROP CONSTRAINT importacoes_cadastros_tipo_check;
ALTER TABLE importacoes_cadastros ADD CONSTRAINT importacoes_cadastros_tipo_check CHECK (tipo IN ('clientes', 'comissoes', 'contas-a-pagar', 'fichas-tecnicas', 'historico-legado'));
