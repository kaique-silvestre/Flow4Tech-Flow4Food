-- Importacao de clientes, comissoes em aberto e saldos pendentes (F4-0235).
--   importacoes_cadastros     one row per APPLIED import (all three kinds), keyed by (organizacao_id, id) where id comes from the client: the same id with the same file answers the first result.
--                             conteudo_sha256 fingerprints the file; the counts and the ids needed to undo it (desfazer: created ids and the field/value names changed, never a name, contact or file) are all that is kept.
--                             Undoing sets desfeita_em/desfeita_por once; nothing else is ever updated or deleted.
--   comissoes_lancamentos     gains the kind 'legado' (an open commission brought from the old system: no comanda, comanda_id is the empty id, comanda_numero 1, percentage and base zero) and the natural key
--                             origem_chave (normalized origin text), unique per waiter while the entry stands.
--   contas_pagar_importadas   which bills an import created, with their natural key (supplier + document + due date, normalized).
-- Tenant data: exact RLS and composite FKs.
CREATE TABLE importacoes_cadastros (
  id              uuid        NOT NULL,
  organizacao_id  uuid        NOT NULL REFERENCES organizacoes (id),
  tipo            text        NOT NULL CHECK (tipo IN ('clientes', 'comissoes', 'contas-a-pagar')),
  conteudo_sha256 text        NOT NULL CHECK (length(conteudo_sha256) = 64),
  criados         integer     NOT NULL CHECK (criados >= 0),
  atualizados     integer     NOT NULL CHECK (atualizados >= 0),
  sem_mudanca     integer     NOT NULL CHECK (sem_mudanca >= 0),
  total_centavos  bigint      NOT NULL CHECK (total_centavos >= 0),
  desfazer        jsonb       NOT NULL,
  criado_por      uuid        NOT NULL,
  criado_em       timestamptz NOT NULL,
  desfeita_em     timestamptz,
  desfeita_por    uuid,
  PRIMARY KEY (organizacao_id, id),
  CHECK ((desfeita_em IS NULL) = (desfeita_por IS NULL)),
  FOREIGN KEY (organizacao_id, criado_por) REFERENCES contas (organizacao_id, id)
);

CREATE INDEX importacoes_cadastros_recentes ON importacoes_cadastros (organizacao_id, tipo, criado_em DESC);

ALTER TABLE importacoes_cadastros ENABLE ROW LEVEL SECURITY;
ALTER TABLE importacoes_cadastros FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON importacoes_cadastros
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER ON importacoes_cadastros FROM flow4tech_app;
GRANT UPDATE (desfeita_em, desfeita_por) ON importacoes_cadastros TO flow4tech_app;
REVOKE ALL ON importacoes_cadastros FROM PUBLIC;

-- Commission entries brought from the old system.
DO $$
DECLARE r record;
BEGIN
  FOR r IN SELECT conname FROM pg_constraint WHERE conrelid = 'comissoes_lancamentos'::regclass AND contype = 'c' AND pg_get_constraintdef(oid) LIKE '%estorno%'
  LOOP
    EXECUTE format('ALTER TABLE comissoes_lancamentos DROP CONSTRAINT %I', r.conname);
  END LOOP;
END $$;

ALTER TABLE comissoes_lancamentos ADD COLUMN origem_chave text CHECK (origem_chave IS NULL OR length(origem_chave) BETWEEN 1 AND 120);
ALTER TABLE comissoes_lancamentos ADD CONSTRAINT comissoes_lancamentos_tipo_check CHECK (tipo IN ('venda', 'estorno', 'legado'));
ALTER TABLE comissoes_lancamentos ADD CONSTRAINT comissoes_lancamentos_valor_check CHECK (
  (tipo IN ('venda', 'legado') AND valor_centavos >= 0 AND valor_original_centavos >= 0) OR (tipo = 'estorno' AND valor_centavos < 0));
ALTER TABLE comissoes_lancamentos ADD CONSTRAINT comissoes_lancamentos_legado_check CHECK ((tipo = 'legado') = (origem_chave IS NOT NULL));

CREATE UNIQUE INDEX comissoes_lancamentos_legado ON comissoes_lancamentos (organizacao_id, garcom_id, origem_chave) WHERE tipo = 'legado' AND situacao <> 'excluida';

-- Bills created by an import.
CREATE TABLE contas_pagar_importadas (
  organizacao_id uuid NOT NULL REFERENCES organizacoes (id),
  conta_id       uuid NOT NULL,
  chave          text NOT NULL CHECK (length(chave) BETWEEN 1 AND 400),
  PRIMARY KEY (organizacao_id, conta_id),
  FOREIGN KEY (organizacao_id, conta_id) REFERENCES contas_pagar (organizacao_id, id)
);

CREATE INDEX contas_pagar_importadas_chave ON contas_pagar_importadas (organizacao_id, chave);

ALTER TABLE contas_pagar_importadas ENABLE ROW LEVEL SECURITY;
ALTER TABLE contas_pagar_importadas FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON contas_pagar_importadas
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER ON contas_pagar_importadas FROM flow4tech_app;
REVOKE ALL ON contas_pagar_importadas FROM PUBLIC;
