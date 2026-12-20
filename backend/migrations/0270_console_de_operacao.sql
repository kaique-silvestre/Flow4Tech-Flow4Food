-- F4-0250: console de operacao (criar organizacao, revogar sessoes, suspender e reativar). Roda so na linha de comando do servidor, com credencial propria.
--
-- 1) Suspensao: duas colunas na organizacao. O servidor le `suspensa_em` em toda requisicao, login e renovacao (nada fica em memoria: outro processo ve a mudanca na chamada seguinte).
ALTER TABLE organizacoes
  ADD COLUMN suspensa_em      timestamptz,
  ADD COLUMN suspensao_motivo text CHECK (length(suspensao_motivo) <= 500),
  ADD CONSTRAINT organizacoes_suspensao_coerente CHECK ((suspensa_em IS NULL) = (suspensao_motivo IS NULL));

-- 2) A credencial da aplicacao web NAO ganha privilegio: ela perde o UPDATE da linha inteira e fica so com o que sempre usou (o nome). Quem muda a suspensao e o papel do console.
REVOKE UPDATE ON organizacoes FROM flow4tech_app;
GRANT UPDATE (nome) ON organizacoes TO flow4tech_app;

-- 3) Papel do console: sem login aqui (o migrador da LOGIN e a senha pela variavel OPERATOR_DB_PASSWORD), sem superusuario, sem BYPASSRLS, sem DDL. Herda tudo o que a aplicacao
--    pode (a RLS continua valendo, o contexto da organizacao e posto como sempre) e soma apenas o UPDATE das duas colunas de suspensao e o registro abaixo.
DO $$
BEGIN
  IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'flow4tech_operador') THEN
    CREATE ROLE flow4tech_operador NOLOGIN NOSUPERUSER NOBYPASSRLS NOCREATEDB NOCREATEROLE;
  END IF;
END
$$;
GRANT flow4tech_app TO flow4tech_operador;
GRANT UPDATE (suspensa_em, suspensao_motivo) ON organizacoes TO flow4tech_operador;

-- 4) Registro das organizacoes da plataforma: so ids (mesma forma do registro de alertas de estoque, 0085, e do resumo do dia, 0260). Serve para (a) "revogar tudo" visitar cada
--    organizacao sob o proprio contexto, ja que a RLS esconde as outras, e (b) a chave de idempotencia escolhida pelo operador: repetir a criacao com a mesma chave devolve a mesma
--    organizacao. Sem RLS (nenhuma organizacao e dona), sem privilegio para a aplicacao; o console le e reserva chaves, o gatilho registra toda organizacao nova.
CREATE TABLE operacao_organizacoes (
  organizacao_id uuid PRIMARY KEY,
  chave          text UNIQUE CHECK (length(chave) BETWEEN 3 AND 100),
  criada_em      timestamptz NOT NULL DEFAULT clock_timestamp()
);
REVOKE ALL ON operacao_organizacoes FROM PUBLIC;
REVOKE ALL ON operacao_organizacoes FROM flow4tech_app;
GRANT SELECT, INSERT ON operacao_organizacoes TO flow4tech_operador;

CREATE FUNCTION operacao_registrar_organizacao()
RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp
AS $$
BEGIN
  IF NEW.id IS DISTINCT FROM public.app_organizacao_id() THEN
    RAISE EXCEPTION 'organizacao fora do contexto' USING ERRCODE = '42501';
  END IF;
  INSERT INTO public.operacao_organizacoes (organizacao_id) VALUES (NEW.id) ON CONFLICT DO NOTHING;
  RETURN NULL;
END
$$;
REVOKE ALL ON FUNCTION operacao_registrar_organizacao() FROM PUBLIC;

CREATE TRIGGER organizacoes_registrar
  AFTER INSERT ON organizacoes
  FOR EACH ROW EXECUTE FUNCTION operacao_registrar_organizacao();

-- Organizacoes que ja existem. A RLS forcada esconderia as linhas ate do dono: desliga so durante esta transacao (a migracao roda numa so).
ALTER TABLE organizacoes NO FORCE ROW LEVEL SECURITY;
INSERT INTO operacao_organizacoes (organizacao_id) SELECT id FROM organizacoes ON CONFLICT DO NOTHING;
ALTER TABLE organizacoes FORCE ROW LEVEL SECURITY;
