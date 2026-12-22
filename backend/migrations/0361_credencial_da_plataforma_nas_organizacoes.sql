-- F4-0277 (correcao): os atos da Control Tower sobre as organizacoes NAO usam a credencial do operador no processo web (runbook do console, F4-0250/F4-0267). Usam a credencial da PLATAFORMA
-- (flow4tech_plataforma, ja no processo web desde o F4-0275) com privilegio estreito:
--  1) o registro de organizacoes (ids e chaves de idempotencia, sem RLS e sem dado de cliente): SELECT e INSERT;
--  2) a lista entre organizacoes (funcao da 0360): EXECUTE;
--  3) uma funcao SECURITY DEFINER por ato que muda a linha da organizacao (editar, suspender, reativar, encerrar, limite de unidades). Cada uma poe o contexto da organizacao pedida (a RLS
--     forcada continua valendo, nunca e desligada), faz so aquele UPDATE e devolve o contexto anterior. Nenhuma coluna da organizacao e concedida ao papel diretamente.
-- A aplicacao web (flow4tech_app) nao ganha nada. O operador do console perde as colunas que a 0360 lhe deu (nao as usa mais) e continua com o que a 0270 deu.
REVOKE UPDATE (documento, contato_email, contato_telefone, limite_unidades, encerrada_em, encerramento_motivo) ON organizacoes FROM flow4tech_operador;

GRANT SELECT, INSERT ON operacao_organizacoes TO flow4tech_plataforma;
GRANT EXECUTE ON FUNCTION plataforma_resumo_das_organizacoes(uuid) TO flow4tech_plataforma;

CREATE FUNCTION plataforma_editar_organizacao(p_id uuid, p_nome text, p_documento text, p_contato_email text, p_contato_telefone text)
RETURNS boolean
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
  anterior text := coalesce(current_setting('app.organizacao_id', true), '');
  n integer;
BEGIN
  PERFORM set_config('app.organizacao_id', p_id::text, true);
  UPDATE public.organizacoes SET nome = p_nome, documento = p_documento, contato_email = p_contato_email, contato_telefone = p_contato_telefone WHERE id = p_id;
  GET DIAGNOSTICS n = ROW_COUNT;
  PERFORM set_config('app.organizacao_id', anterior, true);
  RETURN n = 1;
END
$$;

CREATE FUNCTION plataforma_definir_limite_de_unidades(p_id uuid, p_limite integer)
RETURNS boolean
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
  anterior text := coalesce(current_setting('app.organizacao_id', true), '');
  n integer;
BEGIN
  PERFORM set_config('app.organizacao_id', p_id::text, true);
  UPDATE public.organizacoes SET limite_unidades = p_limite WHERE id = p_id;
  GET DIAGNOSTICS n = ROW_COUNT;
  PERFORM set_config('app.organizacao_id', anterior, true);
  RETURN n = 1;
END
$$;

CREATE FUNCTION plataforma_suspender_organizacao(p_id uuid, p_em timestamptz, p_motivo text)
RETURNS boolean
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
  anterior text := coalesce(current_setting('app.organizacao_id', true), '');
  n integer;
BEGIN
  PERFORM set_config('app.organizacao_id', p_id::text, true);
  UPDATE public.organizacoes SET suspensa_em = p_em, suspensao_motivo = p_motivo WHERE id = p_id AND suspensa_em IS NULL;
  GET DIAGNOSTICS n = ROW_COUNT;
  PERFORM set_config('app.organizacao_id', anterior, true);
  RETURN n = 1;
END
$$;

CREATE FUNCTION plataforma_reativar_organizacao(p_id uuid)
RETURNS boolean
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
  anterior text := coalesce(current_setting('app.organizacao_id', true), '');
  n integer;
BEGIN
  PERFORM set_config('app.organizacao_id', p_id::text, true);
  UPDATE public.organizacoes SET suspensa_em = NULL, suspensao_motivo = NULL WHERE id = p_id AND suspensa_em IS NOT NULL;
  GET DIAGNOSTICS n = ROW_COUNT;
  PERFORM set_config('app.organizacao_id', anterior, true);
  RETURN n = 1;
END
$$;

-- Encerrar suspende tambem (o que ja esta suspenso guarda a propria data e motivo).
CREATE FUNCTION plataforma_encerrar_organizacao(p_id uuid, p_em timestamptz, p_motivo text)
RETURNS boolean
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
  anterior text := coalesce(current_setting('app.organizacao_id', true), '');
  n integer;
BEGIN
  PERFORM set_config('app.organizacao_id', p_id::text, true);
  UPDATE public.organizacoes
     SET encerrada_em = p_em, encerramento_motivo = p_motivo,
         suspensa_em = COALESCE(suspensa_em, p_em), suspensao_motivo = COALESCE(suspensao_motivo, 'Organizacao encerrada')
   WHERE id = p_id AND encerrada_em IS NULL;
  GET DIAGNOSTICS n = ROW_COUNT;
  PERFORM set_config('app.organizacao_id', anterior, true);
  RETURN n = 1;
END
$$;

REVOKE ALL ON FUNCTION plataforma_editar_organizacao(uuid, text, text, text, text) FROM PUBLIC;
REVOKE ALL ON FUNCTION plataforma_definir_limite_de_unidades(uuid, integer) FROM PUBLIC;
REVOKE ALL ON FUNCTION plataforma_suspender_organizacao(uuid, timestamptz, text) FROM PUBLIC;
REVOKE ALL ON FUNCTION plataforma_reativar_organizacao(uuid) FROM PUBLIC;
REVOKE ALL ON FUNCTION plataforma_encerrar_organizacao(uuid, timestamptz, text) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION plataforma_editar_organizacao(uuid, text, text, text, text) TO flow4tech_plataforma;
GRANT EXECUTE ON FUNCTION plataforma_definir_limite_de_unidades(uuid, integer) TO flow4tech_plataforma;
GRANT EXECUTE ON FUNCTION plataforma_suspender_organizacao(uuid, timestamptz, text) TO flow4tech_plataforma;
GRANT EXECUTE ON FUNCTION plataforma_reativar_organizacao(uuid) TO flow4tech_plataforma;
GRANT EXECUTE ON FUNCTION plataforma_encerrar_organizacao(uuid, timestamptz, text) TO flow4tech_plataforma;
