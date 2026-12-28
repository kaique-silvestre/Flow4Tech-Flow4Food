-- Assistente de IA (F4-0376): the cards that wait for the person (ADR-043). The assistant never writes to a comanda: it leaves a card here and only the person's own tap, on a route no tool leads to, does it.
--   One row per card, of ONE person, in ONE session and unit. id is also the idempotency key of the action (the id of the comanda opened, or of the round launched), so confirming twice does it once.
--   dados: what the action needs to run, resolved by the server. cartao: what the person read. versao: the version of the comanda the card shows; another one by then means the card is over.
--   depende_de: the card that has to be confirmed first ("open the table" before "launch on it").
--   comanda_id has no foreign key: the comanda may not exist yet, and a key would hold back the monthly archive.
-- A card goes away with its conversation. What was done stays in the audit trail, with what was asked for.
ALTER TABLE assistente_trocas ADD CONSTRAINT assistente_trocas_organizacao_id_id_key UNIQUE (organizacao_id, id);

CREATE TABLE propostas_do_assistente (
  id              uuid        PRIMARY KEY,
  organizacao_id  uuid        NOT NULL REFERENCES organizacoes (id),
  unidade_id      uuid        NOT NULL,
  conta_id        uuid        NOT NULL,
  sessao_id       uuid        NOT NULL,
  troca_id        uuid        NOT NULL,
  acao            text        NOT NULL CHECK (length(acao) BETWEEN 1 AND 40),
  comanda_id      uuid        NOT NULL,
  versao          integer     CHECK (versao >= 1),
  depende_de      uuid,
  dados           jsonb       NOT NULL,
  cartao          jsonb       NOT NULL,
  pedido          text        NOT NULL CHECK (length(pedido) BETWEEN 1 AND 2000),
  modelo          text        NOT NULL CHECK (length(modelo) BETWEEN 1 AND 200),
  estado          text        NOT NULL CHECK (estado IN ('pendente', 'confirmada', 'descartada', 'vencida')),
  criada_em       timestamptz NOT NULL,
  vence_em        timestamptz NOT NULL,
  encerrada_em    timestamptz,
  UNIQUE (organizacao_id, id),
  CHECK ((estado = 'pendente') = (encerrada_em IS NULL)),
  FOREIGN KEY (organizacao_id, unidade_id) REFERENCES unidades (organizacao_id, id),
  FOREIGN KEY (organizacao_id, troca_id) REFERENCES assistente_trocas (organizacao_id, id) ON DELETE CASCADE,
  FOREIGN KEY (organizacao_id, depende_de) REFERENCES propostas_do_assistente (organizacao_id, id) ON DELETE CASCADE
);
CREATE INDEX propostas_do_assistente_da_troca ON propostas_do_assistente (organizacao_id, troca_id);
CREATE INDEX propostas_do_assistente_que_esperam ON propostas_do_assistente (organizacao_id, depende_de) WHERE depende_de IS NOT NULL;

ALTER TABLE propostas_do_assistente ENABLE ROW LEVEL SECURITY;
ALTER TABLE propostas_do_assistente FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON propostas_do_assistente
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE TRUNCATE, REFERENCES, TRIGGER ON propostas_do_assistente FROM flow4tech_app;
REVOKE ALL ON propostas_do_assistente FROM PUBLIC;
