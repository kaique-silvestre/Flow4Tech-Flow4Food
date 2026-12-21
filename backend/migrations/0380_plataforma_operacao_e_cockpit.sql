-- F4-0281 e F4-0282: Control Tower, operacao e cockpit.
--
-- 1) Chave global "impersonacao desligada" (F4-0281): so um dado. Quem le e a impersonacao (F4-0288). Historico de mudancas, append-only por PRIVILEGIO (o papel so tem SELECT e INSERT);
--    o valor vigente e a ultima linha de cada chave. Sem organizacao_id e sem RLS, como as outras tabelas plataforma_*.
CREATE TABLE plataforma_chaves_globais (
  sequencia        bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  chave            text        NOT NULL CHECK (chave IN ('impersonacao-desligada')),
  valor            boolean     NOT NULL,
  motivo           text        NOT NULL CHECK (length(motivo) BETWEEN 5 AND 500),
  administrador_id uuid        NOT NULL REFERENCES plataforma_administradores (id),
  criada_em        timestamptz NOT NULL
);
CREATE INDEX plataforma_chaves_globais_ultima ON plataforma_chaves_globais (chave, sequencia DESC);
REVOKE ALL ON plataforma_chaves_globais FROM PUBLIC;
REVOKE ALL ON plataforma_chaves_globais FROM flow4tech_app;
GRANT SELECT, INSERT ON plataforma_chaves_globais TO flow4tech_plataforma;

-- 2) Leituras AGREGADAS entre organizacoes, para a Operacao e o cockpit. O papel da plataforma continua sem nenhum privilegio nas tabelas das organizacoes: cada funcao visita cada organizacao
--    registrada (operacao_organizacoes) sob o PROPRIO contexto (set_config local; a RLS nunca e desligada), devolve CONTAGENS e datas (nunca uma linha do cliente, nem texto de erro, nem payload)
--    e devolve o contexto como encontrou. Cada uma tambem filtra por organizacao_id, porque o dono do banco de teste e superusuario e ignora a RLS.

-- 2a) Fila do outbox por organizacao (so as que tem pendencia ou falha).
CREATE FUNCTION plataforma_filas_do_outbox()
RETURNS TABLE (r_organizacao_id uuid, r_pendentes integer, r_falhas integer, r_mais_antiga_em timestamptz)
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
  reg record;
  anterior text := coalesce(current_setting('app.organizacao_id', true), '');
BEGIN
  FOR reg IN SELECT g.organizacao_id AS oid FROM public.operacao_organizacoes g ORDER BY g.criada_em, g.organizacao_id LOOP
    PERFORM set_config('app.organizacao_id', reg.oid::text, true);
    RETURN QUERY
      SELECT reg.oid,
             (count(*) FILTER (WHERE e.processado_em IS NULL AND e.falhou_em IS NULL))::integer,
             (count(*) FILTER (WHERE e.falhou_em IS NOT NULL))::integer,
             min(e.ocorrido_em) FILTER (WHERE e.processado_em IS NULL AND e.falhou_em IS NULL)
        FROM public.outbox_eventos e WHERE e.organizacao_id = reg.oid
      HAVING count(*) FILTER (WHERE e.processado_em IS NULL AND e.falhou_em IS NULL) > 0 OR count(*) FILTER (WHERE e.falhou_em IS NOT NULL) > 0;
  END LOOP;
  PERFORM set_config('app.organizacao_id', anterior, true);
END
$$;

-- 2b) Situacao da verificacao da cadeia de auditoria por organizacao (a ancora e a violacao que o verificador gravou; sem hash).
CREATE FUNCTION plataforma_verificacao_da_auditoria()
RETURNS TABLE (r_organizacao_id uuid, r_verificado_em timestamptz, r_violacao_sequencia bigint, r_violacao_tipo text)
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
  reg record;
  anterior text := coalesce(current_setting('app.organizacao_id', true), '');
BEGIN
  FOR reg IN SELECT g.organizacao_id AS oid FROM public.operacao_organizacoes g ORDER BY g.criada_em, g.organizacao_id LOOP
    PERFORM set_config('app.organizacao_id', reg.oid::text, true);
    RETURN QUERY
      SELECT v.organizacao_id, v.verificado_em, v.violacao_sequencia, v.violacao_tipo
        FROM public.auditoria_verificacao v WHERE v.organizacao_id = reg.oid;
  END LOOP;
  PERFORM set_config('app.organizacao_id', anterior, true);
END
$$;

