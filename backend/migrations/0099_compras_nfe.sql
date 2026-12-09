-- Compras (F4-0208): imported NF-e.
--   compra_notas           one row per import. ativa: the purchase was neither cancelled nor reversed; only active rows hold the access key, so a note of a reversed purchase may come again.
--   compra_nota_arquivos   the original XML as it arrived (ADR-024). Never changed.
CREATE TABLE compra_notas (
  id             uuid PRIMARY KEY,
  organizacao_id uuid        NOT NULL REFERENCES organizacoes (id),
  chave_acesso   text        NOT NULL CHECK (length(chave_acesso) = 44),
  numero         bigint      NOT NULL CHECK (numero >= 1),
  compra_id      uuid        NOT NULL,
  chave_pedido   uuid        NOT NULL,
  usuario_id     uuid        NOT NULL,
  importada_em   timestamptz NOT NULL,
  ativa          boolean     NOT NULL DEFAULT true,
  UNIQUE (organizacao_id, id),
  FOREIGN KEY (organizacao_id, compra_id) REFERENCES compras (organizacao_id, id)
);

CREATE UNIQUE INDEX compra_notas_chave_ativa ON compra_notas (organizacao_id, chave_acesso) WHERE ativa;
CREATE INDEX compra_notas_da_compra ON compra_notas (organizacao_id, compra_id);

CREATE TABLE compra_nota_arquivos (
  organizacao_id uuid  NOT NULL REFERENCES organizacoes (id),
  nota_id        uuid  NOT NULL,
  conteudo       bytea NOT NULL CHECK (octet_length(conteudo) <= 524288),
  PRIMARY KEY (organizacao_id, nota_id),
  FOREIGN KEY (organizacao_id, nota_id) REFERENCES compra_notas (organizacao_id, id)
);

ALTER TABLE compra_notas ENABLE ROW LEVEL SECURITY;
ALTER TABLE compra_notas FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON compra_notas
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

ALTER TABLE compra_nota_arquivos ENABLE ROW LEVEL SECURITY;
ALTER TABLE compra_nota_arquivos FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON compra_nota_arquivos
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE DELETE, TRUNCATE, REFERENCES, TRIGGER ON compra_notas FROM flow4tech_app;
REVOKE UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER ON compra_nota_arquivos FROM flow4tech_app;
REVOKE ALL ON compra_notas, compra_nota_arquivos FROM PUBLIC;
