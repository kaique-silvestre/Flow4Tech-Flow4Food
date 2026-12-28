-- F4-0363 (ADR-041): what one unit sold in the window of an event, frozen when every comanda of the window is closed. Outlives the archiving of the month.
--   relatorio_vendas_janela  one row per (unit, window). The key is the window and not the event: moving, splitting or deleting the event in the calendar never loses what was sold, and two events at the same
--                            time read the same row. `produtos` is a jsonb with one line per product (quantity, net revenue, frozen cost). No foreign key to a comanda or to the calendar.
--   rodadas_por_envio        the read by the instant of the launch.
CREATE TABLE relatorio_vendas_janela (
  organizacao_id uuid        NOT NULL REFERENCES organizacoes (id),
  unidade_id     uuid        NOT NULL,
  desde          timestamptz NOT NULL,
  ate            timestamptz NOT NULL,
  comandas       integer     NOT NULL CHECK (comandas >= 0),
  produtos       jsonb       NOT NULL,
  congelado_em   timestamptz NOT NULL,
  PRIMARY KEY (organizacao_id, unidade_id, desde, ate),
  FOREIGN KEY (organizacao_id, unidade_id) REFERENCES unidades (organizacao_id, id),
  CHECK (ate > desde)
);

ALTER TABLE relatorio_vendas_janela ENABLE ROW LEVEL SECURITY;
ALTER TABLE relatorio_vendas_janela FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON relatorio_vendas_janela
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE TRUNCATE, REFERENCES, TRIGGER ON relatorio_vendas_janela FROM flow4tech_app;
REVOKE ALL ON relatorio_vendas_janela FROM PUBLIC;

CREATE INDEX rodadas_por_envio ON rodadas (organizacao_id, unidade_id, enviada_em);
