-- F4-0277: Control Tower, organizacoes e unidades.
--
-- 1) Dados da organizacao que a plataforma edita (documento, contato), o limite proprio de unidades e a marca de encerrada. A aplicacao web continua so com UPDATE(nome) (0270):
--    quem muda estas colunas e o papel do console (flow4tech_operador), que a Control Tower usa por uma conexao propria. Limite NULL = o padrao (Organizacao.Domain.LimiteDeUnidades).
ALTER TABLE organizacoes
  ADD COLUMN documento           text CHECK (length(documento) <= 30),
  ADD COLUMN contato_email       text CHECK (length(contato_email) <= 254),
  ADD COLUMN contato_telefone    text CHECK (length(contato_telefone) <= 30),
  ADD COLUMN limite_unidades     integer CHECK (limite_unidades BETWEEN 1 AND 1000),
  ADD COLUMN encerrada_em        timestamptz,
  ADD COLUMN encerramento_motivo text CHECK (length(encerramento_motivo) <= 500),
  ADD CONSTRAINT organizacoes_encerramento_coerente CHECK ((encerrada_em IS NULL) = (encerramento_motivo IS NULL));
GRANT UPDATE (documento, contato_email, contato_telefone, limite_unidades, encerrada_em, encerramento_motivo) ON organizacoes TO flow4tech_operador;

-- 2) Escopo por organizacao do administrador (historia 11). Tabela da plataforma, como as de 0350: sem organizacao_id, sem RLS, sem privilegio para a aplicacao.
--    escopo_restrito = false: todas as organizacoes; true: so as linhas de plataforma_escopo_organizacoes (nenhuma linha = nenhuma organizacao). O super admin nunca e restrito.
ALTER TABLE plataforma_administradores
  ADD COLUMN escopo_restrito boolean NOT NULL DEFAULT false,
  ADD CONSTRAINT plataforma_admin_super_sem_escopo CHECK (NOT (super_admin AND escopo_restrito));

CREATE TABLE plataforma_escopo_organizacoes (
  administrador_id uuid        NOT NULL REFERENCES plataforma_administradores (id),
  organizacao_id   uuid        NOT NULL,
  atribuida_em     timestamptz NOT NULL,
  PRIMARY KEY (administrador_id, organizacao_id)
);
REVOKE ALL ON plataforma_escopo_organizacoes FROM PUBLIC;
REVOKE ALL ON plataforma_escopo_organizacoes FROM flow4tech_app;
GRANT SELECT, INSERT, DELETE ON plataforma_escopo_organizacoes TO flow4tech_plataforma;

-- 3) Lista e ficha das organizacoes. A RLS esconde as organizacoes umas das outras e nao e desligada: a funcao visita cada organizacao registrada (operacao_organizacoes) sob o PROPRIO
--    contexto (set_config local), le a linha e as contagens com a RLS valendo, e devolve o contexto como encontrou. So o papel do console executa; a aplicacao web nao.
CREATE FUNCTION plataforma_resumo_das_organizacoes(p_id uuid DEFAULT NULL)
RETURNS TABLE (
  r_id uuid, r_nome text, r_documento text, r_contato_email text, r_contato_telefone text,
  r_suspensa_em timestamptz, r_suspensao_motivo text, r_encerrada_em timestamptz, r_limite_unidades integer,
  r_unidades integer, r_usuarios integer, r_ultimo_acesso timestamptz, r_dono_nome text, r_dono_email text, r_criada_em timestamptz)
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
  reg record;
  anterior text := coalesce(current_setting('app.organizacao_id', true), '');
BEGIN
  FOR reg IN SELECT g.organizacao_id AS oid, g.criada_em AS criada FROM public.operacao_organizacoes g WHERE p_id IS NULL OR g.organizacao_id = p_id ORDER BY g.criada_em, g.organizacao_id LOOP
    PERFORM set_config('app.organizacao_id', reg.oid::text, true);
    RETURN QUERY
      SELECT o.id, o.nome, o.documento, o.contato_email, o.contato_telefone, o.suspensa_em, o.suspensao_motivo, o.encerrada_em, o.limite_unidades,
             (SELECT count(*)::integer FROM public.unidades u WHERE u.organizacao_id = reg.oid),
             (SELECT count(*)::integer FROM public.contas c WHERE c.organizacao_id = reg.oid AND c.ativa),
             (SELECT max(s.ultima_atividade_em) FROM public.sessoes s WHERE s.organizacao_id = reg.oid),
             (SELECT c.nome FROM public.contas c WHERE c.organizacao_id = reg.oid AND c.dono ORDER BY c.criada_em, c.id LIMIT 1),
             (SELECT c.email FROM public.contas c WHERE c.organizacao_id = reg.oid AND c.dono ORDER BY c.criada_em, c.id LIMIT 1),
             reg.criada
        FROM public.organizacoes o WHERE o.id = reg.oid;
  END LOOP;
  PERFORM set_config('app.organizacao_id', anterior, true);
END
$$;
REVOKE ALL ON FUNCTION plataforma_resumo_das_organizacoes(uuid) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION plataforma_resumo_das_organizacoes(uuid) TO flow4tech_operador;
