-- Equipe (F4-0226): the commission of each closed comanda.
--   comissoes_lancamentos  one 'venda' entry per closed comanda (unique by comanda), created by the consumer of comanda.fechada with the rule that was applied (percentual, base, the two options)
--                          written on the row, so changing the rule later never rewrites it. valor_original_centavos is what the rule gave; valor_centavos what is owed now (a refund, a manager's
--                          adjustment); revertido_centavos what refunds took off. A refund after the entry was sent to the bills to pay adds a negative 'estorno' entry instead (the paid one is never
--                          touched). evento_id is the outbox event that originated the row: a redelivery adds nothing. Never deleted: 'excluida' and 'revertida' keep the history.
--   garcom_id              the account of the comanda's waiter (comandas.garcom_id); colaborador_id the collaborator linked to it, when there is one.
--   conta_pagar_id         the bill of Financeiro the open entries were sent to (no foreign key across modules).
CREATE TABLE comissoes_lancamentos (
  id                      uuid PRIMARY KEY,
  organizacao_id          uuid        NOT NULL REFERENCES organizacoes (id),
  unidade_id              uuid        NOT NULL,
  comanda_id              uuid        NOT NULL,
  comanda_numero          integer     NOT NULL CHECK (comanda_numero >= 1),
  garcom_id               uuid        NOT NULL,
  colaborador_id          uuid,
  tipo                    text        NOT NULL CHECK (tipo IN ('venda', 'estorno')),
  total_centavos          bigint      NOT NULL CHECK (total_centavos >= 0),
  base_centavos           bigint      NOT NULL CHECK (base_centavos >= 0),
  percentual              numeric(5, 2) NOT NULL CHECK (percentual BETWEEN 0 AND 100),
  inclui_taxa_servico     boolean     NOT NULL,
  abate_descontos         boolean     NOT NULL,
  valor_original_centavos bigint      NOT NULL,
  valor_centavos          bigint      NOT NULL,
  revertido_centavos      bigint      NOT NULL DEFAULT 0 CHECK (revertido_centavos >= 0),
  situacao                text        NOT NULL CHECK (situacao IN ('aberta', 'paga', 'revertida', 'excluida')),
  motivo                  text        CHECK (length(motivo) BETWEEN 3 AND 200),
  evento_id               uuid        NOT NULL,
  conta_pagar_id          uuid,
  fechada_em              timestamptz NOT NULL,
  paga_em                 timestamptz,
  versao                  integer     NOT NULL DEFAULT 1 CHECK (versao >= 1),
  criado_em               timestamptz NOT NULL,
  atualizado_em           timestamptz NOT NULL,
  CHECK ((tipo = 'venda' AND valor_centavos >= 0 AND valor_original_centavos >= 0) OR (tipo = 'estorno' AND valor_centavos < 0)),
  CHECK ((situacao = 'paga') = (conta_pagar_id IS NOT NULL)),
  UNIQUE (organizacao_id, id),
  UNIQUE (organizacao_id, evento_id),
  FOREIGN KEY (organizacao_id, unidade_id) REFERENCES unidades (organizacao_id, id),
  FOREIGN KEY (organizacao_id, garcom_id) REFERENCES contas (organizacao_id, id),
  FOREIGN KEY (organizacao_id, colaborador_id) REFERENCES colaboradores (organizacao_id, id)
);

CREATE UNIQUE INDEX comissoes_lancamentos_venda ON comissoes_lancamentos (organizacao_id, comanda_id) WHERE tipo = 'venda';
CREATE INDEX comissoes_lancamentos_garcom ON comissoes_lancamentos (organizacao_id, garcom_id, fechada_em DESC);
CREATE INDEX comissoes_lancamentos_abertas ON comissoes_lancamentos (organizacao_id, unidade_id, garcom_id) WHERE situacao = 'aberta';

ALTER TABLE comissoes_lancamentos ENABLE ROW LEVEL SECURITY;
ALTER TABLE comissoes_lancamentos FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON comissoes_lancamentos
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE DELETE, TRUNCATE, REFERENCES, TRIGGER ON comissoes_lancamentos FROM flow4tech_app;
REVOKE ALL ON comissoes_lancamentos FROM PUBLIC;
