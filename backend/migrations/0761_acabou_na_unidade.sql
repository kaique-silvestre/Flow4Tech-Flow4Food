-- Cardapio (F4-0329): the "acabou" somebody marked in ONE unit (the kitchen when it refuses an item, or the menu screen). One row per product and unit while it lasts.
-- Separate from produtos.indisponivel (the whole organization) and from produtos_sem_estoque (automatic), so that none of them undoes another.
CREATE TABLE produtos_acabou_na_unidade (
  organizacao_id uuid        NOT NULL REFERENCES organizacoes (id),
  unidade_id     uuid        NOT NULL,
  produto_id     uuid        NOT NULL,
  desde          timestamptz NOT NULL,
  PRIMARY KEY (organizacao_id, unidade_id, produto_id),
  FOREIGN KEY (organizacao_id, unidade_id) REFERENCES unidades (organizacao_id, id),
  FOREIGN KEY (organizacao_id, produto_id) REFERENCES produtos (organizacao_id, id)
);

ALTER TABLE produtos_acabou_na_unidade ENABLE ROW LEVEL SECURITY;
ALTER TABLE produtos_acabou_na_unidade FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON produtos_acabou_na_unidade
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE UPDATE, TRUNCATE, REFERENCES, TRIGGER ON produtos_acabou_na_unidade FROM flow4tech_app;
REVOKE ALL ON produtos_acabou_na_unidade FROM PUBLIC;
