-- Cozinha (F4-0334): the kitchen joins the monthly archiving and its restoration (0600, 0630). The three functions are the same, with the tables of the kitchen on their lists: what hangs from the comandas of
-- the month leaves with them and comes back with them. Privileges stay as they were (CREATE OR REPLACE keeps them).
CREATE INDEX transicoes_de_preparo_por_pedido ON transicoes_de_preparo (organizacao_id, pedido_id);
CREATE INDEX reenvios_de_preparo_por_pedido ON reenvios_de_preparo (organizacao_id, pedido_id);

CREATE OR REPLACE FUNCTION arquivamento_exportar(p_tabela text, p_comandas uuid[], p_ini date, p_fim date)
RETURNS TABLE (primeira uuid, linha text)
LANGUAGE plpgsql SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
  v_primeira text;
  v_onde text;
BEGIN
  CASE p_tabela
    WHEN 'comandas' THEN
      v_primeira := 'id'; v_onde := 'id = ANY($1)';
    WHEN 'rodadas', 'itens_comanda', 'pagamentos', 'estornos_pagamento', 'descontos_comanda', 'divisoes' THEN
      v_primeira := 'id'; v_onde := 'comanda_id = ANY($1)';
    WHEN 'item_opcoes', 'item_consumos' THEN
      v_primeira := 'item_id'; v_onde := 'item_id IN (SELECT i.id FROM public.itens_comanda i WHERE i.comanda_id = ANY($1))';
    WHEN 'divisao_partes' THEN
      v_primeira := 'divisao_id'; v_onde := 'divisao_id IN (SELECT d.id FROM public.divisoes d WHERE d.comanda_id = ANY($1))';
    WHEN 'pedidos_de_preparo' THEN
      v_primeira := 'id'; v_onde := 'comanda_id = ANY($1)';
    WHEN 'itens_de_preparo' THEN
      v_primeira := 'item_id'; v_onde := 'comanda_id = ANY($1)';
    WHEN 'transicoes_de_preparo', 'trabalhos_de_impressao' THEN
      v_primeira := 'id'; v_onde := 'pedido_id IN (SELECT p.id FROM public.pedidos_de_preparo p WHERE p.comanda_id = ANY($1))';
    WHEN 'reenvios_de_preparo' THEN
      v_primeira := 'acao_id'; v_onde := 'pedido_id IN (SELECT p.id FROM public.pedidos_de_preparo p WHERE p.comanda_id = ANY($1))';
    WHEN 'outbox_eventos' THEN
      v_primeira := 'id'; v_onde := 'processado_em IS NOT NULL AND ocorrido_em >= ($2::timestamp AT TIME ZONE ''UTC'') AND ocorrido_em < ($3::timestamp AT TIME ZONE ''UTC'')';
    WHEN 'avisos' THEN
      v_primeira := 'id'; v_onde := '(lida_em IS NOT NULL OR resolvida_em IS NOT NULL) AND criado_em >= ($2::timestamp AT TIME ZONE ''UTC'') AND criado_em < ($3::timestamp AT TIME ZONE ''UTC'')';
    WHEN 'calendario_lembretes' THEN
      v_primeira := 'item_id'; v_onde := 'entregue_em >= ($2::timestamp AT TIME ZONE ''UTC'') AND entregue_em < ($3::timestamp AT TIME ZONE ''UTC'')';
    ELSE
      RAISE EXCEPTION 'tabela fora do arquivamento: %', p_tabela USING ERRCODE = '42501';
  END CASE;
  RETURN QUERY EXECUTE format('SELECT t.%I, to_jsonb(t)::text FROM public.%I t WHERE %s ORDER BY t.%I, to_jsonb(t)::text COLLATE "C"', v_primeira, p_tabela, v_onde, v_primeira)
    USING p_comandas, p_ini, p_fim;
END
$$;

CREATE OR REPLACE FUNCTION arquivamento_apagar(p_tabela text, p_mes date, p_primeiras uuid[], p_linhas text[])
RETURNS TABLE (apagadas bigint, restantes bigint)
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
  v_primeira text;
