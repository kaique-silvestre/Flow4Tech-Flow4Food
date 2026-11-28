-- Fiado e vouchers (F4-0149, ADR-021): the balance each customer holds with the organization, and the immutable history of how it got there. Amounts are integer cents (BRL).
--   contas_fiado         the store credit of a customer: the limit (zero until set) and what the customer owes. divida_centavos is never negative (CHECK, the backstop of the rule the use case applies
--                        after locking the row). The debt may be above the limit only because the limit was lowered. Never deleted.
--   lancamentos_fiado    one row per change of the debt, written once (SELECT and INSERT only). valor_centavos is the signed change: a sale is positive, a settlement ('recebimento', its id comes from
--                        the client, so a repeat is never a second settlement) and a refund ('estorno') are negative. A settlement carries the method and, when the unit requires one, the shift that
--                        received the money; sale and refund point to their payment (and the refund to its estornos_pagamento row).
--   vouchers             a credit issued to a customer. saldo_centavos stays between zero and emitido_centavos (CHECK); the application may only change that column. validade is the last operating day
--                        it may be used (null: never expires).
--   lancamentos_voucher  one row per change of a voucher balance (issue, use, refund), written once.
-- Everything is tenant data: exact RLS, composite FKs.
CREATE TABLE contas_fiado (
  organizacao_id  uuid   NOT NULL REFERENCES organizacoes (id),
  cliente_id      uuid   NOT NULL,
  limite_centavos bigint NOT NULL CHECK (limite_centavos BETWEEN 0 AND 100000000),
  divida_centavos bigint NOT NULL CHECK (divida_centavos >= 0),
  PRIMARY KEY (organizacao_id, cliente_id),
  FOREIGN KEY (organizacao_id, cliente_id) REFERENCES clientes (organizacao_id, id)
);

CREATE TABLE lancamentos_fiado (
  id                  uuid PRIMARY KEY,
  organizacao_id      uuid        NOT NULL REFERENCES organizacoes (id),
  unidade_id          uuid        NOT NULL,
  cliente_id          uuid        NOT NULL,
  tipo                text        NOT NULL CHECK (tipo IN ('venda', 'recebimento', 'estorno')),
  valor_centavos      bigint      NOT NULL,
  divida_apos_centavos bigint     NOT NULL CHECK (divida_apos_centavos >= 0),
  comanda_id          uuid,
  pagamento_id        uuid,
  estorno_id          uuid,
  turno_id            uuid,
  metodo_id           uuid,
  metodo_nome         text        CHECK (length(metodo_nome) BETWEEN 1 AND 40),
  operador_id         uuid        NOT NULL,
  registrado_em       timestamptz NOT NULL,
  UNIQUE (organizacao_id, id),
  CHECK ((tipo = 'venda' AND valor_centavos >= 1) OR (tipo <> 'venda' AND valor_centavos <= -1)),
  CHECK ((tipo = 'recebimento') = (pagamento_id IS NULL)),
  CHECK ((tipo = 'recebimento') = (comanda_id IS NULL)),
  CHECK ((tipo = 'recebimento') = (metodo_id IS NOT NULL)),
  CHECK ((metodo_id IS NULL) = (metodo_nome IS NULL)),
  CHECK ((tipo = 'estorno') = (estorno_id IS NOT NULL)),
  CHECK (tipo = 'recebimento' OR turno_id IS NULL),
  FOREIGN KEY (organizacao_id, unidade_id) REFERENCES unidades (organizacao_id, id),
  FOREIGN KEY (organizacao_id, cliente_id) REFERENCES contas_fiado (organizacao_id, cliente_id),
  FOREIGN KEY (organizacao_id, comanda_id) REFERENCES comandas (organizacao_id, id),
  FOREIGN KEY (organizacao_id, pagamento_id) REFERENCES pagamentos (organizacao_id, id),
  FOREIGN KEY (organizacao_id, estorno_id) REFERENCES estornos_pagamento (organizacao_id, id),
  FOREIGN KEY (organizacao_id, turno_id) REFERENCES turnos_caixa (organizacao_id, id),
  FOREIGN KEY (organizacao_id, metodo_id) REFERENCES metodos_pagamento (organizacao_id, id),
  FOREIGN KEY (organizacao_id, operador_id) REFERENCES contas (organizacao_id, id)
);

CREATE INDEX lancamentos_fiado_por_cliente ON lancamentos_fiado (organizacao_id, cliente_id, registrado_em);
CREATE UNIQUE INDEX lancamentos_fiado_venda_por_pagamento ON lancamentos_fiado (organizacao_id, pagamento_id) WHERE tipo = 'venda';
CREATE INDEX lancamentos_fiado_por_turno ON lancamentos_fiado (organizacao_id, turno_id) WHERE turno_id IS NOT NULL;

