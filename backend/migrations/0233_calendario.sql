-- Calendario (F4-0233): events and tasks of the house, with recurrence.
--   calendario_itens        one row per event or task (or per SERIES when freq is set). data/hora_* are the WALL CLOCK of the unit (no instant: a recurrence never drifts). hora_inicio null =
--                           all day. unidade_id null = the whole organization. concluida is the completion of a task that does not repeat. Never deleted: excluido_em hides it (the audit keeps its author).
--   calendario_responsaveis the accounts responsible for an item (replaced as a whole when edited).
--   calendario_excecoes     materialized ONLY for an occurrence that was skipped, edited or completed; keyed by the ORIGINAL date the series produced. editada = the snapshot columns replace the series' values.
CREATE TABLE calendario_itens (
  id             uuid PRIMARY KEY,
  organizacao_id uuid        NOT NULL REFERENCES organizacoes (id),
  tipo           text        NOT NULL CHECK (tipo IN ('evento', 'tarefa')),
  titulo         text        NOT NULL CHECK (length(titulo) BETWEEN 1 AND 120),
  descricao      text        CHECK (length(descricao) BETWEEN 1 AND 500),
  data           date        NOT NULL,
  dia_inteiro    boolean     NOT NULL,
  hora_inicio    time,
  hora_fim       time,
  cor            text        CHECK (cor ~ '^#[0-9A-F]{6}$'),
  unidade_id     uuid,
  frequencia     text        CHECK (frequencia IN ('diaria', 'semanal', 'mensal', 'anual')),
  intervalo      integer     CHECK (intervalo BETWEEN 1 AND 30),
  termina_em     date,
  ocorrencias    integer     CHECK (ocorrencias BETWEEN 1 AND 1000),
  concluida      boolean     NOT NULL DEFAULT false,
  versao         integer     NOT NULL DEFAULT 1 CHECK (versao >= 1),
  criado_por     uuid        NOT NULL,
  criado_em      timestamptz NOT NULL,
  atualizado_em  timestamptz NOT NULL,
  excluido_em    timestamptz,
  UNIQUE (organizacao_id, id),
  CHECK ((frequencia IS NULL) = (intervalo IS NULL)),
  CHECK (frequencia IS NOT NULL OR (termina_em IS NULL AND ocorrencias IS NULL)),
  CHECK (termina_em IS NULL OR ocorrencias IS NULL),
  CHECK (dia_inteiro = (hora_inicio IS NULL)),
  CHECK (dia_inteiro OR hora_fim IS NULL OR hora_fim > hora_inicio),
  FOREIGN KEY (organizacao_id, unidade_id) REFERENCES unidades (organizacao_id, id)
);

CREATE TABLE calendario_responsaveis (
  organizacao_id uuid NOT NULL REFERENCES organizacoes (id),
  item_id        uuid NOT NULL,
  usuario_id     uuid NOT NULL,
  PRIMARY KEY (organizacao_id, item_id, usuario_id),
  FOREIGN KEY (organizacao_id, item_id) REFERENCES calendario_itens (organizacao_id, id),
  FOREIGN KEY (organizacao_id, usuario_id) REFERENCES contas (organizacao_id, id)
);

CREATE TABLE calendario_excecoes (
  organizacao_id uuid    NOT NULL REFERENCES organizacoes (id),
  item_id        uuid    NOT NULL,
  data_original  date    NOT NULL,
  pulada         boolean NOT NULL DEFAULT false,
  editada        boolean NOT NULL DEFAULT false,
  titulo         text    CHECK (length(titulo) BETWEEN 1 AND 120),
  descricao      text    CHECK (length(descricao) BETWEEN 1 AND 500),
  data           date,
  dia_inteiro    boolean,
  hora_inicio    time,
  hora_fim       time,
  concluida      boolean NOT NULL DEFAULT false,
  PRIMARY KEY (organizacao_id, item_id, data_original),
  FOREIGN KEY (organizacao_id, item_id) REFERENCES calendario_itens (organizacao_id, id),
  CHECK (NOT (pulada AND editada)),
  CHECK (NOT editada OR (titulo IS NOT NULL AND data IS NOT NULL AND dia_inteiro IS NOT NULL))
);

CREATE INDEX calendario_itens_data ON calendario_itens (organizacao_id, data) WHERE excluido_em IS NULL;

ALTER TABLE calendario_itens ENABLE ROW LEVEL SECURITY;
ALTER TABLE calendario_itens FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON calendario_itens
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

ALTER TABLE calendario_responsaveis ENABLE ROW LEVEL SECURITY;
ALTER TABLE calendario_responsaveis FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON calendario_responsaveis
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

ALTER TABLE calendario_excecoes ENABLE ROW LEVEL SECURITY;
ALTER TABLE calendario_excecoes FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON calendario_excecoes
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE DELETE, TRUNCATE, REFERENCES, TRIGGER ON calendario_itens FROM flow4tech_app;
REVOKE TRUNCATE, REFERENCES, TRIGGER ON calendario_responsaveis, calendario_excecoes FROM flow4tech_app;
REVOKE ALL ON calendario_itens, calendario_responsaveis, calendario_excecoes FROM PUBLIC;
