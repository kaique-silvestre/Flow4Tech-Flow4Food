-- Financeiro (F4-0224): the bill of a received purchase.
--   compra_id         the purchase that generated the bill (no foreign key: Financeiro never reads Compras tables).
--   evento_id         the compra.recebida event that generated it; unique per organization, so a redelivery cannot duplicate the bill.
--   pendencia_motivo  set when the purchase was reversed after a payment: the bill stays and a person settles it.
ALTER TABLE contas_pagar
  ADD COLUMN compra_id        uuid,
  ADD COLUMN evento_id        uuid,
  ADD COLUMN pendencia_motivo text CHECK (pendencia_motivo IS NULL OR length(pendencia_motivo) BETWEEN 3 AND 200);

CREATE UNIQUE INDEX contas_pagar_do_evento ON contas_pagar (organizacao_id, evento_id) WHERE evento_id IS NOT NULL;
-- A reversal that arrives before the receipt it undoes (the outbox has no global order): the receipt then generates nothing.
CREATE TABLE compras_estornadas (
  organizacao_id uuid        NOT NULL REFERENCES organizacoes (id),
  compra_id      uuid        NOT NULL,
  estornada_em   timestamptz NOT NULL,
  PRIMARY KEY (organizacao_id, compra_id)
);

ALTER TABLE compras_estornadas ENABLE ROW LEVEL SECURITY;
ALTER TABLE compras_estornadas FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON compras_estornadas
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER ON compras_estornadas FROM flow4tech_app;
REVOKE ALL ON compras_estornadas FROM PUBLIC;

CREATE INDEX contas_pagar_da_compra ON contas_pagar (organizacao_id, compra_id) WHERE compra_id IS NOT NULL;
