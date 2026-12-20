-- A versao da ficha nunca volta (F4-0270): remover a ficha apaga a linha e a proxima do mesmo alvo nascia na versao 1 de novo, entao uma tela que leu a versao 1 antiga passava na checagem
-- e gravava por cima da ficha recriada. A ultima versao de cada ficha removida fica aqui; a ficha recriada continua de onde parou. Uma linha por alvo (produto, opcao ou receita), so cresce.
CREATE TABLE fichas_versoes_removidas (
  organizacao_id uuid        NOT NULL REFERENCES organizacoes (id),
  id             uuid        NOT NULL,
  ultima_versao  integer     NOT NULL CHECK (ultima_versao >= 1),
  removida_em    timestamptz NOT NULL DEFAULT now(),
  PRIMARY KEY (organizacao_id, id)
);

ALTER TABLE fichas_versoes_removidas ENABLE ROW LEVEL SECURITY;
ALTER TABLE fichas_versoes_removidas FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON fichas_versoes_removidas
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE TRUNCATE, REFERENCES, TRIGGER ON fichas_versoes_removidas FROM flow4tech_app;
REVOKE ALL ON fichas_versoes_removidas FROM PUBLIC;
