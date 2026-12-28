-- Assistente de IA (F4-0373): the conversations of each person with the assistant (ADR-043).
--   assistente_conversas  one row per conversation, of ONE person in ONE unit. The application only ever reads it for that person in that unit: not even the owner opens another person's.
--   assistente_trocas     one row per question with its answer. "andamento" is an answer being written; a process that died leaves it there and whoever reads it later treats it as "interrompida".
--                         telas: the addresses of the screens offered, checked again against the registry and the permissions on every read. falha: the code of what went wrong, never the provider's text.
-- Text of conversations is never copied anywhere: not to the audit trail, not to the technical log, not to the cold copy. Deleting is for real.
CREATE TABLE assistente_conversas (
  id              uuid        PRIMARY KEY,
  organizacao_id  uuid        NOT NULL REFERENCES organizacoes (id),
  unidade_id      uuid        NOT NULL,
  conta_id        uuid        NOT NULL,
  titulo          text        NOT NULL CHECK (length(titulo) BETWEEN 1 AND 80),
  criada_em       timestamptz NOT NULL,
  usada_em        timestamptz NOT NULL,
  UNIQUE (organizacao_id, id),
  FOREIGN KEY (organizacao_id, unidade_id) REFERENCES unidades (organizacao_id, id)
);
CREATE INDEX assistente_conversas_da_pessoa ON assistente_conversas (organizacao_id, unidade_id, conta_id, usada_em DESC);
CREATE INDEX assistente_conversas_vencidas ON assistente_conversas (organizacao_id, unidade_id, usada_em);

CREATE TABLE assistente_trocas (
  id              uuid        PRIMARY KEY,
  organizacao_id  uuid        NOT NULL REFERENCES organizacoes (id),
  conversa_id     uuid        NOT NULL,
  pergunta        text        NOT NULL CHECK (length(pergunta) BETWEEN 1 AND 2000),
  resposta        text        NOT NULL DEFAULT '' CHECK (length(resposta) <= 60000),
  telas           text[]      NOT NULL DEFAULT '{}',
  estado          text        NOT NULL CHECK (estado IN ('andamento', 'completa', 'interrompida', 'falhou')),
  falha           text        CHECK (length(falha) BETWEEN 1 AND 40),
  criada_em       timestamptz NOT NULL,
  CHECK ((estado = 'falhou') = (falha IS NOT NULL)),
  FOREIGN KEY (organizacao_id, conversa_id) REFERENCES assistente_conversas (organizacao_id, id) ON DELETE CASCADE
);
CREATE INDEX assistente_trocas_da_conversa ON assistente_trocas (organizacao_id, conversa_id, id);

ALTER TABLE assistente_conversas ENABLE ROW LEVEL SECURITY;
ALTER TABLE assistente_conversas FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON assistente_conversas
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

ALTER TABLE assistente_trocas ENABLE ROW LEVEL SECURITY;
ALTER TABLE assistente_trocas FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON assistente_trocas
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE TRUNCATE, REFERENCES, TRIGGER ON assistente_conversas, assistente_trocas FROM flow4tech_app;
REVOKE ALL ON assistente_conversas, assistente_trocas FROM PUBLIC;

-- Which units have conversations, so the round that deletes the expired ones visits each under its own context (same form as 0085 and 0260): ids only, no privilege for the application, written by a trigger and read
-- by a SECURITY DEFINER function that refuses to run inside a context.
CREATE TABLE assistente_unidades (
  organizacao_id uuid NOT NULL REFERENCES organizacoes (id),
  unidade_id     uuid NOT NULL,
  PRIMARY KEY (organizacao_id, unidade_id)
);
REVOKE ALL ON assistente_unidades FROM PUBLIC;
REVOKE ALL ON assistente_unidades FROM flow4tech_app;

CREATE FUNCTION assistente_registrar_unidade()
RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp
AS $$
BEGIN
  IF NEW.organizacao_id IS DISTINCT FROM public.app_organizacao_id() THEN
    RAISE EXCEPTION 'conversa fora do contexto da organizacao' USING ERRCODE = '42501';
  END IF;
  INSERT INTO public.assistente_unidades (organizacao_id, unidade_id) VALUES (NEW.organizacao_id, NEW.unidade_id) ON CONFLICT DO NOTHING;
  RETURN NULL;
END
$$;

CREATE TRIGGER assistente_conversas_registrar_unidade
  AFTER INSERT ON assistente_conversas
  FOR EACH ROW EXECUTE FUNCTION assistente_registrar_unidade();

CREATE FUNCTION assistente_unidades_com_conversas()
RETURNS TABLE (o_organizacao_id uuid, o_unidade_id uuid)
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp
AS $$
BEGIN
  IF public.app_organizacao_id() IS NOT NULL THEN
    RAISE EXCEPTION 'a descoberta de unidades nao roda dentro de um contexto de organizacao' USING ERRCODE = '42501';
  END IF;
  RETURN QUERY SELECT r.organizacao_id, r.unidade_id FROM public.assistente_unidades r ORDER BY r.organizacao_id, r.unidade_id;
END
$$;

REVOKE ALL ON FUNCTION assistente_registrar_unidade() FROM PUBLIC;
REVOKE ALL ON FUNCTION assistente_unidades_com_conversas() FROM PUBLIC;
GRANT EXECUTE ON FUNCTION assistente_unidades_com_conversas() TO flow4tech_app;
