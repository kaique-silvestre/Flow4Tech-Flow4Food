-- Estoque (F4-0197, ADR-023): the stock items of an organization, their packages and the materialized balance per unit.
--   insumos             one row per item. unidade_base never changes (every quantity is stored in it). nome_busca makes the name unique ignoring case and accents.
--                       The app credential has no DELETE: an item is deactivated, never removed, so its history stays.
--   insumo_embalagens   how many base units each package holds, exact (numeric). Replaced as a whole when the item is edited.
--   estoque_saldos      quantity and total value in cents per unit and item; the average cost is their ratio, computed on read. Movements (F4-0198) are the only writer.
CREATE TABLE insumos (
  id               uuid PRIMARY KEY,
  organizacao_id   uuid        NOT NULL REFERENCES organizacoes (id),
  nome             text        NOT NULL CHECK (length(nome) BETWEEN 2 AND 80),
  nome_busca       text        NOT NULL GENERATED ALWAYS AS (normaliza_busca(nome)) STORED,
  categoria        text        NOT NULL CHECK (length(categoria) BETWEEN 1 AND 60),
  unidade_base     text        NOT NULL CHECK (unidade_base IN ('un', 'g', 'ml')),
  codigo_barras    text        CHECK (codigo_barras ~ '^[0-9]{8,14}$'),
  controla_estoque boolean     NOT NULL,
  ativo            boolean     NOT NULL DEFAULT true,
  versao           integer     NOT NULL DEFAULT 1 CHECK (versao >= 1),
  criado_em        timestamptz NOT NULL,
  atualizado_em    timestamptz NOT NULL,
  UNIQUE (organizacao_id, id),
  UNIQUE (organizacao_id, nome_busca),
  UNIQUE (organizacao_id, codigo_barras)
);

CREATE TABLE insumo_embalagens (
  organizacao_id uuid          NOT NULL REFERENCES organizacoes (id),
  insumo_id      uuid          NOT NULL,
  posicao        integer       NOT NULL,
  nome           text          NOT NULL CHECK (length(nome) BETWEEN 1 AND 40),
  quantidade     numeric(18,6) NOT NULL CHECK (quantidade > 0),
  PRIMARY KEY (organizacao_id, insumo_id, posicao),
  FOREIGN KEY (organizacao_id, insumo_id) REFERENCES insumos (organizacao_id, id)
);

CREATE TABLE estoque_saldos (
  organizacao_id uuid          NOT NULL REFERENCES organizacoes (id),
  unidade_id     uuid          NOT NULL,
  insumo_id      uuid          NOT NULL,
  quantidade     numeric(18,6) NOT NULL DEFAULT 0,
  valor_centavos bigint        NOT NULL DEFAULT 0,
  PRIMARY KEY (organizacao_id, unidade_id, insumo_id),
  FOREIGN KEY (organizacao_id, unidade_id) REFERENCES unidades (organizacao_id, id),
  FOREIGN KEY (organizacao_id, insumo_id) REFERENCES insumos (organizacao_id, id)
);

ALTER TABLE insumos ENABLE ROW LEVEL SECURITY;
ALTER TABLE insumos FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON insumos
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

ALTER TABLE insumo_embalagens ENABLE ROW LEVEL SECURITY;
ALTER TABLE insumo_embalagens FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON insumo_embalagens
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

ALTER TABLE estoque_saldos ENABLE ROW LEVEL SECURITY;
ALTER TABLE estoque_saldos FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON estoque_saldos
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE DELETE, TRUNCATE, REFERENCES, TRIGGER ON insumos, estoque_saldos FROM flow4tech_app;
REVOKE TRUNCATE, REFERENCES, TRIGGER ON insumo_embalagens FROM flow4tech_app;
REVOKE ALL ON insumos, insumo_embalagens, estoque_saldos FROM PUBLIC;
