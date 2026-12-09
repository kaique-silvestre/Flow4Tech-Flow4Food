-- Financeiro (F4-0223): accounts payable.
--   categorias_despesa             expense categories of the organization (the DRE groups by them).
--   contas_pagar                   one row per bill; a split or a monthly repetition is several rows of one grupo_id. pago_centavos = paid and not reversed, kept in step by the application under the row lock.
--   contas_pagar_pagamentos        every payment; never changed or deleted.
--   contas_pagar_estornos          the reversal of a payment (at most one), beside it.
--   contas_pagar_anexos            the attached files (ADR-025), never changed.
CREATE TABLE categorias_despesa (
  id             uuid PRIMARY KEY,
  organizacao_id uuid        NOT NULL REFERENCES organizacoes (id),
  nome           text        NOT NULL CHECK (length(nome) BETWEEN 2 AND 40),
  nome_busca     text        NOT NULL GENERATED ALWAYS AS (normaliza_busca(nome)) STORED,
  ativo          boolean     NOT NULL DEFAULT true,
  criado_em      timestamptz NOT NULL,
  UNIQUE (organizacao_id, id)
);

CREATE UNIQUE INDEX categorias_despesa_nome ON categorias_despesa (organizacao_id, nome_busca);

CREATE TABLE contas_pagar (
  id              uuid PRIMARY KEY,
  organizacao_id  uuid        NOT NULL REFERENCES organizacoes (id),
  unidade_id      uuid        NOT NULL,
  grupo_id        uuid        NOT NULL,
  parcela         integer     NOT NULL CHECK (parcela >= 1),
  parcelas        integer     NOT NULL CHECK (parcelas >= parcela),
  tipo            text        NOT NULL CHECK (tipo IN ('avulsa', 'parcelada', 'mensal')),
  descricao       text        NOT NULL CHECK (length(descricao) BETWEEN 2 AND 120),
  categoria_id    uuid        NOT NULL,
  valor_centavos  bigint      NOT NULL CHECK (valor_centavos >= 1),
  vence_em        date        NOT NULL,
  pago_centavos   bigint      NOT NULL DEFAULT 0 CHECK (pago_centavos >= 0),
  situacao        text        NOT NULL CHECK (situacao IN ('aberta', 'paga', 'cancelada')),
  cancelada_motivo      text,
  cancelada_usuario_id  uuid,
  cancelada_em          timestamptz,
  versao          integer     NOT NULL DEFAULT 1,
  criada_por      uuid        NOT NULL,
  criada_em       timestamptz NOT NULL,
  atualizada_em   timestamptz NOT NULL,
  UNIQUE (organizacao_id, id),
  CHECK (pago_centavos <= valor_centavos),
  CHECK ((situacao = 'paga') = (pago_centavos = valor_centavos)),
  CHECK ((situacao = 'cancelada') = (cancelada_em IS NOT NULL)),
  CHECK (situacao <> 'cancelada' OR pago_centavos = 0),
  FOREIGN KEY (organizacao_id, unidade_id) REFERENCES unidades (organizacao_id, id),
  FOREIGN KEY (organizacao_id, categoria_id) REFERENCES categorias_despesa (organizacao_id, id)
);

CREATE INDEX contas_pagar_da_unidade ON contas_pagar (organizacao_id, unidade_id, vence_em, id);

CREATE TABLE contas_pagar_pagamentos (
  id             uuid PRIMARY KEY,
  organizacao_id uuid        NOT NULL REFERENCES organizacoes (id),
  conta_id       uuid        NOT NULL,
  valor_centavos bigint      NOT NULL CHECK (valor_centavos >= 1),
  metodo         text        NOT NULL CHECK (metodo IN ('dinheiro', 'pix', 'transferencia', 'cartao', 'boleto', 'debito-automatico', 'outro')),
  pago_em        date        NOT NULL,
  usuario_id     uuid        NOT NULL,
  criado_em      timestamptz NOT NULL,
  UNIQUE (organizacao_id, id),
  FOREIGN KEY (organizacao_id, conta_id) REFERENCES contas_pagar (organizacao_id, id)
);

CREATE INDEX contas_pagar_pagamentos_da_conta ON contas_pagar_pagamentos (organizacao_id, conta_id, criado_em);

CREATE TABLE contas_pagar_estornos (
  organizacao_id uuid        NOT NULL REFERENCES organizacoes (id),
  pagamento_id   uuid        NOT NULL,
  motivo         text        NOT NULL CHECK (length(motivo) BETWEEN 3 AND 200),
  usuario_id     uuid        NOT NULL,
  estornado_em   timestamptz NOT NULL,
  PRIMARY KEY (organizacao_id, pagamento_id),
  FOREIGN KEY (organizacao_id, pagamento_id) REFERENCES contas_pagar_pagamentos (organizacao_id, id)
);

CREATE TABLE contas_pagar_anexos (
  id             uuid PRIMARY KEY,
  organizacao_id uuid        NOT NULL REFERENCES organizacoes (id),
  conta_id       uuid        NOT NULL,
  nome           text        NOT NULL CHECK (length(nome) BETWEEN 1 AND 120),
  tipo           text        NOT NULL CHECK (tipo IN ('application/pdf', 'image/png', 'image/jpeg')),
  conteudo       bytea       NOT NULL CHECK (octet_length(conteudo) BETWEEN 1 AND 524288),
  usuario_id     uuid        NOT NULL,
  criado_em      timestamptz NOT NULL,
  FOREIGN KEY (organizacao_id, conta_id) REFERENCES contas_pagar (organizacao_id, id)
);

CREATE INDEX contas_pagar_anexos_da_conta ON contas_pagar_anexos (organizacao_id, conta_id, criado_em);

ALTER TABLE categorias_despesa ENABLE ROW LEVEL SECURITY;
ALTER TABLE categorias_despesa FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON categorias_despesa
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

ALTER TABLE contas_pagar ENABLE ROW LEVEL SECURITY;
ALTER TABLE contas_pagar FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON contas_pagar
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

ALTER TABLE contas_pagar_pagamentos ENABLE ROW LEVEL SECURITY;
ALTER TABLE contas_pagar_pagamentos FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON contas_pagar_pagamentos
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

ALTER TABLE contas_pagar_estornos ENABLE ROW LEVEL SECURITY;
ALTER TABLE contas_pagar_estornos FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON contas_pagar_estornos
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

ALTER TABLE contas_pagar_anexos ENABLE ROW LEVEL SECURITY;
ALTER TABLE contas_pagar_anexos FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON contas_pagar_anexos
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE DELETE, TRUNCATE, REFERENCES, TRIGGER ON categorias_despesa, contas_pagar FROM flow4tech_app;
REVOKE UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER ON contas_pagar_pagamentos, contas_pagar_estornos, contas_pagar_anexos FROM flow4tech_app;
REVOKE ALL ON categorias_despesa, contas_pagar, contas_pagar_pagamentos, contas_pagar_estornos, contas_pagar_anexos FROM PUBLIC;
