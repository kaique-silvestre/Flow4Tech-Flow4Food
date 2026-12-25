-- Financeiro (F4-0300): the shift close and the settlement of store credit post into the financial accounts.
--   lancamentos_financeiros.origem accepts 'turno-caixa' and 'fiado'.
--   lancamentos_pendentes: the event that found no account to post into (append-only, with a readable reason); nothing is lost and the consumer does not fail.
ALTER TABLE lancamentos_financeiros DROP CONSTRAINT lancamentos_financeiros_origem_check;
ALTER TABLE lancamentos_financeiros ADD CONSTRAINT lancamentos_financeiros_origem_check
  CHECK (origem IN ('conta-pagar', 'conta-pagar-estorno', 'transferencia', 'avulso', 'turno-caixa', 'fiado'));

CREATE TABLE lancamentos_pendentes (
  id             uuid PRIMARY KEY,
  organizacao_id uuid        NOT NULL REFERENCES organizacoes (id),
  unidade_id     uuid        NOT NULL,
  origem         text        NOT NULL CHECK (origem IN ('turno-caixa', 'fiado')),
  origem_id      uuid        NOT NULL,
  valor_centavos bigint      NOT NULL CHECK (valor_centavos > 0),
  motivo         text        NOT NULL CHECK (length(motivo) BETWEEN 3 AND 200),
  criado_em      timestamptz NOT NULL,
  UNIQUE (organizacao_id, id),
  UNIQUE (organizacao_id, origem, origem_id),
  FOREIGN KEY (organizacao_id, unidade_id) REFERENCES unidades (organizacao_id, id)
);

ALTER TABLE lancamentos_pendentes ENABLE ROW LEVEL SECURITY;
ALTER TABLE lancamentos_pendentes FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON lancamentos_pendentes
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER ON lancamentos_pendentes FROM flow4tech_app;
REVOKE ALL ON lancamentos_pendentes FROM PUBLIC;
