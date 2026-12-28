-- Compras (F4-0366): the delivery routine of a supplier and the preferred supplier of a stock item. All of it is optional.
--   fornecedores                 dias_de_entrega is a bitmask (bit 0 = Sunday .. bit 6 = Saturday, 0 = no routine); horario_limite is the unit's local time (null: the whole day); antecedencia_dias counts back from the
--                                delivery day (0: the same day). mostra_precos_no_pedido is off: a price only leaves the house when the owner says so.
--   insumo_fornecedor_preferido  at most one choice per item. It points to the link, so it goes away when the supplier stops supplying the item; the application removes it when the supplier is deactivated.
ALTER TABLE fornecedores
  ADD COLUMN dias_de_entrega         smallint NOT NULL DEFAULT 0 CHECK (dias_de_entrega BETWEEN 0 AND 127),
  ADD COLUMN horario_limite          time,
  ADD COLUMN antecedencia_dias       smallint NOT NULL DEFAULT 1 CHECK (antecedencia_dias BETWEEN 0 AND 30),
  ADD COLUMN condicao_de_pagamento   text     CHECK (length(condicao_de_pagamento) BETWEEN 1 AND 80),
  ADD COLUMN mostra_precos_no_pedido boolean  NOT NULL DEFAULT false;

CREATE TABLE insumo_fornecedor_preferido (
  organizacao_id uuid NOT NULL REFERENCES organizacoes (id),
  insumo_id      uuid NOT NULL,
  fornecedor_id  uuid NOT NULL,
  PRIMARY KEY (organizacao_id, insumo_id),
  FOREIGN KEY (organizacao_id, fornecedor_id, insumo_id) REFERENCES fornecedor_insumos (organizacao_id, fornecedor_id, insumo_id) ON DELETE CASCADE
);
CREATE INDEX insumo_fornecedor_preferido_por_fornecedor ON insumo_fornecedor_preferido (organizacao_id, fornecedor_id);

ALTER TABLE insumo_fornecedor_preferido ENABLE ROW LEVEL SECURITY;
ALTER TABLE insumo_fornecedor_preferido FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON insumo_fornecedor_preferido
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE TRUNCATE, REFERENCES, TRIGGER ON insumo_fornecedor_preferido FROM flow4tech_app;
REVOKE ALL ON insumo_fornecedor_preferido FROM PUBLIC;
