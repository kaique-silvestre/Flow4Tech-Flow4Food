-- Compras (F4-0202): scheduled and on-credit purchases, partial receipt, cancel and reversal.
--   compras                    previsto_para (scheduled), vence_em (payment due date), recebida_em (last receipt, null: nothing came in) and who ended it (cancel or reversal), when and why.
--   compra_itens               what really came in so far, in the base unit and in cents. movimento_id stays the entry of a purchase received as it was registered.
--   compra_recebimentos        one row per later receipt; chave is its idempotency key. observacao is the divergence note; encerrou: closed without the rest. Never changed.
--   compra_recebimento_itens   what each receipt brought; movimento_id is its stock entry (null: item without stock control). Never changed.
ALTER TABLE compras
  ADD COLUMN previsto_para  timestamptz,
  ADD COLUMN vence_em       date,
  ADD COLUMN recebida_em    timestamptz,
  ADD COLUMN fim_motivo     text CHECK (length(fim_motivo) BETWEEN 3 AND 200),
  ADD COLUMN fim_usuario_id uuid,
  ADD COLUMN fim_em         timestamptz;

ALTER TABLE compra_itens
  ADD COLUMN quantidade_recebida     numeric(18,6) NOT NULL DEFAULT 0 CHECK (quantidade_recebida >= 0),
  ADD COLUMN valor_recebido_centavos bigint        NOT NULL DEFAULT 0 CHECK (valor_recebido_centavos >= 0);

-- Every purchase so far was received as registered. The owner is subject to the forced policy, so it is lifted for this backfill only (same transaction).
ALTER TABLE compras NO FORCE ROW LEVEL SECURITY;
ALTER TABLE compra_itens NO FORCE ROW LEVEL SECURITY;
UPDATE compras SET recebida_em = criada_em;
UPDATE compra_itens SET quantidade_recebida = quantidade_base, valor_recebido_centavos = valor_centavos;
ALTER TABLE compras FORCE ROW LEVEL SECURITY;
ALTER TABLE compra_itens FORCE ROW LEVEL SECURITY;

CREATE TABLE compra_recebimentos (
  id             uuid PRIMARY KEY,
  organizacao_id uuid        NOT NULL REFERENCES organizacoes (id),
  compra_id      uuid        NOT NULL,
  chave          uuid        NOT NULL,
  usuario_id     uuid        NOT NULL,
  recebido_em    timestamptz NOT NULL,
  observacao     text        CHECK (length(observacao) BETWEEN 3 AND 200),
  encerrou       boolean     NOT NULL,
  UNIQUE (organizacao_id, id),
  UNIQUE (organizacao_id, chave),
  FOREIGN KEY (organizacao_id, compra_id) REFERENCES compras (organizacao_id, id)
);

CREATE INDEX compra_recebimentos_da_compra ON compra_recebimentos (organizacao_id, compra_id);

CREATE TABLE compra_recebimento_itens (
  organizacao_id  uuid          NOT NULL REFERENCES organizacoes (id),
  recebimento_id  uuid          NOT NULL,
  linha           integer       NOT NULL CHECK (linha >= 1),
  quantidade_base numeric(18,6) NOT NULL CHECK (quantidade_base > 0),
  valor_centavos  bigint        NOT NULL CHECK (valor_centavos >= 0),
  movimento_id    uuid,
  PRIMARY KEY (organizacao_id, recebimento_id, linha),
  FOREIGN KEY (organizacao_id, recebimento_id) REFERENCES compra_recebimentos (organizacao_id, id),
  FOREIGN KEY (organizacao_id, movimento_id) REFERENCES estoque_movimentos (organizacao_id, id)
);

ALTER TABLE compra_recebimentos ENABLE ROW LEVEL SECURITY;
ALTER TABLE compra_recebimentos FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON compra_recebimentos
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

ALTER TABLE compra_recebimento_itens ENABLE ROW LEVEL SECURITY;
ALTER TABLE compra_recebimento_itens FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON compra_recebimento_itens
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER ON compra_recebimentos, compra_recebimento_itens FROM flow4tech_app;
REVOKE ALL ON compra_recebimentos, compra_recebimento_itens FROM PUBLIC;
