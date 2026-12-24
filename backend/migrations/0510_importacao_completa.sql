-- Importacao completa (F4-0313): entidades novas, mapeamento salvo e execucao em segundo plano.
--   importacoes_cadastros      aceita os tipos novos: fornecedores, mesas, metodos-de-pagamento, saldos-iniciais.
--   importacao_mapeamentos     o mapeamento livre de colunas (coluna do arquivo -> coluna do modelo) por organizacao e tipo; um registro por tipo, sobrescrito a cada salvamento (a auditoria guarda o historico).
--   importacao_execucoes       a execucao em segundo plano de uma importacao grande (id = o id da importacao): o arquivo fica aqui ate acabar (depois e apagado), o estado e o progresso
--                              sobrevivem a tela fechada, e o relatorio de erros (linha, coluna, mensagem, nunca o conteudo da celula) fica para baixar.
-- Tenant data: RLS exata e FKs compostas.
ALTER TABLE importacoes_cadastros DROP CONSTRAINT importacoes_cadastros_tipo_check;
ALTER TABLE importacoes_cadastros ADD CONSTRAINT importacoes_cadastros_tipo_check CHECK (tipo IN ('clientes', 'comissoes', 'contas-a-pagar', 'fichas-tecnicas', 'historico-legado', 'fornecedores', 'mesas', 'metodos-de-pagamento', 'saldos-iniciais'));

CREATE TABLE importacao_mapeamentos (
  organizacao_id uuid        NOT NULL REFERENCES organizacoes (id),
  tipo           text        NOT NULL CHECK (tipo IN ('fornecedores', 'mesas', 'metodos-de-pagamento', 'saldos-iniciais')),
  colunas        jsonb       NOT NULL,
  atualizado_por uuid        NOT NULL,
  atualizado_em  timestamptz NOT NULL,
  PRIMARY KEY (organizacao_id, tipo),
  FOREIGN KEY (organizacao_id, atualizado_por) REFERENCES contas (organizacao_id, id)
);

CREATE TABLE importacao_execucoes (
  organizacao_id  uuid        NOT NULL REFERENCES organizacoes (id),
  id              uuid        NOT NULL,
  tipo            text        NOT NULL CHECK (tipo IN ('fornecedores', 'mesas', 'metodos-de-pagamento', 'saldos-iniciais')),
  unidade_id      uuid        NOT NULL,
  usuario_id      uuid        NOT NULL,
  sessao_id       uuid        NOT NULL,
  formato         text        NOT NULL CHECK (formato IN ('csv', 'xlsx')),
  conteudo        bytea,
  conteudo_sha256 text        NOT NULL CHECK (length(conteudo_sha256) = 64),
  modo            text        NOT NULL CHECK (modo IN ('criar', 'criar-e-atualizar', 'so-atualizar')),
  mapeamento      jsonb,
  total_linhas    integer     NOT NULL CHECK (total_linhas >= 0),
  estado          text        NOT NULL CHECK (estado IN ('pendente', 'executando', 'concluida', 'falhou')),
  progresso       integer     NOT NULL DEFAULT 0 CHECK (progresso BETWEEN 0 AND 100),
  resumo          jsonb,
  erros           jsonb,
  criado_em       timestamptz NOT NULL,
  concluido_em    timestamptz,
  PRIMARY KEY (organizacao_id, id),
  FOREIGN KEY (organizacao_id, unidade_id) REFERENCES unidades (organizacao_id, id),
  FOREIGN KEY (organizacao_id, usuario_id) REFERENCES contas (organizacao_id, id)
);

ALTER TABLE importacao_mapeamentos ENABLE ROW LEVEL SECURITY;
ALTER TABLE importacao_mapeamentos FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON importacao_mapeamentos
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

ALTER TABLE importacao_execucoes ENABLE ROW LEVEL SECURITY;
ALTER TABLE importacao_execucoes FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON importacao_execucoes
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE DELETE, TRUNCATE, REFERENCES, TRIGGER ON importacao_mapeamentos, importacao_execucoes FROM flow4tech_app;
REVOKE UPDATE ON importacao_execucoes FROM flow4tech_app;
GRANT UPDATE (estado, progresso, resumo, erros, conteudo, concluido_em) ON importacao_execucoes TO flow4tech_app;
REVOKE ALL ON importacao_mapeamentos, importacao_execucoes FROM PUBLIC;
