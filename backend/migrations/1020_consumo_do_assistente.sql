-- Assistente de IA (F4-0375): how much the house lets it be used and how much it was used (ADR-043). Tokens as the provider counts them, never money: its price changes.
--   assistente_limites   one row per organization that changed something; no row = the defaults of the code. teto_mensal NULL = no ceiling. The history is the audit trail.
--   assistente_consumo   what each person used in each unit on each day (the day of the organization's time zone). Survives the conversation, which can be deleted: it has no text.
--   assistente_reservas  what a step being answered now may still use. Taken before the provider is called and gone when it is settled; one older than the longest answer was left by a server that died and counts for nothing.
CREATE TABLE assistente_limites (
  organizacao_id     uuid        PRIMARY KEY REFERENCES organizacoes (id),
  mensagens_por_dia  integer     NOT NULL CHECK (mensagens_por_dia BETWEEN 1 AND 1000),
  teto_mensal        bigint      CHECK (teto_mensal BETWEEN 100000 AND 100000000000),
  alterado_por       uuid        NOT NULL,
  alterado_em        timestamptz NOT NULL
);

CREATE TABLE assistente_consumo (
  organizacao_id  uuid    NOT NULL REFERENCES organizacoes (id),
  dia             date    NOT NULL,
  conta_id        uuid    NOT NULL,
  unidade_id      uuid    NOT NULL,
  mensagens       integer NOT NULL CHECK (mensagens >= 0),
  tokens          bigint  NOT NULL CHECK (tokens >= 0),
  PRIMARY KEY (organizacao_id, dia, conta_id, unidade_id),
  FOREIGN KEY (organizacao_id, unidade_id) REFERENCES unidades (organizacao_id, id)
);

CREATE TABLE assistente_reservas (
  id              uuid        PRIMARY KEY,
  organizacao_id  uuid        NOT NULL REFERENCES organizacoes (id),
  tokens          bigint      NOT NULL CHECK (tokens > 0),
  criada_em       timestamptz NOT NULL
);
CREATE INDEX assistente_reservas_vivas ON assistente_reservas (organizacao_id, criada_em);

ALTER TABLE assistente_limites ENABLE ROW LEVEL SECURITY;
ALTER TABLE assistente_limites FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON assistente_limites
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

ALTER TABLE assistente_consumo ENABLE ROW LEVEL SECURITY;
ALTER TABLE assistente_consumo FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON assistente_consumo
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

ALTER TABLE assistente_reservas ENABLE ROW LEVEL SECURITY;
ALTER TABLE assistente_reservas FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON assistente_reservas
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE TRUNCATE, REFERENCES, TRIGGER ON assistente_limites, assistente_consumo, assistente_reservas FROM flow4tech_app;
REVOKE ALL ON assistente_limites, assistente_consumo, assistente_reservas FROM PUBLIC;
