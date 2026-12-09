-- Equipe (F4-0225): the people who work in the house, with or without an account, linked to units.
--   colaboradores          nome_busca makes the name unique ignoring case and accents. usuario_id (an account of the organization) is unique: one person per account; the comanda's waiter
--                          (comandas.garcom_id, an account) resolves to the collaborator through it. comissao_excecao_percentual is the waiter exception of the commission rule (null = follows
--                          the layered rule comissao.*). Never deleted: deactivated, so the history keeps its author.
--   colaborador_unidades   the units a collaborator works in (replaced as a whole when edited).
CREATE TABLE colaboradores (
  id                         uuid PRIMARY KEY,
  organizacao_id             uuid        NOT NULL REFERENCES organizacoes (id),
  nome                       text        NOT NULL CHECK (length(nome) BETWEEN 2 AND 80),
  nome_busca                 text        NOT NULL GENERATED ALWAYS AS (normaliza_busca(nome)) STORED,
  funcao                     text        NOT NULL CHECK (funcao IN ('garcom', 'caixa', 'cozinha', 'gerente', 'outro')),
  telefone                   text        CHECK (length(telefone) BETWEEN 1 AND 30),
  usuario_id                 uuid,
  comissao_excecao_percentual numeric(5, 2) CHECK (comissao_excecao_percentual BETWEEN 0 AND 100),
  ativo                      boolean     NOT NULL DEFAULT true,
  versao                     integer     NOT NULL DEFAULT 1 CHECK (versao >= 1),
  criado_em                  timestamptz NOT NULL,
  atualizado_em              timestamptz NOT NULL,
  UNIQUE (organizacao_id, id),
  UNIQUE (organizacao_id, nome_busca),
  UNIQUE (organizacao_id, usuario_id),
  FOREIGN KEY (organizacao_id, usuario_id) REFERENCES contas (organizacao_id, id)
);

CREATE TABLE colaborador_unidades (
  organizacao_id  uuid NOT NULL REFERENCES organizacoes (id),
  colaborador_id  uuid NOT NULL,
  unidade_id      uuid NOT NULL,
  PRIMARY KEY (organizacao_id, colaborador_id, unidade_id),
  FOREIGN KEY (organizacao_id, colaborador_id) REFERENCES colaboradores (organizacao_id, id),
  FOREIGN KEY (organizacao_id, unidade_id) REFERENCES unidades (organizacao_id, id)
);

ALTER TABLE colaboradores ENABLE ROW LEVEL SECURITY;
ALTER TABLE colaboradores FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON colaboradores
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

ALTER TABLE colaborador_unidades ENABLE ROW LEVEL SECURITY;
ALTER TABLE colaborador_unidades FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON colaborador_unidades
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE DELETE, TRUNCATE, REFERENCES, TRIGGER ON colaboradores FROM flow4tech_app;
REVOKE TRUNCATE, REFERENCES, TRIGGER ON colaborador_unidades FROM flow4tech_app;
REVOKE ALL ON colaboradores, colaborador_unidades FROM PUBLIC;
