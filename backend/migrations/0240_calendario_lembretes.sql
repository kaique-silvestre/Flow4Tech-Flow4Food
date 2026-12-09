-- Calendario layers and reminders (F4-0234).
--   calendario_itens.lembrete_minutos  how long before the start the reminder is due (null = no reminder). An all-day item starts at 00:00.
--   calendario_lembretes               one row per (occurrence, person) once the reminder was delivered: the PRIMARY KEY is what makes it arrive once, even with two devices asking at the same time.
ALTER TABLE calendario_itens
  ADD COLUMN lembrete_minutos integer CHECK (lembrete_minutos BETWEEN 0 AND 10080);

CREATE TABLE calendario_lembretes (
  organizacao_id uuid        NOT NULL REFERENCES organizacoes (id),
  item_id        uuid        NOT NULL,
  data_original  date        NOT NULL,
  usuario_id     uuid        NOT NULL,
  entregue_em    timestamptz NOT NULL,
  PRIMARY KEY (organizacao_id, item_id, data_original, usuario_id),
  FOREIGN KEY (organizacao_id, item_id) REFERENCES calendario_itens (organizacao_id, id),
  FOREIGN KEY (organizacao_id, usuario_id) REFERENCES contas (organizacao_id, id)
);

ALTER TABLE calendario_lembretes ENABLE ROW LEVEL SECURITY;
ALTER TABLE calendario_lembretes FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON calendario_lembretes
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER ON calendario_lembretes FROM flow4tech_app;
REVOKE ALL ON calendario_lembretes FROM PUBLIC;
