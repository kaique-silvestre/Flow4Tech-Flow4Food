-- Cozinha (F4-0324): stations ("pracas") and where each product is prepared.
--   pracas               one row per station of the organization (Cozinha, Bar, Copa). The name is unique per organization ignoring case; a retired one (ativa = false) keeps its row and its history.
--   pracas_da_unidade    the stations a unit works with (no row = the unit does not have it) and which one is its default. At most one default per unit.
--   destinos_de_preparo  where a product, or every product of a category, is prepared. praca_id NULL = "does not pass by a station". No row = inherit (product > category > parent category > default of the unit).
CREATE TABLE pracas (
  id             uuid        PRIMARY KEY,
  organizacao_id uuid        NOT NULL REFERENCES organizacoes (id),
  nome           text        NOT NULL CHECK (length(nome) BETWEEN 1 AND 40),
  ordem          integer     NOT NULL CHECK (ordem BETWEEN 1 AND 999),
  ativa          boolean     NOT NULL DEFAULT true,
  criada_em      timestamptz NOT NULL,
  UNIQUE (organizacao_id, id)
);

CREATE UNIQUE INDEX pracas_nome_por_organizacao ON pracas (organizacao_id, lower(nome));

CREATE TABLE pracas_da_unidade (
  organizacao_id uuid    NOT NULL,
  unidade_id     uuid    NOT NULL,
  praca_id       uuid    NOT NULL,
  padrao         boolean NOT NULL,
  PRIMARY KEY (organizacao_id, unidade_id, praca_id),
  FOREIGN KEY (organizacao_id, unidade_id) REFERENCES unidades (organizacao_id, id),
  FOREIGN KEY (organizacao_id, praca_id) REFERENCES pracas (organizacao_id, id)
);

CREATE UNIQUE INDEX pracas_da_unidade_uma_padrao ON pracas_da_unidade (organizacao_id, unidade_id) WHERE padrao;

CREATE TABLE destinos_de_preparo (
  id             uuid        PRIMARY KEY,
  organizacao_id uuid        NOT NULL,
  produto_id     uuid,
  categoria_id   uuid,
  praca_id       uuid,
  definido_por   uuid        NOT NULL,
  definido_em    timestamptz NOT NULL,
  CHECK (num_nonnulls(produto_id, categoria_id) = 1),
  FOREIGN KEY (organizacao_id, produto_id) REFERENCES produtos (organizacao_id, id),
  FOREIGN KEY (organizacao_id, categoria_id) REFERENCES categorias (organizacao_id, id),
  FOREIGN KEY (organizacao_id, praca_id) REFERENCES pracas (organizacao_id, id),
  FOREIGN KEY (organizacao_id, definido_por) REFERENCES contas (organizacao_id, id)
);

CREATE UNIQUE INDEX destinos_de_preparo_por_produto ON destinos_de_preparo (organizacao_id, produto_id) WHERE produto_id IS NOT NULL;
CREATE UNIQUE INDEX destinos_de_preparo_por_categoria ON destinos_de_preparo (organizacao_id, categoria_id) WHERE categoria_id IS NOT NULL;

ALTER TABLE pracas ENABLE ROW LEVEL SECURITY;
ALTER TABLE pracas FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON pracas
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

ALTER TABLE pracas_da_unidade ENABLE ROW LEVEL SECURITY;
ALTER TABLE pracas_da_unidade FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON pracas_da_unidade
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

ALTER TABLE destinos_de_preparo ENABLE ROW LEVEL SECURITY;
ALTER TABLE destinos_de_preparo FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON destinos_de_preparo
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

-- A station is retired, never deleted.
REVOKE DELETE, TRUNCATE, REFERENCES, TRIGGER ON pracas FROM flow4tech_app;
REVOKE TRUNCATE, REFERENCES, TRIGGER ON pracas_da_unidade, destinos_de_preparo FROM flow4tech_app;
REVOKE ALL ON pracas, pracas_da_unidade, destinos_de_preparo FROM PUBLIC;
