-- Estoque (F4-0198, ADR-023): the movements that explain every balance.
--   estoque_movimentos  append-only: the app credential has no UPDATE, DELETE or TRUNCATE; a correction is a reversal (a new row naming the one it undoes, at most once).
--                       quantidade and valor_centavos are the signed change of the balance; saldo_* is the balance right after. sequencia numbers the movements of one unit and item (1,2,3...).
--                       chave is the idempotency key, unique per organization. valor_pago_centavos is what the person typed on an entry (null: valued at the average cost).
--                       tipo is checked only for shape: later tickets add kinds without a migration. origem_* names the object that caused it (purchase, comanda item, count, transfer).
--   estoque_saldos      gains reservado (written by the reservations), ultima_sequencia and divergente_em (set while the automatic check finds the balance different from the sum).
ALTER TABLE estoque_saldos
  ADD COLUMN reservado        numeric(18,6) NOT NULL DEFAULT 0 CHECK (reservado >= 0),
  ADD COLUMN ultima_sequencia bigint        NOT NULL DEFAULT 0,
  ADD COLUMN divergente_em    timestamptz;

CREATE TABLE estoque_movimentos (
  id                   uuid PRIMARY KEY,
  organizacao_id       uuid          NOT NULL REFERENCES organizacoes (id),
  unidade_id           uuid          NOT NULL,
  insumo_id            uuid          NOT NULL,
  sequencia            bigint        NOT NULL CHECK (sequencia >= 1),
  tipo                 text          NOT NULL CHECK (tipo ~ '^[a-z-]{3,40}$'),
  quantidade           numeric(18,6) NOT NULL CHECK (quantidade <> 0),
  valor_centavos       bigint        NOT NULL,
  valor_pago_centavos  bigint        CHECK (valor_pago_centavos >= 0),
  saldo_quantidade     numeric(18,6) NOT NULL,
  saldo_valor_centavos bigint        NOT NULL,
  motivo               text          NOT NULL CHECK (length(motivo) BETWEEN 3 AND 200),
  chave                text          NOT NULL CHECK (length(chave) BETWEEN 1 AND 100),
  usuario_id           uuid          NOT NULL,
  criado_em            timestamptz   NOT NULL,
  estorna_id           uuid,
  origem_tipo          text,
  origem_id            uuid,
  UNIQUE (organizacao_id, id),
  UNIQUE (organizacao_id, chave),
  UNIQUE (organizacao_id, estorna_id),
  UNIQUE (organizacao_id, unidade_id, insumo_id, sequencia),
  CHECK ((origem_tipo IS NULL) = (origem_id IS NULL)),
  FOREIGN KEY (organizacao_id, unidade_id) REFERENCES unidades (organizacao_id, id),
  FOREIGN KEY (organizacao_id, insumo_id) REFERENCES insumos (organizacao_id, id),
  FOREIGN KEY (organizacao_id, estorna_id) REFERENCES estoque_movimentos (organizacao_id, id)
);

ALTER TABLE estoque_movimentos ENABLE ROW LEVEL SECURITY;
ALTER TABLE estoque_movimentos FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON estoque_movimentos
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER ON estoque_movimentos FROM flow4tech_app;
REVOKE ALL ON estoque_movimentos FROM PUBLIC;
