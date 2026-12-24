-- Financeiro (F4-0299): financial accounts (where the money is) and their immutable ledger.
--   contas_financeiras        cash of a unit, bank account or card-operator wallet. unidade_id NULL = an account of the whole organization.
--                             saldo_centavos is MATERIALIZED (initial balance + sum of the ledger), changed only by the application under the row lock, in the transaction of the posting.
--   lancamentos_financeiros   append-only, one leg per row (single entry), signed cents. A transfer is two rows of one grupo_id. chave is unique per organization (idempotency).
-- A payment of a bill now says which account the money left (NULL on the payments that came before this migration: they stay out of every balance).
CREATE TABLE contas_financeiras (
  id                     uuid PRIMARY KEY,
  organizacao_id         uuid        NOT NULL REFERENCES organizacoes (id),
  unidade_id             uuid,
  tipo                   text        NOT NULL CHECK (tipo IN ('caixa', 'banco', 'operadora')),
  nome                   text        NOT NULL CHECK (length(nome) BETWEEN 2 AND 60),
  nome_busca             text        NOT NULL GENERATED ALWAYS AS (normaliza_busca(nome)) STORED,
  ativa                  boolean     NOT NULL DEFAULT true,
  saldo_inicial_centavos bigint      NOT NULL,
  saldo_inicial_em       date        NOT NULL,
  saldo_centavos         bigint      NOT NULL,
  criada_por             uuid        NOT NULL,
  criada_em              timestamptz NOT NULL,
  atualizada_em          timestamptz NOT NULL,
  UNIQUE (organizacao_id, id),
  FOREIGN KEY (organizacao_id, unidade_id) REFERENCES unidades (organizacao_id, id)
);

CREATE UNIQUE INDEX contas_financeiras_nome ON contas_financeiras (organizacao_id, nome_busca);
CREATE INDEX contas_financeiras_da_unidade ON contas_financeiras (organizacao_id, unidade_id);

CREATE TABLE lancamentos_financeiros (
  id             uuid PRIMARY KEY,
  organizacao_id uuid        NOT NULL REFERENCES organizacoes (id),
  conta_id       uuid        NOT NULL,
  valor_centavos bigint      NOT NULL CHECK (valor_centavos <> 0),
  competencia    date        NOT NULL,
  caixa_em       date        NOT NULL,
  categoria_id   uuid,
  unidade_id     uuid        NOT NULL,
  origem         text        NOT NULL CHECK (origem IN ('conta-pagar', 'conta-pagar-estorno', 'transferencia', 'avulso')),
  origem_id      uuid,
  grupo_id       uuid,
  chave          text        NOT NULL CHECK (length(chave) BETWEEN 1 AND 120),
  motivo         text        CHECK (motivo IS NULL OR length(motivo) BETWEEN 3 AND 200),
  usuario_id     uuid        NOT NULL,
  criado_em      timestamptz NOT NULL,
  UNIQUE (organizacao_id, id),
  UNIQUE (organizacao_id, chave),
  FOREIGN KEY (organizacao_id, conta_id) REFERENCES contas_financeiras (organizacao_id, id),
  FOREIGN KEY (organizacao_id, categoria_id) REFERENCES plano_contas (organizacao_id, id),
  FOREIGN KEY (organizacao_id, unidade_id) REFERENCES unidades (organizacao_id, id)
);

CREATE INDEX lancamentos_financeiros_da_conta ON lancamentos_financeiros (organizacao_id, conta_id, caixa_em, criado_em, id);
CREATE INDEX lancamentos_financeiros_da_origem ON lancamentos_financeiros (organizacao_id, origem, origem_id);

ALTER TABLE contas_pagar_pagamentos ADD COLUMN conta_financeira_id uuid;
ALTER TABLE contas_pagar_pagamentos ADD CONSTRAINT contas_pagar_pagamentos_conta_financeira_fkey
  FOREIGN KEY (organizacao_id, conta_financeira_id) REFERENCES contas_financeiras (organizacao_id, id);

ALTER TABLE contas_financeiras ENABLE ROW LEVEL SECURITY;
ALTER TABLE contas_financeiras FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON contas_financeiras
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

ALTER TABLE lancamentos_financeiros ENABLE ROW LEVEL SECURITY;
ALTER TABLE lancamentos_financeiros FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON lancamentos_financeiros
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE DELETE, TRUNCATE, REFERENCES, TRIGGER ON contas_financeiras FROM flow4tech_app;
REVOKE UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER ON lancamentos_financeiros FROM flow4tech_app;
REVOKE ALL ON contas_financeiras, lancamentos_financeiros FROM PUBLIC;
