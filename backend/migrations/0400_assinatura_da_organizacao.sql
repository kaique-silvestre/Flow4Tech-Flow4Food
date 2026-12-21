-- F4-0286: ciclo da assinatura. A organizacao ganha o ESTADO da assinatura (em_teste, ativa, suspensa, bloqueada, encerrada; decisao 2 da spec) e as datas de onde o acesso e as rotinas se calculam.
-- O estado mora na propria linha da organizacao porque o servidor do app o le a cada requisicao, sob a RLS, junto com a sessao (sem cache, como a suspensao de hoje). Quem ESCREVE e a plataforma,
-- por UMA funcao SECURITY DEFINER (como os demais atos da 0361): a aplicacao nao ganha UPDATE nenhum.
-- As organizacoes que ja existem ficam 'ativa', sem prazo (periodo_pago_ate nulo = a casa de hoje, nunca vence).
ALTER TABLE organizacoes
  ADD COLUMN assinatura_estado  text        NOT NULL DEFAULT 'ativa' CHECK (assinatura_estado IN ('em_teste', 'ativa', 'suspensa', 'bloqueada', 'encerrada')),
  ADD COLUMN assinatura_modo    text        CHECK (assinatura_modo IN ('leitura', 'nenhum')),
  ADD COLUMN assinatura_desde   timestamptz,
  ADD COLUMN assinatura_motivo  text        CHECK (length(assinatura_motivo) <= 500),
  ADD COLUMN teste_fim          timestamptz,
  ADD COLUMN periodo_pago_ate   timestamptz,
  ADD COLUMN tolerancia_dias    integer     NOT NULL DEFAULT 5 CHECK (tolerancia_dias BETWEEN 0 AND 90),
  ADD COLUMN excecao_ate        timestamptz,
  ADD COLUMN leitura_ate        timestamptz,
  ADD CONSTRAINT organizacoes_assinatura_modo_coerente CHECK ((assinatura_estado = 'suspensa') = (assinatura_modo IS NOT NULL));

-- As que ja estavam encerradas pelo console/tela (encerrada_em) passam a 'encerrada' (a RLS e forcada tambem para o dono: cada uma sob o proprio contexto).
DO $$
DECLARE
  reg record;
BEGIN
  FOR reg IN SELECT organizacao_id AS oid FROM operacao_organizacoes LOOP
    PERFORM set_config('app.organizacao_id', reg.oid::text, true);
    UPDATE organizacoes SET assinatura_estado = 'encerrada', assinatura_desde = encerrada_em, assinatura_motivo = left(encerramento_motivo, 500) WHERE id = reg.oid AND encerrada_em IS NOT NULL;
  END LOOP;
  PERFORM set_config('app.organizacao_id', '', true);
END
$$;

-- A suspensao antiga (suspensa_em: console, botao de emergencia, tela da F4-0277) e a trava de EMERGENCIA: a sessao morre e o login e recusado, como sempre. Ela continua valendo e passa a ser um CASO
-- do estado: este gatilho a traduz para 'suspensa' sem tela (modo nenhum), e a reativacao antiga volta a 'ativa'. O encerramento antigo vira 'encerrada' sem janela de leitura (leitura_ate nula).
CREATE FUNCTION organizacoes_assinatura_da_suspensao() RETURNS trigger
LANGUAGE plpgsql
AS $$
BEGIN
  IF NEW.encerrada_em IS NOT NULL AND OLD.encerrada_em IS NULL AND NEW.assinatura_estado <> 'encerrada' THEN
    NEW.assinatura_estado := 'encerrada';
    NEW.assinatura_modo := NULL;
    NEW.assinatura_desde := NEW.encerrada_em;
    NEW.assinatura_motivo := left(NEW.encerramento_motivo, 500);
    NEW.leitura_ate := NULL;
  ELSIF NEW.suspensa_em IS NOT NULL AND OLD.suspensa_em IS NULL AND NEW.assinatura_estado IN ('em_teste', 'ativa') THEN
    NEW.assinatura_estado := 'suspensa';
    NEW.assinatura_modo := 'nenhum';
    NEW.assinatura_desde := NEW.suspensa_em;
    NEW.assinatura_motivo := left(NEW.suspensao_motivo, 500);
  ELSIF NEW.suspensa_em IS NULL AND OLD.suspensa_em IS NOT NULL AND NEW.assinatura_estado = 'suspensa' AND OLD.assinatura_estado = 'suspensa' THEN
    NEW.assinatura_estado := 'ativa';
    NEW.assinatura_modo := NULL;
    NEW.assinatura_desde := clock_timestamp();
    NEW.assinatura_motivo := NULL;
  END IF;
  RETURN NEW;
END
$$;

