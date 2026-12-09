-- Estoque (F4-0199, ADR-023): recipe sheets.
--   fichas       one per product, per option (add-on) or per sub-recipe. id is the product's or the option's id; a sub-recipe has its own id, a name and a measure.
--                rendimento: how many portions (product, option) or how much of its measure (sub-recipe) the lines make. A target without a row has no recipe and sells normally.
--   ficha_itens  one line: an item or a sub-recipe, the quantity (item's base unit, or the sub-recipe's measure) and the percent lost in preparation. Replaced as a whole.
--                The foreign key on receita_id keeps a sub-recipe in use from being removed. Cycles are refused by the application, which serializes the writers of an organization.
CREATE TABLE fichas (
  organizacao_id uuid          NOT NULL REFERENCES organizacoes (id),
  id             uuid          NOT NULL,
  tipo           text          NOT NULL CHECK (tipo IN ('produto', 'opcao', 'receita')),
  nome           text          CHECK (length(nome) BETWEEN 2 AND 80),
  unidade        text          CHECK (unidade IN ('un', 'g', 'ml')),
  rendimento     numeric(18,6) NOT NULL CHECK (rendimento > 0),
  versao         integer       NOT NULL CHECK (versao >= 1),
  atualizado_em  timestamptz   NOT NULL,
  PRIMARY KEY (organizacao_id, id),
  CHECK ((tipo = 'receita') = (nome IS NOT NULL) AND (tipo = 'receita') = (unidade IS NOT NULL))
);

CREATE UNIQUE INDEX fichas_nome_da_receita ON fichas (organizacao_id, normaliza_busca(nome)) WHERE tipo = 'receita';

CREATE TABLE ficha_itens (
  organizacao_id   uuid          NOT NULL REFERENCES organizacoes (id),
  ficha_id         uuid          NOT NULL,
  posicao          integer       NOT NULL,
  insumo_id        uuid,
  receita_id       uuid,
  quantidade       numeric(18,6) NOT NULL CHECK (quantidade > 0),
  perda_percentual numeric(5,2)  NOT NULL CHECK (perda_percentual BETWEEN 0 AND 90),
  PRIMARY KEY (organizacao_id, ficha_id, posicao),
  CHECK ((insumo_id IS NULL) <> (receita_id IS NULL)),
  FOREIGN KEY (organizacao_id, ficha_id) REFERENCES fichas (organizacao_id, id),
  FOREIGN KEY (organizacao_id, insumo_id) REFERENCES insumos (organizacao_id, id),
  FOREIGN KEY (organizacao_id, receita_id) REFERENCES fichas (organizacao_id, id)
);

ALTER TABLE fichas ENABLE ROW LEVEL SECURITY;
ALTER TABLE fichas FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON fichas
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

ALTER TABLE ficha_itens ENABLE ROW LEVEL SECURITY;
ALTER TABLE ficha_itens FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON ficha_itens
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE TRUNCATE, REFERENCES, TRIGGER ON fichas, ficha_itens FROM flow4tech_app;
REVOKE ALL ON fichas, ficha_itens FROM PUBLIC;
