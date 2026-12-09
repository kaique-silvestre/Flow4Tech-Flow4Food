-- Estoque (F4-0205): losses and internal consumption.
--   estoque_baixas          one registration of an item OR of a product with a recipe. custo_centavos is frozen at the average cost of that moment (custo_completo false: some item had none).
--                           Its movements name it in origem_* ('baixa', id). chave makes a repeat harmless.
--   estoque_baixa_estornos  a reversal, at most one per registration. Both tables are insert only.
CREATE TABLE estoque_baixas (
  id             uuid          PRIMARY KEY,
  organizacao_id uuid          NOT NULL REFERENCES organizacoes (id),
  unidade_id     uuid          NOT NULL,
  tipo           text          NOT NULL CHECK (tipo IN ('perda', 'consumo-interno')),
  insumo_id      uuid,
  produto_id     uuid,
  quantidade     numeric(18,6) NOT NULL CHECK (quantidade > 0),
  motivo         text          NOT NULL CHECK (length(motivo) BETWEEN 3 AND 150),
  consumidor     text          CHECK (length(consumidor) BETWEEN 1 AND 40),
  custo_centavos bigint        NOT NULL CHECK (custo_centavos >= 0),
  custo_completo boolean       NOT NULL,
  usuario_id     uuid          NOT NULL,
  criada_em      timestamptz   NOT NULL,
  chave          uuid          NOT NULL,
  UNIQUE (organizacao_id, id),
  UNIQUE (organizacao_id, chave),
  CHECK ((insumo_id IS NULL) <> (produto_id IS NULL)),
  FOREIGN KEY (organizacao_id, unidade_id) REFERENCES unidades (organizacao_id, id),
  FOREIGN KEY (organizacao_id, insumo_id) REFERENCES insumos (organizacao_id, id)
);

CREATE TABLE estoque_baixa_estornos (
  organizacao_id uuid        NOT NULL REFERENCES organizacoes (id),
  baixa_id       uuid        NOT NULL,
  motivo         text        NOT NULL CHECK (length(motivo) BETWEEN 3 AND 200),
  usuario_id     uuid        NOT NULL,
  criado_em      timestamptz NOT NULL,
  chave          uuid        NOT NULL,
  PRIMARY KEY (organizacao_id, baixa_id),
  FOREIGN KEY (organizacao_id, baixa_id) REFERENCES estoque_baixas (organizacao_id, id)
);

CREATE INDEX estoque_movimentos_origem ON estoque_movimentos (organizacao_id, origem_id) WHERE origem_id IS NOT NULL;

ALTER TABLE estoque_baixas ENABLE ROW LEVEL SECURITY;
ALTER TABLE estoque_baixas FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON estoque_baixas
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

ALTER TABLE estoque_baixa_estornos ENABLE ROW LEVEL SECURITY;
ALTER TABLE estoque_baixa_estornos FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON estoque_baixa_estornos
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER ON estoque_baixas, estoque_baixa_estornos FROM flow4tech_app;
REVOKE ALL ON estoque_baixas, estoque_baixa_estornos FROM PUBLIC;
