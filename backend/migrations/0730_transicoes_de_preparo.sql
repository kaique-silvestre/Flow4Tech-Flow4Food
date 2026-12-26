-- Cozinha (F4-0326): every step someone gave to an item of the kitchen, append-only. It is what makes a repeated action harmless (acao_id comes from the client, one row per item it moved) and what the
-- report of times reads. No foreign key to the comanda tables or to itens_de_preparo: an undone item leaves the queue, its history stays.
CREATE TABLE transicoes_de_preparo (
  id             uuid        PRIMARY KEY,
  organizacao_id uuid        NOT NULL,
  unidade_id     uuid        NOT NULL,
  acao_id        uuid        NOT NULL,
  acao           text        NOT NULL CHECK (acao IN ('comecar', 'pronto', 'entregue', 'voltar')),
  -- What the action aimed at: the order or the item of the route. Repeating the id for another target or action is refused.
  alvo_id        uuid        NOT NULL,
  pedido_id      uuid        NOT NULL,
  item_id        uuid        NOT NULL,
  de             text        NOT NULL,
  para           text        NOT NULL,
  usuario_id     uuid        NOT NULL,
  em             timestamptz NOT NULL,
  UNIQUE (organizacao_id, acao_id, item_id),
  FOREIGN KEY (organizacao_id, unidade_id) REFERENCES unidades (organizacao_id, id),
  FOREIGN KEY (organizacao_id, pedido_id) REFERENCES pedidos_de_preparo (organizacao_id, id)
);

CREATE INDEX transicoes_de_preparo_por_item ON transicoes_de_preparo (organizacao_id, item_id);
CREATE INDEX transicoes_de_preparo_por_unidade ON transicoes_de_preparo (organizacao_id, unidade_id, em);

ALTER TABLE transicoes_de_preparo ENABLE ROW LEVEL SECURITY;
ALTER TABLE transicoes_de_preparo FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON transicoes_de_preparo
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER ON transicoes_de_preparo FROM flow4tech_app;
REVOKE ALL ON transicoes_de_preparo FROM PUBLIC;
