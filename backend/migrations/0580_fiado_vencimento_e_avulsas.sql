-- Financeiro / Pagamentos (F4-0302): store credit gets a due date and receivables can be entered by hand.
--   lancamentos_fiado.vencimento_em  the due date a NEW credit sale is born with (operating day + the customer's term or the organization's default). Old rows keep NULL: the reader computes
--                                    the date from the purchase day, because the history is append-only and is never rewritten.
--   contas_fiado.prazo_dias          the term exception of one customer (NULL = the organization default, setting fiado.prazo-dias).
--   contas_receber                   an 'avulsa' receivable (event, corporate voucher, space rental) carries a description and a revenue category; recebido_centavos is what came in so far (partial
--                                    settlements); a cancelled one keeps the reason. Gross = net (no fee) and previsto_em is its due date.
--   contas_receber_recebimentos      append-only: one row per (partial) settlement of an avulsa, with the account that received.
ALTER TABLE lancamentos_fiado ADD COLUMN vencimento_em date;
ALTER TABLE contas_fiado ADD COLUMN prazo_dias integer CHECK (prazo_dias IS NULL OR prazo_dias BETWEEN 0 AND 365);

ALTER TABLE contas_receber ADD COLUMN descricao text CHECK (descricao IS NULL OR (length(descricao) BETWEEN 3 AND 200 AND descricao = btrim(descricao)));
ALTER TABLE contas_receber ADD COLUMN categoria_id uuid;
ALTER TABLE contas_receber ADD COLUMN recebido_centavos bigint NOT NULL DEFAULT 0 CHECK (recebido_centavos >= 0);
ALTER TABLE contas_receber ADD COLUMN cancelada_motivo text CHECK (cancelada_motivo IS NULL OR length(cancelada_motivo) BETWEEN 3 AND 200);
ALTER TABLE contas_receber ADD CONSTRAINT contas_receber_categoria_fk FOREIGN KEY (organizacao_id, categoria_id) REFERENCES plano_contas (organizacao_id, id);
ALTER TABLE contas_receber ADD CONSTRAINT contas_receber_avulsa_check CHECK (origem <> 'avulsa' OR (descricao IS NOT NULL AND categoria_id IS NOT NULL AND recebido_centavos <= bruto_centavos));

CREATE TABLE contas_receber_recebimentos (
  id                   uuid PRIMARY KEY,
  organizacao_id       uuid        NOT NULL REFERENCES organizacoes (id),
  conta_receber_id     uuid        NOT NULL,
  valor_centavos       bigint      NOT NULL CHECK (valor_centavos > 0),
  recebido_em          date        NOT NULL,
  conta_financeira_id  uuid        NOT NULL,
  usuario_id           uuid        NOT NULL,
  criada_em            timestamptz NOT NULL,
  UNIQUE (organizacao_id, id),
  FOREIGN KEY (organizacao_id, conta_receber_id) REFERENCES contas_receber (organizacao_id, id),
  FOREIGN KEY (organizacao_id, conta_financeira_id) REFERENCES contas_financeiras (organizacao_id, id)
);

CREATE INDEX contas_receber_recebimentos_da_conta ON contas_receber_recebimentos (organizacao_id, conta_receber_id);

ALTER TABLE lancamentos_financeiros DROP CONSTRAINT lancamentos_financeiros_origem_check;
ALTER TABLE lancamentos_financeiros ADD CONSTRAINT lancamentos_financeiros_origem_check
  CHECK (origem IN ('conta-pagar', 'conta-pagar-estorno', 'transferencia', 'avulso', 'turno-caixa', 'fiado', 'repasse', 'repasse-ajuste', 'conta-receber'));

ALTER TABLE contas_receber_recebimentos ENABLE ROW LEVEL SECURITY;
ALTER TABLE contas_receber_recebimentos FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON contas_receber_recebimentos
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER ON contas_receber_recebimentos FROM flow4tech_app;
REVOKE ALL ON contas_receber_recebimentos FROM PUBLIC;
