-- F4-0285 (correcao): editar os limites de um plano trava as linhas das organizacoes do plano (a mesma trava que a criacao de conta e de unidade usa) ANTES de conferir o uso, na transacao
-- da unidade de trabalho da plataforma que chama a funcao: uma conta criada no mesmo instante ou espera a edicao ou e vista por ela. As linhas sao travadas em ordem de id (sem impasse entre duas edicoes).
-- Cada organizacao e visitada sob o PROPRIO contexto; a RLS nunca e desligada. Devolve: feito, plano-inexistente, abaixo-do-uso-usuarios ou abaixo-do-uso-unidades (nada e gravado nos dois ultimos).
CREATE FUNCTION plataforma_atualizar_plano(p_id uuid, p_nome text, p_preco bigint, p_moeda text, p_limite_usuarios integer, p_limite_unidades integer, p_ativo boolean, p_em timestamptz)
RETURNS text
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
  reg record;
  anterior text := coalesce(current_setting('app.organizacao_id', true), '');
  proprio integer;
  usuarios integer;
  unidades integer;
  resultado text := 'feito';
BEGIN
  PERFORM 1 FROM public.plataforma_planos WHERE id = p_id FOR UPDATE;
  IF NOT FOUND THEN
    RETURN 'plano-inexistente';
  END IF;
  FOR reg IN SELECT organizacao_id AS oid FROM public.operacao_organizacoes ORDER BY organizacao_id LOOP
    PERFORM set_config('app.organizacao_id', reg.oid::text, true);
    SELECT limite_unidades INTO proprio FROM public.organizacoes WHERE id = reg.oid AND plano_id = p_id FOR NO KEY UPDATE;
    IF FOUND THEN
      usuarios := (SELECT count(*)::integer FROM public.contas c WHERE c.organizacao_id = reg.oid AND c.ativa);
      unidades := (SELECT count(*)::integer FROM public.unidades u WHERE u.organizacao_id = reg.oid);
      IF p_limite_usuarios IS NOT NULL AND usuarios > p_limite_usuarios THEN
        resultado := 'abaixo-do-uso-usuarios';
        EXIT;
      ELSIF proprio IS NULL AND p_limite_unidades IS NOT NULL AND unidades > p_limite_unidades THEN
        resultado := 'abaixo-do-uso-unidades';
        EXIT;
      END IF;
    END IF;
  END LOOP;
  PERFORM set_config('app.organizacao_id', anterior, true);
  IF resultado = 'feito' THEN
    UPDATE public.plataforma_planos
       SET nome = p_nome, preco_mensal_centavos = p_preco, moeda = p_moeda, limite_usuarios = p_limite_usuarios, limite_unidades = p_limite_unidades, ativo = p_ativo, atualizado_em = p_em
     WHERE id = p_id;
  END IF;
  RETURN resultado;
END
$$;
REVOKE ALL ON FUNCTION plataforma_atualizar_plano(uuid, text, bigint, text, integer, integer, boolean, timestamptz) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION plataforma_atualizar_plano(uuid, text, bigint, text, integer, integer, boolean, timestamptz) TO flow4tech_plataforma;
