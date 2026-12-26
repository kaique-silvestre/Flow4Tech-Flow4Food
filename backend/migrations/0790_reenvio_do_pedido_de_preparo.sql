-- Cozinha (F4-0332): an order sent again to its station because the paper was lost or the screen did not show it. The order keeps the moment of the last time (it goes to the top of the queue, marked);
-- the table keeps every time, append-only, and makes a repeated request harmless (acao_id comes from the client).
ALTER TABLE pedidos_de_preparo ADD COLUMN reenviado_em timestamptz NULL;

CREATE TABLE reenvios_de_preparo (
  organizacao_id uuid        NOT NULL,
  acao_id        uuid        NOT NULL,
  unidade_id     uuid        NOT NULL,
  pedido_id      uuid        NOT NULL,
  usuario_id     uuid        NOT NULL,
  em             timestamptz NOT NULL,
  PRIMARY KEY (organizacao_id, acao_id),
  FOREIGN KEY (organizacao_id, unidade_id) REFERENCES unidades (organizacao_id, id),
  FOREIGN KEY (organizacao_id, pedido_id) REFERENCES pedidos_de_preparo (organizacao_id, id)
);

ALTER TABLE reenvios_de_preparo ENABLE ROW LEVEL SECURITY;
ALTER TABLE reenvios_de_preparo FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON reenvios_de_preparo
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER ON reenvios_de_preparo FROM flow4tech_app;
REVOKE ALL ON reenvios_de_preparo FROM PUBLIC;