BEGIN
  IF public.app_organizacao_id() IS NULL THEN
    RAISE EXCEPTION 'o arquivamento roda dentro do contexto de uma organizacao' USING ERRCODE = '42501';
  END IF;
  -- Nothing leaves before the register says the cold files of the month were written and verified (RLS: the register of THIS organization).
  IF NOT EXISTS (SELECT 1 FROM public.arquivamentos a WHERE a.categoria = 'vendas' AND a.mes = p_mes AND a.estado = 'exportado') THEN
    RAISE EXCEPTION 'mes sem arquivo exportado e conferido' USING ERRCODE = '42501';
  END IF;
  CASE p_tabela
    WHEN 'comandas', 'rodadas', 'itens_comanda', 'pagamentos', 'estornos_pagamento', 'descontos_comanda', 'divisoes', 'outbox_eventos', 'avisos', 'pedidos_de_preparo', 'transicoes_de_preparo', 'trabalhos_de_impressao' THEN v_primeira := 'id';
    WHEN 'item_opcoes', 'item_consumos', 'calendario_lembretes', 'itens_de_preparo' THEN v_primeira := 'item_id';
    WHEN 'divisao_partes' THEN v_primeira := 'divisao_id';
    WHEN 'reenvios_de_preparo' THEN v_primeira := 'acao_id';
    ELSE
      RAISE EXCEPTION 'tabela fora do arquivamento: %', p_tabela USING ERRCODE = '42501';
  END CASE;
  EXECUTE format('DELETE FROM public.%I t WHERE t.%I = ANY($1) AND to_jsonb(t)::text = ANY($2)', p_tabela, v_primeira) USING p_primeiras, p_linhas;
  GET DIAGNOSTICS apagadas = ROW_COUNT;
  -- Lines of the batch that are STILL there (identical): zero means the batch is done, also when a previous run already removed part of it (resume).
  EXECUTE format('SELECT count(*) FROM public.%I t WHERE t.%I = ANY($1) AND to_jsonb(t)::text = ANY($2)', p_tabela, v_primeira) INTO restantes USING p_primeiras, p_linhas;
  RETURN NEXT;
END
$$;

CREATE OR REPLACE FUNCTION arquivamento_restaurar(p_tabela text, p_primeiras uuid[], p_linhas text[])
RETURNS TABLE (inseridas bigint, identicas bigint, faltantes bigint)
LANGUAGE plpgsql SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
  v_primeira text;
  v_no_arquivo text[];
  v_colunas text;
  v_novas text[];
  v_mesma_chave text;
  v_contar text;
  v_antes bigint;
BEGIN
  CASE p_tabela
    WHEN 'comandas', 'rodadas', 'itens_comanda', 'pagamentos', 'estornos_pagamento', 'descontos_comanda', 'divisoes', 'outbox_eventos', 'avisos', 'pedidos_de_preparo', 'transicoes_de_preparo', 'trabalhos_de_impressao' THEN v_primeira := 'id';
    WHEN 'item_opcoes', 'item_consumos', 'calendario_lembretes', 'itens_de_preparo' THEN v_primeira := 'item_id';
    WHEN 'divisao_partes' THEN v_primeira := 'divisao_id';
    WHEN 'reenvios_de_preparo' THEN v_primeira := 'acao_id';
    ELSE
      RAISE EXCEPTION 'tabela fora do arquivamento: %', p_tabela USING ERRCODE = '42501';
  END CASE;

  -- Every line of a file has the same keys (one export writes the whole row, nulls included), so the first one tells the columns the table had.
  SELECT array_agg(k) INTO v_no_arquivo FROM jsonb_object_keys(p_linhas[1]::jsonb) AS k;
  SELECT string_agg(quote_ident(a.attname), ', ' ORDER BY a.attnum) FILTER (WHERE a.attname = ANY(v_no_arquivo) AND a.attgenerated = ''),
         coalesce(array_agg(a.attname::text) FILTER (WHERE a.attname <> ALL(v_no_arquivo)), '{}')
    INTO v_colunas, v_novas
    FROM pg_attribute a WHERE a.attrelid = format('public.%I', p_tabela)::regclass AND a.attnum > 0 AND NOT a.attisdropped;
  SELECT string_agg(format('t.%1$I = r.%1$I', a.attname), ' AND ') INTO v_mesma_chave
    FROM pg_index i JOIN pg_attribute a ON a.attrelid = i.indrelid AND a.attnum = ANY(i.indkey) WHERE i.indrelid = format('public.%I', p_tabela)::regclass AND i.indisprimary;

  v_contar := format('SELECT count(*) FROM public.%I t WHERE t.%I = ANY($1) AND (to_jsonb(t) - $3)::text = ANY($2)', p_tabela, v_primeira);
  EXECUTE v_contar INTO v_antes USING p_primeiras, p_linhas, v_novas;
  EXECUTE format('INSERT INTO public.%1$I (%2$s) SELECT %2$s FROM jsonb_populate_recordset(NULL::public.%1$I, (SELECT jsonb_agg(l::jsonb) FROM unnest($1) AS l)) ON CONFLICT DO NOTHING', p_tabela, v_colunas) USING p_linhas;
  GET DIAGNOSTICS inseridas = ROW_COUNT;
  EXECUTE v_contar INTO identicas USING p_primeiras, p_linhas, v_novas;
  identicas := identicas - v_antes;
  EXECUTE format('SELECT count(*) FROM jsonb_populate_recordset(NULL::public.%1$I, (SELECT jsonb_agg(l::jsonb) FROM unnest($1) AS l)) r WHERE NOT EXISTS (SELECT 1 FROM public.%1$I t WHERE %2$s)', p_tabela, v_mesma_chave)
    INTO faltantes USING p_linhas;
  RETURN NEXT;
END
$$;
