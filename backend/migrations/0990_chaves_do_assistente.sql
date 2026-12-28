-- Assistente de IA (F4-0372): the AI key of the organization and the exception of a unit (ADR-043).
--   assistente_chaves  one row per layer. unidade_id NULL = the organization's key, which every unit uses. A unit row is either the unit's own key ("chave") or "sem-ia": that unit works without AI.
--                      chave_cifrada is the AES-256-GCM envelope made by the application (the master key never reaches the database); "final" is the last four characters, all that is ever shown again.
--                      aviso_*: which text of the notice was accepted for this provider, by whom and when. Removing a key deletes the row: the audit trail keeps the history, never the key.
CREATE TABLE assistente_chaves (
  id              uuid        PRIMARY KEY,
  organizacao_id  uuid        NOT NULL REFERENCES organizacoes (id),
  unidade_id      uuid,
  modo            text        NOT NULL CHECK (modo IN ('chave', 'sem-ia')),
  provedor        text        CHECK (length(provedor) BETWEEN 1 AND 40),
  chave_cifrada   bytea       CHECK (length(chave_cifrada) BETWEEN 30 AND 1000),
  final           text        CHECK (length(final) = 4),
  modelo          text        CHECK (length(modelo) BETWEEN 1 AND 200),
  modelo_nome     text        CHECK (length(modelo_nome) BETWEEN 1 AND 200),
  aviso_versao    integer     CHECK (aviso_versao >= 1),
  aceito_por      uuid,
  aceito_em       timestamptz,
  alterada_por    uuid        NOT NULL,
  alterada_em     timestamptz NOT NULL,
  UNIQUE NULLS NOT DISTINCT (organizacao_id, unidade_id),
  FOREIGN KEY (organizacao_id, unidade_id) REFERENCES unidades (organizacao_id, id),
  CHECK (modo = 'chave' OR unidade_id IS NOT NULL),
  CHECK (num_nonnulls(provedor, chave_cifrada, final, modelo, modelo_nome, aviso_versao, aceito_por, aceito_em) = CASE modo WHEN 'chave' THEN 8 ELSE 0 END)
);

ALTER TABLE assistente_chaves ENABLE ROW LEVEL SECURITY;
ALTER TABLE assistente_chaves FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON assistente_chaves
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE TRUNCATE, REFERENCES, TRIGGER ON assistente_chaves FROM flow4tech_app;
REVOKE ALL ON assistente_chaves FROM PUBLIC;
