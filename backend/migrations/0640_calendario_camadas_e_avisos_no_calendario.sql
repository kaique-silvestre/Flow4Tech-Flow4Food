-- Calendario (F4-0311): layers the organization turns on or off, and which kinds of notice show on the calendar.
--   avisos.data_marcador      the day a notice is about (a due date, a delivery, a reminder). A notice WITH a date can become a marker of the calendar; one without never shows there.
--   calendario_chaves         one row per switch of the organization: grupo 'camada' (chave = the layer) or 'aviso' (chave = the kind of notice), mostrar true or false. No row = the default
--                             (layers on, notices off: a kind appears on the calendar only after somebody marked it).
ALTER TABLE avisos ADD COLUMN data_marcador date;

CREATE INDEX avisos_marcadores ON avisos (organizacao_id, usuario_id, data_marcador) WHERE data_marcador IS NOT NULL;

CREATE TABLE calendario_chaves (
  organizacao_id uuid        NOT NULL REFERENCES organizacoes (id),
  grupo          text        NOT NULL CHECK (grupo IN ('camada', 'aviso')),
  chave          text        NOT NULL CHECK (length(chave) BETWEEN 3 AND 80),
  mostrar        boolean     NOT NULL,
  atualizado_por uuid        NOT NULL,
  atualizado_em  timestamptz NOT NULL,
  PRIMARY KEY (organizacao_id, grupo, chave)
);

ALTER TABLE calendario_chaves ENABLE ROW LEVEL SECURITY;
ALTER TABLE calendario_chaves FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON calendario_chaves
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE DELETE, TRUNCATE, REFERENCES, TRIGGER ON calendario_chaves FROM flow4tech_app;
REVOKE ALL ON calendario_chaves FROM PUBLIC;
