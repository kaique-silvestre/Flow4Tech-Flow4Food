-- Estoque (F4-0206): blind stock counts. A count is of one unit; at most one per unit is not yet decided, so two counts can never adjust the same difference twice.
--   estoque_contagens       aberta -> enviada -> aprovada | recusada (an open one may be refused too). Rows are never deleted.
--   estoque_contagem_itens  what was counted of one item and the balance of the instant the line was saved: the adjustment is contado - saldo_no_momento, added to whatever the balance is at approval,
--                           so what moved after the line was counted is kept. sequencia_no_momento tells the approver that the item moved since. valor_do_ajuste_centavos is set on approval.
CREATE TABLE estoque_contagens (
  id              uuid        PRIMARY KEY,
  organizacao_id  uuid        NOT NULL REFERENCES organizacoes (id),
  unidade_id      uuid        NOT NULL,
  situacao        text        NOT NULL CHECK (situacao IN ('aberta', 'enviada', 'aprovada', 'recusada')),
  aberta_por      uuid        NOT NULL,
  aberta_em       timestamptz NOT NULL,
  enviada_por     uuid,
  enviada_em      timestamptz,
  decidida_por    uuid,
  decidida_em     timestamptz,
  motivo          text        CHECK (length(motivo) BETWEEN 3 AND 170),
  UNIQUE (organizacao_id, id),
  FOREIGN KEY (organizacao_id, unidade_id) REFERENCES unidades (organizacao_id, id)
);

CREATE UNIQUE INDEX estoque_contagens_uma_em_andamento ON estoque_contagens (organizacao_id, unidade_id) WHERE situacao IN ('aberta', 'enviada');

CREATE TABLE estoque_contagem_itens (
  organizacao_id           uuid          NOT NULL REFERENCES organizacoes (id),
  contagem_id              uuid          NOT NULL,
  insumo_id                uuid          NOT NULL,
  contado                  numeric(18,6) NOT NULL CHECK (contado >= 0),
  saldo_no_momento         numeric(18,6) NOT NULL,
  reservado_no_momento     numeric(18,6) NOT NULL,
  sequencia_no_momento     bigint        NOT NULL,
  contado_por              uuid          NOT NULL,
  contado_em               timestamptz   NOT NULL,
  valor_do_ajuste_centavos bigint        CHECK (valor_do_ajuste_centavos >= 0),
  PRIMARY KEY (organizacao_id, contagem_id, insumo_id),
  FOREIGN KEY (organizacao_id, contagem_id) REFERENCES estoque_contagens (organizacao_id, id),
  FOREIGN KEY (organizacao_id, insumo_id) REFERENCES insumos (organizacao_id, id)
);

ALTER TABLE estoque_contagens ENABLE ROW LEVEL SECURITY;
ALTER TABLE estoque_contagens FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON estoque_contagens
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

ALTER TABLE estoque_contagem_itens ENABLE ROW LEVEL SECURITY;
ALTER TABLE estoque_contagem_itens FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON estoque_contagem_itens
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE DELETE, TRUNCATE, REFERENCES, TRIGGER ON estoque_contagens, estoque_contagem_itens FROM flow4tech_app;
REVOKE ALL ON estoque_contagens, estoque_contagem_itens FROM PUBLIC;
