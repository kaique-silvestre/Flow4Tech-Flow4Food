-- Comandas x Estoque (F4-0200, ADR-023): what each sold line takes from stock, frozen at launch.
--   itens_comanda   gains ficha_quantidade (the quantity the frozen figures are for; null: no recipe), custo_centavos and custo_completo. A later change of the quantity scales them; they are never rewritten.
--   item_consumos   one row per stock item of the line, for ficha_quantidade units. controla_estoque false: kept for history, never reserved nor written off. Insert only.
-- The reservations of the open lines are what estoque_saldos.reservado adds up to.
ALTER TABLE itens_comanda
  ADD COLUMN ficha_quantidade integer CHECK (ficha_quantidade >= 1),
  ADD COLUMN custo_centavos   bigint  CHECK (custo_centavos >= 0),
  ADD COLUMN custo_completo   boolean,
  ADD CONSTRAINT itens_comanda_custo_junto CHECK ((ficha_quantidade IS NULL) = (custo_centavos IS NULL) AND (ficha_quantidade IS NULL) = (custo_completo IS NULL));

CREATE TABLE item_consumos (
  organizacao_id   uuid          NOT NULL REFERENCES organizacoes (id),
  item_id          uuid          NOT NULL,
  insumo_id        uuid          NOT NULL,
  quantidade       numeric(18,6) NOT NULL CHECK (quantidade > 0),
  controla_estoque boolean       NOT NULL,
  PRIMARY KEY (organizacao_id, item_id, insumo_id),
  FOREIGN KEY (organizacao_id, item_id) REFERENCES itens_comanda (organizacao_id, id),
  FOREIGN KEY (organizacao_id, insumo_id) REFERENCES insumos (organizacao_id, id)
);

ALTER TABLE item_consumos ENABLE ROW LEVEL SECURITY;
ALTER TABLE item_consumos FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON item_consumos
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER ON item_consumos FROM flow4tech_app;
REVOKE ALL ON item_consumos FROM PUBLIC;
