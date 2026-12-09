-- Compras (F4-0208): the remembered matching of note items, per supplier and product code. insumo_id null: ignored. fator: quantity entered per unit of the note.
CREATE TABLE compra_nfe_casamentos (
  organizacao_id uuid          NOT NULL REFERENCES organizacoes (id),
  fornecedor_id  uuid          NOT NULL,
  codigo         text          NOT NULL CHECK (length(codigo) BETWEEN 1 AND 60),
  insumo_id      uuid,
  medida         text,
  fator          numeric(18,6) CHECK (fator > 0),
  atualizado_em  timestamptz   NOT NULL,
  PRIMARY KEY (organizacao_id, fornecedor_id, codigo),
  FOREIGN KEY (organizacao_id, fornecedor_id) REFERENCES fornecedores (organizacao_id, id),
  FOREIGN KEY (organizacao_id, insumo_id) REFERENCES insumos (organizacao_id, id)
);

ALTER TABLE compra_nfe_casamentos ENABLE ROW LEVEL SECURITY;
ALTER TABLE compra_nfe_casamentos FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON compra_nfe_casamentos
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE DELETE, TRUNCATE, REFERENCES, TRIGGER ON compra_nfe_casamentos FROM flow4tech_app;
REVOKE ALL ON compra_nfe_casamentos FROM PUBLIC;
