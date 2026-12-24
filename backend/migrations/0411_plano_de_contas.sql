-- Financeiro (F4-0297): the chart of accounts in two levels replaces the expense categories WITHOUT dropping them.
--   plano_contas            type (receita|despesa), DRE group (a fixed code list kept in the application) and the editable category; the id is the one the old category had.
--   contas_pagar_rateios    the split of a bill among the units of the organization by percentage (basis points, the sum is 10000); the amount of each unit is computed, never stored.
-- categorias_despesa stays as the record of what existed before; nothing writes to it any more.
CREATE TABLE plano_contas (
  id             uuid PRIMARY KEY,
  organizacao_id uuid        NOT NULL REFERENCES organizacoes (id),
  tipo           text        NOT NULL CHECK (tipo IN ('receita', 'despesa')),
  grupo          text        NOT NULL CHECK (length(grupo) BETWEEN 2 AND 40),
  nome           text        NOT NULL CHECK (length(nome) BETWEEN 2 AND 40),
  nome_busca     text        NOT NULL GENERATED ALWAYS AS (normaliza_busca(nome)) STORED,
  ativo          boolean     NOT NULL DEFAULT true,
  criado_em      timestamptz NOT NULL,
  UNIQUE (organizacao_id, id)
);

CREATE UNIQUE INDEX plano_contas_nome ON plano_contas (organizacao_id, nome_busca);

-- Every old category becomes an expense category with the same id, so the bills and the DRE keep adding up. The owner is subject to the forced policy, so it is lifted for this copy only (same transaction).
ALTER TABLE categorias_despesa NO FORCE ROW LEVEL SECURITY;
INSERT INTO plano_contas (id, organizacao_id, tipo, grupo, nome, ativo, criado_em)
SELECT id, organizacao_id, 'despesa',
       CASE lower(nome_busca) WHEN 'insumos' THEN 'cmv' WHEN 'aluguel' THEN 'ocupacao' WHEN 'energia' THEN 'utilidades' WHEN 'pessoal' THEN 'pessoal' ELSE 'outras' END,
       nome, ativo, criado_em
  FROM categorias_despesa;
ALTER TABLE categorias_despesa FORCE ROW LEVEL SECURITY;

ALTER TABLE plano_contas ENABLE ROW LEVEL SECURITY;
ALTER TABLE plano_contas FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON plano_contas
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE TRUNCATE, REFERENCES, TRIGGER ON plano_contas FROM flow4tech_app;
REVOKE ALL ON plano_contas FROM PUBLIC;

-- A bill points at the chart now (the ids are the same, so every existing row is still valid).
ALTER TABLE contas_pagar DROP CONSTRAINT contas_pagar_organizacao_id_categoria_id_fkey;
ALTER TABLE contas_pagar ADD CONSTRAINT contas_pagar_plano_fkey FOREIGN KEY (organizacao_id, categoria_id) REFERENCES plano_contas (organizacao_id, id);
CREATE INDEX contas_pagar_da_categoria ON contas_pagar (organizacao_id, categoria_id);

CREATE TABLE contas_pagar_rateios (
  organizacao_id uuid    NOT NULL REFERENCES organizacoes (id),
  conta_id       uuid    NOT NULL,
  unidade_id     uuid    NOT NULL,
  ordem          integer NOT NULL CHECK (ordem >= 0),
  percentual_bp  integer NOT NULL CHECK (percentual_bp BETWEEN 1 AND 10000),
  PRIMARY KEY (organizacao_id, conta_id, unidade_id),
  UNIQUE (organizacao_id, conta_id, ordem),
  FOREIGN KEY (organizacao_id, conta_id) REFERENCES contas_pagar (organizacao_id, id),
  FOREIGN KEY (organizacao_id, unidade_id) REFERENCES unidades (organizacao_id, id)
);

ALTER TABLE contas_pagar_rateios ENABLE ROW LEVEL SECURITY;
ALTER TABLE contas_pagar_rateios FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON contas_pagar_rateios
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE TRUNCATE, REFERENCES, TRIGGER ON contas_pagar_rateios FROM flow4tech_app;
REVOKE ALL ON contas_pagar_rateios FROM PUBLIC;
