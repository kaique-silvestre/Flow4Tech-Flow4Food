-- F4-0285: planos e limites. O catalogo de planos e dado da plataforma (tabela plataforma_planos: sem organizacao_id, sem RLS, sem privilegio para a aplicacao; o papel da plataforma
-- tem SELECT/INSERT/UPDATE, nunca DELETE: um plano deixa de ser oferecido, nao some). A organizacao aponta para o plano em organizacoes.plano_id (NULL = sem plano: o limite padrao de
-- unidades vale e usuarios nao tem limite). Limite NULL no plano = sem limite.
CREATE TABLE plataforma_planos (
  id                    uuid        PRIMARY KEY,
  nome                  text        NOT NULL CHECK (length(nome) BETWEEN 1 AND 80),
  preco_mensal_centavos bigint      CHECK (preco_mensal_centavos BETWEEN 0 AND 100000000000),
  moeda                 text        NOT NULL DEFAULT 'BRL' CHECK (moeda ~ '^[A-Z]{3}$'),
  limite_usuarios       integer     CHECK (limite_usuarios BETWEEN 1 AND 100000),
  limite_unidades       integer     CHECK (limite_unidades BETWEEN 1 AND 1000),
  ativo                 boolean     NOT NULL DEFAULT true,
  criado_em             timestamptz NOT NULL,
  atualizado_em         timestamptz NOT NULL
);
CREATE UNIQUE INDEX plataforma_planos_nome_unico ON plataforma_planos (lower(nome));
REVOKE ALL ON plataforma_planos FROM PUBLIC;
REVOKE ALL ON plataforma_planos FROM flow4tech_app;
GRANT SELECT, INSERT, UPDATE ON plataforma_planos TO flow4tech_plataforma;

-- Decisao 1 (aprovada): um unico plano semeado, "Piloto", sem preco e sem limite; as organizacoes que ja existem ficam vinculadas a ele. Nenhum outro plano e semeado.
INSERT INTO plataforma_planos (id, nome, criado_em, atualizado_em)
VALUES ('01900000-0000-7000-8000-000000000285', 'Piloto', clock_timestamp(), clock_timestamp());

ALTER TABLE organizacoes ADD COLUMN plano_id uuid REFERENCES plataforma_planos (id);

-- A RLS e forcada tambem para o dono: o preenchimento visita cada organizacao registrada sob o proprio contexto.
DO $$
DECLARE
  reg record;
BEGIN
  FOR reg IN SELECT organizacao_id AS oid FROM operacao_organizacoes LOOP
    PERFORM set_config('app.organizacao_id', reg.oid::text, true);
    UPDATE organizacoes SET plano_id = '01900000-0000-7000-8000-000000000285' WHERE id = reg.oid;
  END LOOP;
  PERFORM set_config('app.organizacao_id', '', true);
END
$$;

-- O servidor do app le o limite do plano da organizacao DA SESSAO por esta funcao (a aplicacao nao tem privilegio na tabela de planos). Sem argumento: nunca devolve outra organizacao.
CREATE FUNCTION app_plano_da_organizacao()
RETURNS TABLE (r_plano_id uuid, r_plano_nome text, r_limite_usuarios integer, r_limite_unidades integer)
LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog, pg_temp
AS $$
  SELECT p.id, p.nome, p.limite_usuarios, p.limite_unidades
    FROM public.organizacoes o JOIN public.plataforma_planos p ON p.id = o.plano_id
   WHERE o.id = public.app_organizacao_id()
$$;
REVOKE ALL ON FUNCTION app_plano_da_organizacao() FROM PUBLIC;
GRANT EXECUTE ON FUNCTION app_plano_da_organizacao() TO flow4tech_app;

-- A lista da plataforma ganha o plano (mesma funcao da 0360 com quatro colunas a mais).
DROP FUNCTION plataforma_resumo_das_organizacoes(uuid);
CREATE FUNCTION plataforma_resumo_das_organizacoes(p_id uuid DEFAULT NULL)
RETURNS TABLE (
  r_id uuid, r_nome text, r_documento text, r_contato_email text, r_contato_telefone text,
  r_suspensa_em timestamptz, r_suspensao_motivo text, r_encerrada_em timestamptz, r_limite_unidades integer,
  r_unidades integer, r_usuarios integer, r_ultimo_acesso timestamptz, r_dono_nome text, r_dono_email text, r_criada_em timestamptz,
  r_plano_id uuid, r_plano_nome text, r_plano_limite_usuarios integer, r_plano_limite_unidades integer)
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
             reg.criada,
             p.id, p.nome, p.limite_usuarios, p.limite_unidades
        FROM public.organizacoes o LEFT JOIN public.plataforma_planos p ON p.id = o.plano_id WHERE o.id = reg.oid;
  END LOOP;
  PERFORM set_config('app.organizacao_id', anterior, true);
END
$$;
REVOKE ALL ON FUNCTION plataforma_resumo_das_organizacoes(uuid) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION plataforma_resumo_das_organizacoes(uuid) TO flow4tech_operador;
GRANT EXECUTE ON FUNCTION plataforma_resumo_das_organizacoes(uuid) TO flow4tech_plataforma;

-- Troca de plano: a unica porta que escreve organizacoes.plano_id. Trava a linha da organizacao (a criacao de usuario e de unidade trava a mesma linha, entao a troca e a criacao se
-- serializam) e recusa um plano cujo limite fica abaixo do uso atual (usuarios ativos; unidades so quando a organizacao nao tem limite proprio). Devolve a palavra do resultado.
CREATE FUNCTION plataforma_definir_plano_da_organizacao(p_id uuid, p_plano uuid)
RETURNS text
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
  anterior text := coalesce(current_setting('app.organizacao_id', true), '');
  plano record;
  proprio integer;
  usuarios integer;
  unidades integer;
  resultado text := 'feito';
BEGIN
  SELECT * INTO plano FROM public.plataforma_planos WHERE id = p_plano;
  IF NOT FOUND THEN
    RETURN 'plano-inexistente';
  END IF;
  PERFORM set_config('app.organizacao_id', p_id::text, true);
  SELECT limite_unidades INTO proprio FROM public.organizacoes WHERE id = p_id FOR NO KEY UPDATE;
  IF NOT FOUND THEN
    resultado := 'organizacao-inexistente';
  ELSE
    usuarios := (SELECT count(*)::integer FROM public.contas c WHERE c.organizacao_id = p_id AND c.ativa);
    unidades := (SELECT count(*)::integer FROM public.unidades u WHERE u.organizacao_id = p_id);
    IF plano.limite_usuarios IS NOT NULL AND usuarios > plano.limite_usuarios THEN
      resultado := 'abaixo-do-uso-usuarios';
    ELSIF proprio IS NULL AND plano.limite_unidades IS NOT NULL AND unidades > plano.limite_unidades THEN
      resultado := 'abaixo-do-uso-unidades';
    ELSE
      UPDATE public.organizacoes SET plano_id = p_plano WHERE id = p_id;
    END IF;
  END IF;
  PERFORM set_config('app.organizacao_id', anterior, true);
  RETURN resultado;
END
$$;
REVOKE ALL ON FUNCTION plataforma_definir_plano_da_organizacao(uuid, uuid) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION plataforma_definir_plano_da_organizacao(uuid, uuid) TO flow4tech_plataforma;
