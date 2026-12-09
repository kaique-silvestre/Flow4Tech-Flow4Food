-- Compras (F4-0201): the purchases of a unit and their lines.
--   compra_numeradores  last purchase number of the organization; its row lock serializes the registration.
--   compras             tipo and situacao are checked only for shape: later tickets add scheduled and on-credit purchases. chave is the idempotency key, unique per organization. Never deleted.
--   compra_itens        quantidade and medida as typed, quantidade_base in the item's base unit, valor_centavos the total of the line. movimento_id is the stock entry (null: item without stock control).
CREATE TABLE compra_numeradores (
  organizacao_id uuid   PRIMARY KEY REFERENCES organizacoes (id),
  ultimo         bigint NOT NULL CHECK (ultimo >= 1)
);

CREATE TABLE compras (
  id             uuid PRIMARY KEY,
  organizacao_id uuid        NOT NULL REFERENCES organizacoes (id),
  unidade_id     uuid        NOT NULL,
  numero         bigint      NOT NULL,
  fornecedor_id  uuid        NOT NULL,
  tipo           text        NOT NULL CHECK (tipo ~ '^[a-z-]{3,20}$'),
  situacao       text        NOT NULL CHECK (situacao ~ '^[a-z-]{3,20}$'),
  chave          uuid        NOT NULL,
  usuario_id     uuid        NOT NULL,
  criada_em      timestamptz NOT NULL,
  UNIQUE (organizacao_id, id),
  UNIQUE (organizacao_id, numero),
  UNIQUE (organizacao_id, chave),
  FOREIGN KEY (organizacao_id, unidade_id) REFERENCES unidades (organizacao_id, id),
  FOREIGN KEY (organizacao_id, fornecedor_id) REFERENCES fornecedores (organizacao_id, id)
);

CREATE INDEX compras_da_unidade ON compras (organizacao_id, unidade_id, numero DESC);

CREATE TABLE compra_itens (
  organizacao_id  uuid          NOT NULL REFERENCES organizacoes (id),
  compra_id       uuid          NOT NULL,
  linha           integer       NOT NULL CHECK (linha >= 1),
  insumo_id       uuid          NOT NULL,
  quantidade      numeric(18,6) NOT NULL CHECK (quantidade > 0),
  medida          text,
  quantidade_base numeric(18,6) NOT NULL CHECK (quantidade_base > 0),
  valor_centavos  bigint        NOT NULL CHECK (valor_centavos >= 0),
  movimento_id    uuid,
  PRIMARY KEY (organizacao_id, compra_id, linha),
  FOREIGN KEY (organizacao_id, compra_id) REFERENCES compras (organizacao_id, id),
  FOREIGN KEY (organizacao_id, insumo_id) REFERENCES insumos (organizacao_id, id),
  FOREIGN KEY (organizacao_id, movimento_id) REFERENCES estoque_movimentos (organizacao_id, id)
);

ALTER TABLE compra_numeradores ENABLE ROW LEVEL SECURITY;
ALTER TABLE compra_numeradores FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON compra_numeradores
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

ALTER TABLE compras ENABLE ROW LEVEL SECURITY;
ALTER TABLE compras FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON compras
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

ALTER TABLE compra_itens ENABLE ROW LEVEL SECURITY;
ALTER TABLE compra_itens FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON compra_itens
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE DELETE, TRUNCATE, REFERENCES, TRIGGER ON compra_numeradores, compras, compra_itens FROM flow4tech_app;
REVOKE ALL ON compra_numeradores, compras, compra_itens FROM PUBLIC;
