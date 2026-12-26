-- F4-0320: register of the monthly cold copies of the audit trail (one row per organization and month). Tenant table, exact RLS shape of auditoria_verificacao.
-- The trail itself is NEVER deleted by this feature; this row says "month M was copied to the cold layer under `chave`, and its last record had this hash" (the anchor).
-- Immutable for the application credential: INSERT and SELECT only (a copy is made once; a different one would defeat the anchor).
CREATE TABLE auditoria_copia_fria (
  organizacao_id    uuid NOT NULL REFERENCES organizacoes (id),
  mes               text NOT NULL CHECK (mes ~ '^[0-9]{4}-(0[1-9]|1[0-2])$'),
  chave             text NOT NULL,
  contagem          integer NOT NULL CHECK (contagem >= 1),
  sequencia_inicial bigint NOT NULL CHECK (sequencia_inicial >= 1),
  sequencia_final   bigint NOT NULL CHECK (sequencia_final >= sequencia_inicial),
  ancora_hash       bytea NOT NULL CHECK (octet_length(ancora_hash) = 32),
  copiado_em        timestamptz NOT NULL,
  PRIMARY KEY (organizacao_id, mes)
);

ALTER TABLE auditoria_copia_fria ENABLE ROW LEVEL SECURITY;
ALTER TABLE auditoria_copia_fria FORCE  ROW LEVEL SECURITY;

CREATE POLICY isolamento ON auditoria_copia_fria
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER ON auditoria_copia_fria FROM flow4tech_app;
REVOKE ALL ON auditoria_copia_fria FROM PUBLIC;