CREATE TRIGGER organizacoes_assinatura_da_suspensao
BEFORE UPDATE OF suspensa_em, encerrada_em ON organizacoes
FOR EACH ROW EXECUTE FUNCTION organizacoes_assinatura_da_suspensao();

-- Agendamentos (mudar de estado numa data) e cancelamentos (encerrar no fim do periodo pago). Dado da plataforma: sem RLS, o papel da plataforma le, insere e atualiza a situacao; nunca apaga.
CREATE TABLE plataforma_assinatura_agendamentos (
  id               uuid        PRIMARY KEY,
  organizacao_id   uuid        NOT NULL,
  para             text        NOT NULL CHECK (para IN ('suspensa', 'bloqueada', 'encerrada')),
  modo             text        CHECK (modo IN ('leitura', 'nenhum')),
  quando           timestamptz NOT NULL,
  motivo           text        NOT NULL CHECK (length(motivo) BETWEEN 1 AND 500),
  origem           text        NOT NULL CHECK (origem IN ('agendamento', 'cancelamento')),
  criado_por       uuid,
  criado_em        timestamptz NOT NULL,
  situacao         text        NOT NULL DEFAULT 'pendente' CHECK (situacao IN ('pendente', 'aplicado', 'cancelado', 'descartado')),
  resolvido_em     timestamptz,
  resolvido_por    uuid,
  resolvido_motivo text,
  CONSTRAINT plataforma_assinatura_agendamentos_modo CHECK ((para = 'suspensa') = (modo IS NOT NULL))
);
-- Um cancelamento pendente por organizacao (cancelar de novo e inofensivo).
CREATE UNIQUE INDEX plataforma_assinatura_cancelamento_pendente ON plataforma_assinatura_agendamentos (organizacao_id) WHERE situacao = 'pendente' AND origem = 'cancelamento';
CREATE INDEX plataforma_assinatura_agendamentos_pendentes ON plataforma_assinatura_agendamentos (quando) WHERE situacao = 'pendente';
CREATE INDEX plataforma_assinatura_agendamentos_organizacao ON plataforma_assinatura_agendamentos (organizacao_id, criado_em DESC);
REVOKE ALL ON plataforma_assinatura_agendamentos FROM PUBLIC;
REVOKE ALL ON plataforma_assinatura_agendamentos FROM flow4tech_app;
GRANT SELECT, INSERT, UPDATE ON plataforma_assinatura_agendamentos TO flow4tech_plataforma;

-- Leitura da assinatura de todas as organizacoes (ou de uma): cada uma sob o PROPRIO contexto, a RLS nunca e desligada (filtra tambem por id: o dono do banco de teste e superusuario).
CREATE FUNCTION plataforma_assinaturas_das_organizacoes(p_id uuid DEFAULT NULL)
RETURNS TABLE (
  r_id uuid, r_estado text, r_modo text, r_desde timestamptz, r_motivo text, r_teste_fim timestamptz, r_periodo_pago_ate timestamptz,
  r_tolerancia_dias integer, r_excecao_ate timestamptz, r_leitura_ate timestamptz, r_suspensa_em timestamptz)
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
  reg record;
  anterior text := coalesce(current_setting('app.organizacao_id', true), '');
BEGIN
  FOR reg IN SELECT g.organizacao_id AS oid FROM public.operacao_organizacoes g WHERE p_id IS NULL OR g.organizacao_id = p_id ORDER BY g.criada_em, g.organizacao_id LOOP
    PERFORM set_config('app.organizacao_id', reg.oid::text, true);
    RETURN QUERY
      SELECT o.id, o.assinatura_estado, o.assinatura_modo, o.assinatura_desde, o.assinatura_motivo, o.teste_fim, o.periodo_pago_ate, o.tolerancia_dias, o.excecao_ate, o.leitura_ate, o.suspensa_em
        FROM public.organizacoes o WHERE o.id = reg.oid;
  END LOOP;
  PERFORM set_config('app.organizacao_id', anterior, true);
END
$$;

-- O que a rotina precisa fazer AGORA: o fim do teste, o fim da tolerancia (ou da excecao) e o fim da janela de leitura. Devolve so ids e a razao; quem decide e a regra do codigo (o que acontece
-- ao fim do teste e o modo da suspensao vem dos parametros). Repetir a chamada devolve o mesmo ate alguem aplicar, e aplicar e idempotente (a gravacao confere o estado esperado).
CREATE FUNCTION plataforma_assinaturas_devidas(p_agora timestamptz)
RETURNS TABLE (r_id uuid, r_razao text)
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
  reg record;
  anterior text := coalesce(current_setting('app.organizacao_id', true), '');
