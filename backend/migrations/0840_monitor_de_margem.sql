-- Aviso de lucro baixo (F4-0357, ADR-040): what the watch remembers of each unit between two evaluations. The margin itself is never stored: it is computed from the recipe, the average cost and the price.
--   margem_unidades           the house target every product of the unit was last judged with; no row = never judged (area just switched on), so the next event judges everything
--   margem_custos_referencia  the cost of one base unit of each item when its products were last judged; no row = judge them at its next movement, whatever the size of the change
--   margem_quedas             the products below their target now, and since when; the row goes away when the product is back at the target
CREATE TABLE margem_unidades (
  organizacao_id uuid    NOT NULL REFERENCES organizacoes (id),
  unidade_id     uuid    NOT NULL,
  alvo_da_casa   integer NOT NULL CHECK (alvo_da_casa BETWEEN 0 AND 99),
  PRIMARY KEY (organizacao_id, unidade_id),
  FOREIGN KEY (organizacao_id, unidade_id) REFERENCES unidades (organizacao_id, id)
);

CREATE TABLE margem_custos_referencia (
  organizacao_id uuid    NOT NULL REFERENCES organizacoes (id),
  unidade_id     uuid    NOT NULL,
  insumo_id      uuid    NOT NULL,
  custo          numeric NOT NULL CHECK (custo >= 0),
  PRIMARY KEY (organizacao_id, unidade_id, insumo_id),
  FOREIGN KEY (organizacao_id, unidade_id) REFERENCES unidades (organizacao_id, id),
  FOREIGN KEY (organizacao_id, insumo_id) REFERENCES insumos (organizacao_id, id)
);

CREATE TABLE margem_quedas (
  organizacao_id uuid        NOT NULL REFERENCES organizacoes (id),
  unidade_id     uuid        NOT NULL,
  produto_id     uuid        NOT NULL,
  desde          timestamptz NOT NULL,
  PRIMARY KEY (organizacao_id, unidade_id, produto_id),
  FOREIGN KEY (organizacao_id, unidade_id) REFERENCES unidades (organizacao_id, id),
  FOREIGN KEY (organizacao_id, produto_id) REFERENCES produtos (organizacao_id, id)
);

ALTER TABLE margem_unidades ENABLE ROW LEVEL SECURITY;
ALTER TABLE margem_unidades FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON margem_unidades
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

ALTER TABLE margem_custos_referencia ENABLE ROW LEVEL SECURITY;
ALTER TABLE margem_custos_referencia FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON margem_custos_referencia
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

ALTER TABLE margem_quedas ENABLE ROW LEVEL SECURITY;
ALTER TABLE margem_quedas FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON margem_quedas
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE TRUNCATE, REFERENCES, TRIGGER ON margem_unidades, margem_custos_referencia, margem_quedas FROM flow4tech_app;
REVOKE ALL ON margem_unidades, margem_custos_referencia, margem_quedas FROM PUBLIC;
