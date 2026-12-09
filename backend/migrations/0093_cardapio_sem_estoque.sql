-- Cardapio (F4-0204): products a unit cannot make with its stock. One row per product and unit while it lasts; the stock side writes and removes it.
-- Separate from produtos.indisponivel (the manual "acabou"), so a replenishment never undoes what a person marked.
CREATE TABLE produtos_sem_estoque (
  organizacao_id uuid        NOT NULL REFERENCES organizacoes (id),
  unidade_id     uuid        NOT NULL,
  produto_id     uuid        NOT NULL,
  desde          timestamptz NOT NULL,
  PRIMARY KEY (organizacao_id, unidade_id, produto_id),
  FOREIGN KEY (organizacao_id, unidade_id) REFERENCES unidades (organizacao_id, id),
  FOREIGN KEY (organizacao_id, produto_id) REFERENCES produtos (organizacao_id, id)
);

ALTER TABLE produtos_sem_estoque ENABLE ROW LEVEL SECURITY;
ALTER TABLE produtos_sem_estoque FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON produtos_sem_estoque
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE UPDATE, TRUNCATE, REFERENCES, TRIGGER ON produtos_sem_estoque FROM flow4tech_app;
REVOKE ALL ON produtos_sem_estoque FROM PUBLIC;
