-- Cardapio (F4-0355): every change of a product price, append-only (ADR-040).
--   tipo        normal (produtos.preco_centavos), promocao (its price or its window) or unidade (produtos_preco_unidade; only then unidade_id is set).
--   de/para     integer cents; null means "there was none" (no promotion, no unit price). inicio/fim: the window of the promotion after the change.
--   origem      the path that changed it. Starts empty: the past is not rebuilt from the audit trail, and creating a product is not a change.
CREATE TABLE produtos_historico_precos (
  id             uuid        PRIMARY KEY,
  organizacao_id uuid        NOT NULL REFERENCES organizacoes (id),
  produto_id     uuid        NOT NULL,
  unidade_id     uuid,
  tipo           text        NOT NULL CHECK (tipo IN ('normal', 'promocao', 'unidade')),
  de_centavos    bigint      CHECK (de_centavos >= 0),
  para_centavos  bigint      CHECK (para_centavos >= 0),
  inicio         timestamptz,
  fim            timestamptz,
  origem         text        NOT NULL CHECK (origem IN ('cadastro', 'planilha', 'simulador')),
  usuario_id     uuid        NOT NULL,
  criado_em      timestamptz NOT NULL,
  CHECK ((tipo = 'unidade') = (unidade_id IS NOT NULL)),
  CHECK (tipo <> 'normal' OR (de_centavos IS NOT NULL AND para_centavos IS NOT NULL)),
  CHECK (de_centavos IS NOT NULL OR para_centavos IS NOT NULL),
  CHECK ((tipo = 'promocao' AND para_centavos IS NOT NULL) = (inicio IS NOT NULL)),
  CHECK ((inicio IS NULL) = (fim IS NULL)),
  FOREIGN KEY (organizacao_id, produto_id) REFERENCES produtos (organizacao_id, id),
  FOREIGN KEY (organizacao_id, unidade_id) REFERENCES unidades (organizacao_id, id)
);

CREATE INDEX produtos_historico_precos_produto ON produtos_historico_precos (organizacao_id, produto_id, criado_em DESC, id DESC);

ALTER TABLE produtos_historico_precos ENABLE ROW LEVEL SECURITY;
ALTER TABLE produtos_historico_precos FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON produtos_historico_precos
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER ON produtos_historico_precos FROM flow4tech_app;
REVOKE ALL ON produtos_historico_precos FROM PUBLIC;
