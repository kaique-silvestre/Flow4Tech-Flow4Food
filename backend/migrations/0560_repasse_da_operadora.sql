-- Financeiro (F4-0301): payment methods carry the operator, fee and settlement term; a card or voucher payment becomes a receivable of the operator; a settlement reconciles it.
--   metodos_pagamento           operadora (free text), taxa_bp (percent fee in basis points), taxa_fixa_centavos, prazo_dias + prazo_util (D+N, calendar or business days). The factory rows get the owner's defaults (decision 7).
--   contas_receber              origem repasse|fiado|avulsa (only repasse is born here). Gross, fee and net are FROZEN at the payment (the method's fee changing later touches nothing); a refund lowers bruto_centavos
--                               (abatido_centavos keeps what was taken off) while the receivable is 'aberta'. pagamento_id is unique: one receivable per payment, so a redelivered event cannot duplicate it.
--   contas_receber_baixas       append-only: one row per receivable settled (a settlement may cover several, lote_id), with the account that received.
--   contas_receber_abatimentos  append-only: one row per refund applied (estorno_id is the idempotency key of a redelivered refund event).
ALTER TABLE metodos_pagamento ADD COLUMN operadora text CHECK (operadora IS NULL OR (length(operadora) BETWEEN 2 AND 40 AND operadora = btrim(operadora)));
ALTER TABLE metodos_pagamento ADD COLUMN taxa_bp integer NOT NULL DEFAULT 0 CHECK (taxa_bp BETWEEN 0 AND 10000);
ALTER TABLE metodos_pagamento ADD COLUMN taxa_fixa_centavos bigint NOT NULL DEFAULT 0 CHECK (taxa_fixa_centavos BETWEEN 0 AND 100000);
ALTER TABLE metodos_pagamento ADD COLUMN prazo_dias integer NOT NULL DEFAULT 0 CHECK (prazo_dias BETWEEN 0 AND 365);
ALTER TABLE metodos_pagamento ADD COLUMN prazo_util boolean NOT NULL DEFAULT false;

-- The owner is subject to the forced policy: lifted for this one update (same transaction).
ALTER TABLE metodos_pagamento NO FORCE ROW LEVEL SECURITY;
UPDATE metodos_pagamento SET prazo_dias = CASE chave WHEN 'credito' THEN 30 WHEN 'debito' THEN 1 WHEN 'vale-refeicao' THEN 30 WHEN 'vale' THEN 30 ELSE 0 END WHERE chave IS NOT NULL;
ALTER TABLE metodos_pagamento FORCE ROW LEVEL SECURITY;

CREATE TABLE contas_receber (
  id                 uuid PRIMARY KEY,
  organizacao_id     uuid        NOT NULL REFERENCES organizacoes (id),
  unidade_id         uuid        NOT NULL,
  origem             text        NOT NULL CHECK (origem IN ('repasse', 'fiado', 'avulsa')),
  pagamento_id       uuid,
  operadora          text,
  metodo_nome        text,
  bruto_centavos     bigint      NOT NULL CHECK (bruto_centavos >= 0),
  abatido_centavos   bigint      NOT NULL DEFAULT 0 CHECK (abatido_centavos >= 0),
  taxa_bp            integer     NOT NULL CHECK (taxa_bp BETWEEN 0 AND 10000),
  taxa_fixa_centavos bigint      NOT NULL CHECK (taxa_fixa_centavos >= 0),
  taxa_centavos      bigint      NOT NULL CHECK (taxa_centavos >= 0),
  liquido_centavos   bigint      NOT NULL CHECK (liquido_centavos >= 0 AND liquido_centavos + taxa_centavos = bruto_centavos),
  prazo_dias         integer     NOT NULL CHECK (prazo_dias BETWEEN 0 AND 365),
  prazo_util         boolean     NOT NULL,
  previsto_em        date        NOT NULL,
  situacao           text        NOT NULL CHECK (situacao IN ('aberta', 'baixada', 'cancelada')),
  criada_em          timestamptz NOT NULL,
  atualizada_em      timestamptz NOT NULL,
  UNIQUE (organizacao_id, id),
  FOREIGN KEY (organizacao_id, unidade_id) REFERENCES unidades (organizacao_id, id)
);

CREATE UNIQUE INDEX contas_receber_do_pagamento ON contas_receber (organizacao_id, pagamento_id) WHERE pagamento_id IS NOT NULL;
CREATE INDEX contas_receber_previsto ON contas_receber (organizacao_id, unidade_id, situacao, previsto_em);

CREATE TABLE contas_receber_baixas (
  id                   uuid PRIMARY KEY,
  organizacao_id       uuid        NOT NULL REFERENCES organizacoes (id),
  conta_receber_id     uuid        NOT NULL,
  lote_id              uuid        NOT NULL,
  liquido_centavos     bigint      NOT NULL,
  recebido_em          date        NOT NULL,
  conta_financeira_id  uuid        NOT NULL,
  usuario_id           uuid        NOT NULL,
  criada_em            timestamptz NOT NULL,
  UNIQUE (organizacao_id, id),
  UNIQUE (organizacao_id, conta_receber_id),
  FOREIGN KEY (organizacao_id, conta_receber_id) REFERENCES contas_receber (organizacao_id, id),
  FOREIGN KEY (organizacao_id, conta_financeira_id) REFERENCES contas_financeiras (organizacao_id, id)
);

CREATE TABLE contas_receber_abatimentos (
  organizacao_id    uuid        NOT NULL REFERENCES organizacoes (id),
  estorno_id        uuid        NOT NULL,
  conta_receber_id  uuid        NOT NULL,
  valor_centavos    bigint      NOT NULL CHECK (valor_centavos > 0),
  bruto_apos_centavos bigint    NOT NULL CHECK (bruto_apos_centavos >= 0),
  criado_em         timestamptz NOT NULL,
  PRIMARY KEY (organizacao_id, estorno_id),
  FOREIGN KEY (organizacao_id, conta_receber_id) REFERENCES contas_receber (organizacao_id, id)
);

-- The ledger learns where a settlement's money and its difference come from.
ALTER TABLE lancamentos_financeiros DROP CONSTRAINT lancamentos_financeiros_origem_check;
ALTER TABLE lancamentos_financeiros ADD CONSTRAINT lancamentos_financeiros_origem_check
  CHECK (origem IN ('conta-pagar', 'conta-pagar-estorno', 'transferencia', 'avulso', 'repasse', 'repasse-ajuste'));

ALTER TABLE contas_receber ENABLE ROW LEVEL SECURITY;
ALTER TABLE contas_receber FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON contas_receber
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

ALTER TABLE contas_receber_baixas ENABLE ROW LEVEL SECURITY;
ALTER TABLE contas_receber_baixas FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON contas_receber_baixas
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

ALTER TABLE contas_receber_abatimentos ENABLE ROW LEVEL SECURITY;
ALTER TABLE contas_receber_abatimentos FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON contas_receber_abatimentos
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE DELETE, TRUNCATE, REFERENCES, TRIGGER ON contas_receber FROM flow4tech_app;
REVOKE UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER ON contas_receber_baixas, contas_receber_abatimentos FROM flow4tech_app;
REVOKE ALL ON contas_receber, contas_receber_baixas, contas_receber_abatimentos FROM PUBLIC;
