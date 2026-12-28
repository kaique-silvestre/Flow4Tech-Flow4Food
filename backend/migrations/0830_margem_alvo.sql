-- Margem-alvo (F4-0356, ADR-040): the target set for one product, or for every product of a category, in the whole organization.
--   No row = inherit: product > category > parent category > the house (setting estoque.margem-minima, which is per unit). Removing the row makes it inherit again; the trail keeps what it was.
CREATE TABLE margens_alvo (
  id             uuid        PRIMARY KEY,
  organizacao_id uuid        NOT NULL REFERENCES organizacoes (id),
  produto_id     uuid,
  categoria_id   uuid,
  percentual     integer     NOT NULL CHECK (percentual BETWEEN 0 AND 99),
  definido_por   uuid        NOT NULL,
  definido_em    timestamptz NOT NULL,
  CHECK (num_nonnulls(produto_id, categoria_id) = 1),
  FOREIGN KEY (organizacao_id, produto_id) REFERENCES produtos (organizacao_id, id),
  FOREIGN KEY (organizacao_id, categoria_id) REFERENCES categorias (organizacao_id, id),
  FOREIGN KEY (organizacao_id, definido_por) REFERENCES contas (organizacao_id, id)
);

CREATE UNIQUE INDEX margens_alvo_por_produto ON margens_alvo (organizacao_id, produto_id) WHERE produto_id IS NOT NULL;
CREATE UNIQUE INDEX margens_alvo_por_categoria ON margens_alvo (organizacao_id, categoria_id) WHERE categoria_id IS NOT NULL;

ALTER TABLE margens_alvo ENABLE ROW LEVEL SECURITY;
ALTER TABLE margens_alvo FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON margens_alvo
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE TRUNCATE, REFERENCES, TRIGGER ON margens_alvo FROM flow4tech_app;
REVOKE ALL ON margens_alvo FROM PUBLIC;
