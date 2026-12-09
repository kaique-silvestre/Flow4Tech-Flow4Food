-- Estoque (F4-0203): low stock warnings.
--   estoque_alerta_regras  append-only versions of the rule of one item in one unit; the highest version is in force and the rest is its history.
--   estoque_alertas        the standing state: abaixo_desde is set when the stock falls to the limit and cleared when it rises above, so one fall warns once. silenciado hides it.
CREATE TABLE estoque_alerta_regras (
  organizacao_id uuid          NOT NULL REFERENCES organizacoes (id),
  unidade_id     uuid          NOT NULL,
  insumo_id      uuid          NOT NULL,
  versao         integer       NOT NULL CHECK (versao >= 1),
  tipo           text          NOT NULL CHECK (tipo IN ('geral', 'fixo', 'percentual')),
  valor          numeric(18,6) CHECK (valor >= 0),
  ideal          numeric(18,6) CHECK (ideal > 0),
  usuario_id     uuid          NOT NULL,
  criado_em      timestamptz   NOT NULL,
  PRIMARY KEY (organizacao_id, unidade_id, insumo_id, versao),
  CHECK ((tipo = 'geral') = (valor IS NULL)),
  CHECK (tipo <> 'percentual' OR (ideal IS NOT NULL AND valor <= 100)),
  FOREIGN KEY (organizacao_id, unidade_id) REFERENCES unidades (organizacao_id, id),
  FOREIGN KEY (organizacao_id, insumo_id) REFERENCES insumos (organizacao_id, id)
);

CREATE TABLE estoque_alertas (
  organizacao_id uuid          NOT NULL REFERENCES organizacoes (id),
  unidade_id     uuid          NOT NULL,
  insumo_id      uuid          NOT NULL,
  silenciado     boolean       NOT NULL DEFAULT false,
  abaixo_desde   timestamptz,
  disponivel     numeric(18,6) NOT NULL DEFAULT 0,
  limite         numeric(18,6) NOT NULL DEFAULT 0,
  PRIMARY KEY (organizacao_id, unidade_id, insumo_id),
  FOREIGN KEY (organizacao_id, unidade_id) REFERENCES unidades (organizacao_id, id),
  FOREIGN KEY (organizacao_id, insumo_id) REFERENCES insumos (organizacao_id, id)
);

ALTER TABLE estoque_alerta_regras ENABLE ROW LEVEL SECURITY;
ALTER TABLE estoque_alerta_regras FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON estoque_alerta_regras
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

ALTER TABLE estoque_alertas ENABLE ROW LEVEL SECURITY;
ALTER TABLE estoque_alertas FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON estoque_alertas
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER ON estoque_alerta_regras FROM flow4tech_app;
REVOKE DELETE, TRUNCATE, REFERENCES, TRIGGER ON estoque_alertas FROM flow4tech_app;
REVOKE ALL ON estoque_alerta_regras, estoque_alertas FROM PUBLIC;
