-- Cozinha (F4-0325): what the kitchen and the bar have to prepare, built from the comanda events (ADR 039).
--   filas_de_preparo   one row per unit: the version of its queue. Every change of the queue takes this row's lock and the next number, so changes commit in the order of their numbers and a stream that
--                      remembers the last number it sent never misses one.
--   pedidos_de_preparo one row per round and station (praca_id NULL = the unit had no station). "versao" is the queue version of its last change. An order whose items all left keeps its row, empty.
--   itens_de_preparo   the SINGLE source of the step of an item, one row per item of a comanda, with the same id: a repeated or late event can never create it twice. pedido_id NULL = it does not pass
--                      by a station (born "entregue").
-- comanda_id, rodada_id and item_id have NO foreign key on purpose: the monthly archiving (0580) deletes comandas, and these tables only join it in F4-0334.
CREATE TABLE filas_de_preparo (
  organizacao_id uuid   NOT NULL,
  unidade_id     uuid   NOT NULL,
  versao         bigint NOT NULL CHECK (versao >= 1),
  PRIMARY KEY (organizacao_id, unidade_id),
  FOREIGN KEY (organizacao_id, unidade_id) REFERENCES unidades (organizacao_id, id)
);

CREATE TABLE pedidos_de_preparo (
  id             uuid        PRIMARY KEY,
  organizacao_id uuid        NOT NULL,
  unidade_id     uuid        NOT NULL,
  comanda_id     uuid        NOT NULL,
  rodada_id      uuid        NOT NULL,
  praca_id       uuid,
  enviado_em     timestamptz NOT NULL,
  versao         bigint      NOT NULL CHECK (versao >= 1),
  UNIQUE (organizacao_id, id),
  FOREIGN KEY (organizacao_id, unidade_id) REFERENCES unidades (organizacao_id, id),
  FOREIGN KEY (organizacao_id, praca_id) REFERENCES pracas (organizacao_id, id)
);

CREATE UNIQUE INDEX pedidos_de_preparo_por_rodada_e_praca ON pedidos_de_preparo (organizacao_id, rodada_id, praca_id) WHERE praca_id IS NOT NULL;
CREATE UNIQUE INDEX pedidos_de_preparo_por_rodada_sem_praca ON pedidos_de_preparo (organizacao_id, rodada_id) WHERE praca_id IS NULL;
CREATE INDEX pedidos_de_preparo_por_versao ON pedidos_de_preparo (organizacao_id, unidade_id, versao);
CREATE INDEX pedidos_de_preparo_por_comanda ON pedidos_de_preparo (organizacao_id, comanda_id);

CREATE TABLE itens_de_preparo (
  item_id        uuid        NOT NULL,
  organizacao_id uuid        NOT NULL,
  unidade_id     uuid        NOT NULL,
  comanda_id     uuid        NOT NULL,
  pedido_id      uuid,
  produto_id     uuid        NOT NULL,
  produto_nome   text        NOT NULL,
  posicao        integer     NOT NULL,
  quantidade     integer     NOT NULL CHECK (quantidade >= 1),
  opcoes         text[]      NOT NULL,
  observacao     text,
  assento        integer,
  enviado_em     timestamptz NOT NULL,
  etapa          text        NOT NULL CHECK (etapa IN ('novo', 'em-preparo', 'pronto', 'entregue', 'recusado', 'cancelado')),
  etapa_em       timestamptz NOT NULL,
  iniciado_em    timestamptz,
  pronto_em      timestamptz,
  entregue_em    timestamptz,
  alterado       boolean     NOT NULL DEFAULT false,
  -- Only for a cancelled item: false until the station says it saw the cancellation.
  ciente         boolean,
  PRIMARY KEY (organizacao_id, item_id),
  CHECK ((etapa = 'cancelado') = (ciente IS NOT NULL)),
  FOREIGN KEY (organizacao_id, unidade_id) REFERENCES unidades (organizacao_id, id),
  FOREIGN KEY (organizacao_id, pedido_id) REFERENCES pedidos_de_preparo (organizacao_id, id)
);

CREATE INDEX itens_de_preparo_por_pedido ON itens_de_preparo (organizacao_id, pedido_id);
CREATE INDEX itens_de_preparo_por_comanda ON itens_de_preparo (organizacao_id, comanda_id);
-- What is on the queue: small whatever the history grows to.
CREATE INDEX itens_de_preparo_na_fila ON itens_de_preparo (organizacao_id, unidade_id, pedido_id)
  WHERE pedido_id IS NOT NULL AND (etapa IN ('novo', 'em-preparo', 'pronto', 'recusado') OR ciente = false);

ALTER TABLE filas_de_preparo ENABLE ROW LEVEL SECURITY;
ALTER TABLE filas_de_preparo FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON filas_de_preparo
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

ALTER TABLE pedidos_de_preparo ENABLE ROW LEVEL SECURITY;
ALTER TABLE pedidos_de_preparo FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON pedidos_de_preparo
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

ALTER TABLE itens_de_preparo ENABLE ROW LEVEL SECURITY;
ALTER TABLE itens_de_preparo FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON itens_de_preparo
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE DELETE, TRUNCATE, REFERENCES, TRIGGER ON filas_de_preparo, pedidos_de_preparo FROM flow4tech_app;
REVOKE TRUNCATE, REFERENCES, TRIGGER ON itens_de_preparo FROM flow4tech_app;
REVOKE ALL ON filas_de_preparo, pedidos_de_preparo, itens_de_preparo FROM PUBLIC;