BEGIN
  FOR reg IN SELECT g.organizacao_id AS oid FROM public.operacao_organizacoes g ORDER BY g.criada_em, g.organizacao_id LOOP
    PERFORM set_config('app.organizacao_id', reg.oid::text, true);
    RETURN QUERY
      SELECT o.id,
             CASE
               WHEN o.assinatura_estado = 'em_teste' AND o.teste_fim IS NOT NULL AND o.teste_fim <= p_agora THEN 'fim-do-teste'
               WHEN o.assinatura_estado = 'ativa' AND o.periodo_pago_ate IS NOT NULL
                    AND greatest(o.periodo_pago_ate + (o.tolerancia_dias * 86400) * interval '1 second', coalesce(o.excecao_ate, '-infinity'::timestamptz)) <= p_agora THEN 'fim-da-tolerancia'
               WHEN o.assinatura_estado = 'encerrada' AND o.leitura_ate IS NOT NULL AND o.leitura_ate <= p_agora THEN 'fim-da-janela'
             END
        FROM public.organizacoes o
       WHERE o.id = reg.oid
         AND ((o.assinatura_estado = 'em_teste' AND o.teste_fim IS NOT NULL AND o.teste_fim <= p_agora)
           OR (o.assinatura_estado = 'ativa' AND o.periodo_pago_ate IS NOT NULL
               AND greatest(o.periodo_pago_ate + (o.tolerancia_dias * 86400) * interval '1 second', coalesce(o.excecao_ate, '-infinity'::timestamptz)) <= p_agora)
           OR (o.assinatura_estado = 'encerrada' AND o.leitura_ate IS NOT NULL AND o.leitura_ate <= p_agora));
  END LOOP;
  PERFORM set_config('app.organizacao_id', anterior, true);
END
$$;

-- A UNICA porta que escreve a assinatura. Grava o instantaneo inteiro (a regra pura do codigo decide os valores) SE o estado ainda for o esperado: duas chamadas ao mesmo tempo (um botao e a rotina)
-- nao se atropelam, a segunda devolve false. Mudar de estado tira a trava de emergencia antiga (suspensa_em): o estado novo e o que vale. Encerrar tambem marca encerrada_em (a lista e a ficha leem).
CREATE FUNCTION plataforma_assinatura_gravar(
  p_id uuid, p_estado_esperado text, p_estado text, p_modo text, p_desde timestamptz, p_motivo text, p_teste_fim timestamptz, p_periodo_pago_ate timestamptz,
  p_tolerancia_dias integer, p_excecao_ate timestamptz, p_leitura_ate timestamptz)
RETURNS boolean
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
  anterior text := coalesce(current_setting('app.organizacao_id', true), '');
  n integer;
BEGIN
  PERFORM set_config('app.organizacao_id', p_id::text, true);
  UPDATE public.organizacoes
     SET assinatura_estado = p_estado, assinatura_modo = p_modo, assinatura_desde = p_desde, assinatura_motivo = left(p_motivo, 500),
         teste_fim = p_teste_fim, periodo_pago_ate = p_periodo_pago_ate, tolerancia_dias = p_tolerancia_dias, excecao_ate = p_excecao_ate, leitura_ate = p_leitura_ate,
         suspensa_em = NULL, suspensao_motivo = NULL,
         encerrada_em = CASE WHEN p_estado = 'encerrada' THEN coalesce(encerrada_em, p_desde) ELSE encerrada_em END,
         encerramento_motivo = CASE WHEN p_estado = 'encerrada' THEN coalesce(encerramento_motivo, left(p_motivo, 500)) ELSE encerramento_motivo END
   WHERE id = p_id AND assinatura_estado = p_estado_esperado AND (p_estado_esperado <> 'encerrada' OR p_estado = 'encerrada');
  GET DIAGNOSTICS n = ROW_COUNT;
  PERFORM set_config('app.organizacao_id', anterior, true);
  RETURN n = 1;
END
$$;

REVOKE ALL ON FUNCTION plataforma_assinaturas_das_organizacoes(uuid) FROM PUBLIC;
REVOKE ALL ON FUNCTION plataforma_assinaturas_devidas(timestamptz) FROM PUBLIC;
REVOKE ALL ON FUNCTION plataforma_assinatura_gravar(uuid, text, text, text, timestamptz, text, timestamptz, timestamptz, integer, timestamptz, timestamptz) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION plataforma_assinaturas_das_organizacoes(uuid) TO flow4tech_plataforma;
GRANT EXECUTE ON FUNCTION plataforma_assinaturas_devidas(timestamptz) TO flow4tech_plataforma;
GRANT EXECUTE ON FUNCTION plataforma_assinatura_gravar(uuid, text, text, text, timestamptz, text, timestamptz, timestamptz, integer, timestamptz, timestamptz) TO flow4tech_plataforma;
