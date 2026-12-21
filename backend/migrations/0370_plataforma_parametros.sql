-- F4-0280: parametros globais da plataforma, versionados. Cada linha e UMA versao do documento inteiro (padroes de assinatura, contato e textos, limites padrao, lista de IP
-- permitidos da Control Tower), com autor e motivo. Sem organizacao_id e sem RLS (como as outras tabelas plataforma_*); append-only por PRIVILEGIO (o papel so tem SELECT e INSERT).
-- Sem linha nenhuma vale a "versao 0": os padroes e a lista de IP da configuracao do host (semente).
CREATE TABLE plataforma_parametros_versoes (
  versao           integer     PRIMARY KEY CHECK (versao >= 1),
  valores          jsonb       NOT NULL,
  motivo           text        NOT NULL CHECK (length(motivo) BETWEEN 5 AND 500),
  administrador_id uuid        NOT NULL REFERENCES plataforma_administradores (id),
  restaura_versao  integer     REFERENCES plataforma_parametros_versoes (versao),
  criada_em        timestamptz NOT NULL,
  CHECK (restaura_versao IS NULL OR restaura_versao < versao)
);

REVOKE ALL ON plataforma_parametros_versoes FROM PUBLIC;
REVOKE ALL ON plataforma_parametros_versoes FROM flow4tech_app;
GRANT SELECT, INSERT ON plataforma_parametros_versoes TO flow4tech_plataforma;
