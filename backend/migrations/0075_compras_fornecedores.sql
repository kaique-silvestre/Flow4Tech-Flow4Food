-- Compras (F4-0201): the suppliers of an organization and the stock items each one supplies.
--   fornecedores        nome_busca makes the name unique ignoring case and accents; cnpj (stored without punctuation, digits or letters) is unique when given. Never deleted: deactivated.
--   fornecedor_insumos  replaced as a whole when the supplier is edited.
CREATE TABLE fornecedores (
  id             uuid PRIMARY KEY,
  organizacao_id uuid        NOT NULL REFERENCES organizacoes (id),
  nome           text        NOT NULL CHECK (length(nome) BETWEEN 2 AND 80),
  nome_busca     text        NOT NULL GENERATED ALWAYS AS (normaliza_busca(nome)) STORED,
  cnpj           text        CHECK (cnpj ~ '^[0-9A-Z]{12}[0-9]{2}$'),
  contato        text        CHECK (length(contato) BETWEEN 1 AND 80),
  telefone       text        CHECK (length(telefone) BETWEEN 1 AND 30),
  email          text        CHECK (length(email) BETWEEN 1 AND 120),
  ativo          boolean     NOT NULL DEFAULT true,
  versao         integer     NOT NULL DEFAULT 1 CHECK (versao >= 1),
  criado_em      timestamptz NOT NULL,
  atualizado_em  timestamptz NOT NULL,
  UNIQUE (organizacao_id, id),
  UNIQUE (organizacao_id, nome_busca),
  UNIQUE (organizacao_id, cnpj)
);

CREATE TABLE fornecedor_insumos (
  organizacao_id uuid NOT NULL REFERENCES organizacoes (id),
  fornecedor_id  uuid NOT NULL,
  insumo_id      uuid NOT NULL,
  PRIMARY KEY (organizacao_id, fornecedor_id, insumo_id),
  FOREIGN KEY (organizacao_id, fornecedor_id) REFERENCES fornecedores (organizacao_id, id),
  FOREIGN KEY (organizacao_id, insumo_id) REFERENCES insumos (organizacao_id, id)
);

ALTER TABLE fornecedores ENABLE ROW LEVEL SECURITY;
ALTER TABLE fornecedores FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON fornecedores
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

ALTER TABLE fornecedor_insumos ENABLE ROW LEVEL SECURITY;
ALTER TABLE fornecedor_insumos FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON fornecedor_insumos
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE DELETE, TRUNCATE, REFERENCES, TRIGGER ON fornecedores FROM flow4tech_app;
REVOKE TRUNCATE, REFERENCES, TRIGGER ON fornecedor_insumos FROM flow4tech_app;
REVOKE ALL ON fornecedores, fornecedor_insumos FROM PUBLIC;
