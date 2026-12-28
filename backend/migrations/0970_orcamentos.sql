-- Orcamento por categoria de despesa (F4-0370): how much a category may spend in a unit in a month. What was spent is never stored here: it is read from the bills, by accrual, exactly like the DRE.
--   orcamentos   one row per unit, month (its first day) and category; no row = the category has no budget. It is a ceiling to follow, nothing blocks a bill.
CREATE TABLE orcamentos (
  organizacao_id uuid        NOT NULL REFERENCES organizacoes (id),
  unidade_id     uuid        NOT NULL,
  mes            date        NOT NULL CHECK (extract(day FROM mes) = 1),
  categoria_id   uuid        NOT NULL,
  valor_centavos bigint      NOT NULL CHECK (valor_centavos BETWEEN 1 AND 9999999999),
  atualizado_por uuid        NOT NULL,
  atualizado_em  timestamptz NOT NULL,
  PRIMARY KEY (organizacao_id, unidade_id, mes, categoria_id),
  FOREIGN KEY (organizacao_id, unidade_id) REFERENCES unidades (organizacao_id, id),
  FOREIGN KEY (organizacao_id, categoria_id) REFERENCES plano_contas (organizacao_id, id)
);

CREATE INDEX orcamentos_da_categoria ON orcamentos (organizacao_id, categoria_id);

ALTER TABLE orcamentos ENABLE ROW LEVEL SECURITY;
ALTER TABLE orcamentos FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON orcamentos
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE TRUNCATE, REFERENCES, TRIGGER ON orcamentos FROM flow4tech_app;
REVOKE ALL ON orcamentos FROM PUBLIC;
