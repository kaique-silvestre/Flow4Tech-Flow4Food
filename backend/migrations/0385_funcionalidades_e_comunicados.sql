-- F4-0283 e F4-0284: funcionalidades ligadas por organizacao e unidade, e comunicados com segmentacao.
-- Tabelas da plataforma (sem RLS, como as de 0350): a aplicacao nao tem privilegio; so o papel da plataforma. A leitura de comunicado por usuario e dado da organizacao (RLS).

-- 1) Regras de funcionalidade. Sem linha = padrao (ligada). Nivel: organizacao_id NULL = todas; so organizacao_id = a organizacao; com unidade_id = excecao da unidade (vence a da organizacao).
CREATE TABLE plataforma_funcionalidades (
  id               uuid        PRIMARY KEY,
  funcionalidade   text        NOT NULL CHECK (length(funcionalidade) BETWEEN 1 AND 60),
  organizacao_id   uuid,
  unidade_id       uuid,
  ligada           boolean     NOT NULL,
  motivo           text        NOT NULL CHECK (length(motivo) BETWEEN 5 AND 500),
  administrador_id uuid        NOT NULL REFERENCES plataforma_administradores (id),
  alterada_em      timestamptz NOT NULL,
  CHECK (unidade_id IS NULL OR organizacao_id IS NOT NULL)
);
CREATE UNIQUE INDEX plataforma_funcionalidades_nivel
  ON plataforma_funcionalidades (funcionalidade, COALESCE(organizacao_id, '00000000-0000-0000-0000-000000000000'::uuid), COALESCE(unidade_id, '00000000-0000-0000-0000-000000000000'::uuid));
REVOKE ALL ON plataforma_funcionalidades FROM PUBLIC;
REVOKE ALL ON plataforma_funcionalidades FROM flow4tech_app;
GRANT SELECT, INSERT, UPDATE, DELETE ON plataforma_funcionalidades TO flow4tech_plataforma;

-- 2) Comunicados: imutaveis depois de publicados (so SELECT e INSERT); expiram sozinhos.
CREATE TABLE plataforma_comunicados (
  id               uuid        PRIMARY KEY,
  titulo           text        NOT NULL CHECK (length(titulo) BETWEEN 3 AND 120),
  corpo            text        NOT NULL CHECK (length(corpo) BETWEEN 1 AND 2000),
  tipo             text        NOT NULL CHECK (tipo IN ('novidade', 'aviso', 'manutencao')),
  para_todas       boolean     NOT NULL,
  publicado_em     timestamptz NOT NULL,
  expira_em        timestamptz NOT NULL,
  administrador_id uuid        NOT NULL REFERENCES plataforma_administradores (id),
  CHECK (expira_em > publicado_em)
);
CREATE TABLE plataforma_comunicado_alvos (
  comunicado_id  uuid NOT NULL REFERENCES plataforma_comunicados (id),
  organizacao_id uuid NOT NULL,
  PRIMARY KEY (comunicado_id, organizacao_id)
);
REVOKE ALL ON plataforma_comunicados, plataforma_comunicado_alvos FROM PUBLIC;
REVOKE ALL ON plataforma_comunicados, plataforma_comunicado_alvos FROM flow4tech_app;
GRANT SELECT, INSERT ON plataforma_comunicados, plataforma_comunicado_alvos TO flow4tech_plataforma;

-- 3) Quem leu: dado da organizacao, RLS forcada. O comunicado mora na plataforma (sem FK de proposito: a organizacao nao enxerga aquela tabela).
CREATE TABLE comunicados_lidos (
  organizacao_id uuid        NOT NULL REFERENCES organizacoes (id),
  usuario_id     uuid        NOT NULL,
  comunicado_id  uuid        NOT NULL,
  lido_em        timestamptz NOT NULL,
  PRIMARY KEY (organizacao_id, usuario_id, comunicado_id)
);
ALTER TABLE comunicados_lidos ENABLE ROW LEVEL SECURITY;
ALTER TABLE comunicados_lidos FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON comunicados_lidos
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));
REVOKE TRUNCATE, REFERENCES, TRIGGER ON comunicados_lidos FROM flow4tech_app;
REVOKE UPDATE, DELETE ON comunicados_lidos FROM flow4tech_app;
REVOKE ALL ON comunicados_lidos FROM PUBLIC;

-- 4) A Control Tower le a leitura de varias organizacoes: a funcao visita cada uma sob o PROPRIO contexto (a RLS nao e desligada) e devolve o contexto como encontrou.
CREATE FUNCTION plataforma_leituras_do_comunicado(p_comunicado uuid, p_organizacoes uuid[])
RETURNS TABLE (r_organizacao uuid, r_usuario uuid, r_nome text, r_lido_em timestamptz)
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
  oid uuid;
  anterior text := coalesce(current_setting('app.organizacao_id', true), '');
BEGIN
  FOREACH oid IN ARRAY p_organizacoes LOOP
    PERFORM set_config('app.organizacao_id', oid::text, true);
    RETURN QUERY
      SELECT l.organizacao_id, l.usuario_id, c.nome, l.lido_em
        FROM public.comunicados_lidos l JOIN public.contas c ON c.id = l.usuario_id AND c.organizacao_id = l.organizacao_id
       WHERE l.organizacao_id = oid AND l.comunicado_id = p_comunicado
       ORDER BY l.lido_em, l.usuario_id;
  END LOOP;
  PERFORM set_config('app.organizacao_id', anterior, true);
END
$$;
REVOKE ALL ON FUNCTION plataforma_leituras_do_comunicado(uuid, uuid[]) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION plataforma_leituras_do_comunicado(uuid, uuid[]) TO flow4tech_plataforma;
