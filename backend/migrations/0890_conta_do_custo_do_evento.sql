-- F4-0362: which bill to pay was generated from a cost of an event.
--   eventos_financeiro_contas  one row per cost and occurrence (data_original NULL = the plain event). The unique key is what keeps two touches from making two bills; a bill cancelled in Financeiro is
--                              replaced here by the next one (the trail keeps both). It hangs from the ITEM, not from the row of values: a date that inherits the values of the series has no row of its own.
CREATE TABLE eventos_financeiro_contas (
  id             uuid PRIMARY KEY,
  organizacao_id uuid        NOT NULL REFERENCES organizacoes (id),
  item_id        uuid        NOT NULL,
  data_original  date,
  custo_id       uuid        NOT NULL,
  conta_id       uuid        NOT NULL,
  gerada_por     uuid        NOT NULL,
  gerada_em      timestamptz NOT NULL,
  UNIQUE (organizacao_id, conta_id),
  FOREIGN KEY (organizacao_id, item_id) REFERENCES calendario_itens (organizacao_id, id),
  FOREIGN KEY (organizacao_id, conta_id) REFERENCES contas_pagar (organizacao_id, id)
);
CREATE UNIQUE INDEX eventos_financeiro_contas_do_custo ON eventos_financeiro_contas (organizacao_id, item_id, custo_id, data_original) NULLS NOT DISTINCT;

ALTER TABLE eventos_financeiro_contas ENABLE ROW LEVEL SECURITY;
ALTER TABLE eventos_financeiro_contas FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON eventos_financeiro_contas
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE DELETE, TRUNCATE, REFERENCES, TRIGGER ON eventos_financeiro_contas FROM flow4tech_app;
REVOKE ALL ON eventos_financeiro_contas FROM PUBLIC;