CREATE TABLE vouchers (
  id               uuid PRIMARY KEY,
  organizacao_id   uuid        NOT NULL REFERENCES organizacoes (id),
  unidade_id       uuid        NOT NULL,
  cliente_id       uuid        NOT NULL,
  emitido_centavos bigint      NOT NULL CHECK (emitido_centavos BETWEEN 1 AND 100000000),
  saldo_centavos   bigint      NOT NULL CHECK (saldo_centavos >= 0),
  validade         date,
  motivo           text        NOT NULL CHECK (length(btrim(motivo)) BETWEEN 1 AND 200),
  emitido_por      uuid        NOT NULL,
  emitido_em       timestamptz NOT NULL,
  UNIQUE (organizacao_id, id),
  CHECK (saldo_centavos <= emitido_centavos),
  FOREIGN KEY (organizacao_id, unidade_id) REFERENCES unidades (organizacao_id, id),
  FOREIGN KEY (organizacao_id, cliente_id) REFERENCES clientes (organizacao_id, id),
  FOREIGN KEY (organizacao_id, emitido_por) REFERENCES contas (organizacao_id, id)
);

CREATE INDEX vouchers_por_cliente ON vouchers (organizacao_id, cliente_id, emitido_em);

CREATE TABLE lancamentos_voucher (
  id                  uuid PRIMARY KEY,
  organizacao_id      uuid        NOT NULL REFERENCES organizacoes (id),
  unidade_id          uuid        NOT NULL,
  voucher_id          uuid        NOT NULL,
  tipo                text        NOT NULL CHECK (tipo IN ('emissao', 'uso', 'estorno')),
  valor_centavos      bigint      NOT NULL,
  saldo_apos_centavos bigint      NOT NULL CHECK (saldo_apos_centavos >= 0),
  comanda_id          uuid,
  pagamento_id        uuid,
  estorno_id          uuid,
  operador_id         uuid        NOT NULL,
  registrado_em       timestamptz NOT NULL,
  UNIQUE (organizacao_id, id),
  CHECK ((tipo = 'uso' AND valor_centavos <= -1) OR (tipo <> 'uso' AND valor_centavos >= 1)),
  CHECK ((tipo = 'emissao') = (pagamento_id IS NULL)),
  CHECK ((tipo = 'emissao') = (comanda_id IS NULL)),
  CHECK ((tipo = 'estorno') = (estorno_id IS NOT NULL)),
  FOREIGN KEY (organizacao_id, unidade_id) REFERENCES unidades (organizacao_id, id),
  FOREIGN KEY (organizacao_id, voucher_id) REFERENCES vouchers (organizacao_id, id),
  FOREIGN KEY (organizacao_id, comanda_id) REFERENCES comandas (organizacao_id, id),
  FOREIGN KEY (organizacao_id, pagamento_id) REFERENCES pagamentos (organizacao_id, id),
  FOREIGN KEY (organizacao_id, estorno_id) REFERENCES estornos_pagamento (organizacao_id, id),
  FOREIGN KEY (organizacao_id, operador_id) REFERENCES contas (organizacao_id, id)
);

CREATE INDEX lancamentos_voucher_por_voucher ON lancamentos_voucher (organizacao_id, voucher_id, registrado_em);
CREATE UNIQUE INDEX lancamentos_voucher_uso_por_pagamento ON lancamentos_voucher (organizacao_id, pagamento_id) WHERE tipo = 'uso';

ALTER TABLE contas_fiado ENABLE ROW LEVEL SECURITY;
ALTER TABLE contas_fiado FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON contas_fiado
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

ALTER TABLE lancamentos_fiado ENABLE ROW LEVEL SECURITY;
ALTER TABLE lancamentos_fiado FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON lancamentos_fiado
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

ALTER TABLE vouchers ENABLE ROW LEVEL SECURITY;
ALTER TABLE vouchers FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON vouchers
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

ALTER TABLE lancamentos_voucher ENABLE ROW LEVEL SECURITY;
ALTER TABLE lancamentos_voucher FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON lancamentos_voucher
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE DELETE, TRUNCATE, REFERENCES, TRIGGER ON contas_fiado FROM flow4tech_app;
REVOKE UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER ON lancamentos_fiado FROM flow4tech_app;
REVOKE UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER ON vouchers FROM flow4tech_app;
GRANT UPDATE (saldo_centavos) ON vouchers TO flow4tech_app;
REVOKE UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER ON lancamentos_voucher FROM flow4tech_app;
REVOKE ALL ON contas_fiado, lancamentos_fiado, vouchers, lancamentos_voucher FROM PUBLIC;
