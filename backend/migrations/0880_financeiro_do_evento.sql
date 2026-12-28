-- F4-0361: the money side of a calendar event (type, act, costs, cover charge). Kept out of calendario_itens on purpose: the common read of the calendar, the iCal feed and the reminders never touch it.
--   eventos_financeiro        one row per SERIES or plain event (data_original NULL) and one per occurrence that has values of its own (data_original = the date the series produced, like calendario_excecoes).
--                             An occurrence without a row inherits the one of the series. consumacao_minima is informative.
--   eventos_financeiro_custos the costs of a row. id is the identity of the cost across the inheritance: an occurrence that gets its own values keeps the ids it had in the series.
--                             real_centavos only exists on a plain event or on one occurrence (the application refuses it on a series).
CREATE TABLE eventos_financeiro (
  id                         uuid PRIMARY KEY,
  organizacao_id             uuid        NOT NULL REFERENCES organizacoes (id),
  item_id                    uuid        NOT NULL,
  data_original              date,
  tipo                       text        CHECK (length(tipo) BETWEEN 1 AND 40),
  atracao                    text        CHECK (length(atracao) BETWEEN 1 AND 80),
  couvert_centavos           bigint      CHECK (couvert_centavos BETWEEN 0 AND 100000000),
  couvert_produto_id         uuid,
  consumacao_minima_centavos bigint      CHECK (consumacao_minima_centavos BETWEEN 0 AND 100000000),
  versao                     integer     NOT NULL DEFAULT 1 CHECK (versao >= 1),
  atualizado_por             uuid        NOT NULL,
  atualizado_em              timestamptz NOT NULL,
  UNIQUE (organizacao_id, id),
  FOREIGN KEY (organizacao_id, item_id) REFERENCES calendario_itens (organizacao_id, id),
  FOREIGN KEY (organizacao_id, couvert_produto_id) REFERENCES produtos (organizacao_id, id)
);
CREATE UNIQUE INDEX eventos_financeiro_ocorrencia ON eventos_financeiro (organizacao_id, item_id, data_original) NULLS NOT DISTINCT;

CREATE TABLE eventos_financeiro_custos (
  organizacao_id    uuid    NOT NULL REFERENCES organizacoes (id),
  financeiro_id     uuid    NOT NULL,
  id                uuid    NOT NULL,
  ordem             integer NOT NULL CHECK (ordem >= 0),
  descricao         text    NOT NULL CHECK (length(descricao) BETWEEN 1 AND 80),
  previsto_centavos bigint  CHECK (previsto_centavos BETWEEN 0 AND 100000000),
  real_centavos     bigint  CHECK (real_centavos BETWEEN 0 AND 100000000),
  PRIMARY KEY (organizacao_id, financeiro_id, id),
  FOREIGN KEY (organizacao_id, financeiro_id) REFERENCES eventos_financeiro (organizacao_id, id) ON DELETE CASCADE,
  CHECK (previsto_centavos IS NOT NULL OR real_centavos IS NOT NULL)
);

ALTER TABLE eventos_financeiro ENABLE ROW LEVEL SECURITY;
ALTER TABLE eventos_financeiro FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON eventos_financeiro
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

ALTER TABLE eventos_financeiro_custos ENABLE ROW LEVEL SECURITY;
ALTER TABLE eventos_financeiro_custos FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON eventos_financeiro_custos
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE TRUNCATE, REFERENCES, TRIGGER ON eventos_financeiro, eventos_financeiro_custos FROM flow4tech_app;
REVOKE ALL ON eventos_financeiro, eventos_financeiro_custos FROM PUBLIC;