-- 2c) Uso por organizacao: contagens de unidades, usuarios ativos, ultimo acesso e comandas (hoje e no periodo) no fuso informado. Comando cancelado nao conta.
CREATE FUNCTION plataforma_uso_das_organizacoes(p_agora timestamptz, p_fuso text, p_dias integer)
RETURNS TABLE (
  r_organizacao_id uuid, r_nome text, r_suspensa_em timestamptz, r_encerrada_em timestamptz, r_criada_em timestamptz,
  r_unidades integer, r_usuarios integer, r_ultimo_acesso timestamptz, r_comandas_hoje integer, r_comandas_periodo integer)
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
  reg record;
  anterior text := coalesce(current_setting('app.organizacao_id', true), '');
  inicio_hoje timestamptz := (((p_agora AT TIME ZONE p_fuso)::date)::timestamp) AT TIME ZONE p_fuso;
  inicio_periodo timestamptz := ((((p_agora AT TIME ZONE p_fuso)::date - (p_dias - 1))::timestamp)) AT TIME ZONE p_fuso;
BEGIN
  IF p_dias IS NULL OR p_dias < 1 OR p_dias > 60 THEN
    RAISE EXCEPTION 'periodo invalido' USING ERRCODE = '22023';
  END IF;
  FOR reg IN SELECT g.organizacao_id AS oid, g.criada_em AS criada FROM public.operacao_organizacoes g ORDER BY g.criada_em, g.organizacao_id LOOP
    PERFORM set_config('app.organizacao_id', reg.oid::text, true);
    RETURN QUERY
      SELECT o.id, o.nome, o.suspensa_em, o.encerrada_em, reg.criada,
             (SELECT count(*)::integer FROM public.unidades u WHERE u.organizacao_id = reg.oid),
             (SELECT count(*)::integer FROM public.contas c WHERE c.organizacao_id = reg.oid AND c.ativa),
             (SELECT max(s.ultima_atividade_em) FROM public.sessoes s WHERE s.organizacao_id = reg.oid),
             (SELECT count(*)::integer FROM public.comandas m WHERE m.organizacao_id = reg.oid AND m.estado <> 'cancelada' AND m.aberta_em >= inicio_hoje AND m.aberta_em < inicio_hoje + interval '1 day'),
             (SELECT count(*)::integer FROM public.comandas m WHERE m.organizacao_id = reg.oid AND m.estado <> 'cancelada' AND m.aberta_em >= inicio_periodo AND m.aberta_em < inicio_hoje + interval '1 day')
        FROM public.organizacoes o WHERE o.id = reg.oid;
  END LOOP;
  PERFORM set_config('app.organizacao_id', anterior, true);
END
$$;

-- 2d) Comandas por dia e por organizacao (para o grafico; o servidor soma o que o administrador pode ver).
CREATE FUNCTION plataforma_comandas_por_dia(p_agora timestamptz, p_fuso text, p_dias integer)
RETURNS TABLE (r_organizacao_id uuid, r_dia date, r_comandas integer)
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
  reg record;
  anterior text := coalesce(current_setting('app.organizacao_id', true), '');
  inicio_hoje timestamptz := (((p_agora AT TIME ZONE p_fuso)::date)::timestamp) AT TIME ZONE p_fuso;
  inicio_periodo timestamptz := ((((p_agora AT TIME ZONE p_fuso)::date - (p_dias - 1))::timestamp)) AT TIME ZONE p_fuso;
BEGIN
  IF p_dias IS NULL OR p_dias < 1 OR p_dias > 60 THEN
    RAISE EXCEPTION 'periodo invalido' USING ERRCODE = '22023';
  END IF;
  FOR reg IN SELECT g.organizacao_id AS oid FROM public.operacao_organizacoes g ORDER BY g.criada_em, g.organizacao_id LOOP
    PERFORM set_config('app.organizacao_id', reg.oid::text, true);
    RETURN QUERY
      SELECT reg.oid, (m.aberta_em AT TIME ZONE p_fuso)::date, count(*)::integer
        FROM public.comandas m
       WHERE m.organizacao_id = reg.oid AND m.estado <> 'cancelada' AND m.aberta_em >= inicio_periodo AND m.aberta_em < inicio_hoje + interval '1 day'
       GROUP BY 2;
  END LOOP;
  PERFORM set_config('app.organizacao_id', anterior, true);
END
$$;

REVOKE ALL ON FUNCTION plataforma_filas_do_outbox() FROM PUBLIC;
REVOKE ALL ON FUNCTION plataforma_verificacao_da_auditoria() FROM PUBLIC;
REVOKE ALL ON FUNCTION plataforma_uso_das_organizacoes(timestamptz, text, integer) FROM PUBLIC;
REVOKE ALL ON FUNCTION plataforma_comandas_por_dia(timestamptz, text, integer) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION plataforma_filas_do_outbox() TO flow4tech_plataforma;
GRANT EXECUTE ON FUNCTION plataforma_verificacao_da_auditoria() TO flow4tech_plataforma;
GRANT EXECUTE ON FUNCTION plataforma_uso_das_organizacoes(timestamptz, text, integer) TO flow4tech_plataforma;
GRANT EXECUTE ON FUNCTION plataforma_comandas_por_dia(timestamptz, text, integer) TO flow4tech_plataforma;
