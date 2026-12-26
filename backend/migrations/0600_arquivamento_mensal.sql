-- Monthly archiving (F4-0318, ADR-036). Nothing leaves the database before the cold file was read back and checked (count and hash); this file only gives the routine its register and its two doors.
--   arquivamentos          one row per (organization, category, month): `exportado` = the cold files are written and verified, `apagado` = the rows are gone from the database. `arquivos` lists, per table,
--                          the cold key, the row count and both hashes (the manifest the routine checks again before it deletes). No DELETE for the application role: the register is the proof.
--   arquivamento_exportar  reads ONE whitelisted table of the month as JSON lines (to_jsonb of each row), under the caller's RLS (SECURITY INVOKER).
--   arquivamento_apagar    the only way the application role deletes from the tables the routine archives, several of them append-only (no DELETE privilege). SECURITY DEFINER but the organization is the
--                          one of the session (RLS is FORCED, so the owner is filtered too); it deletes ONLY the rows whose first key is in the list AND whose current JSON equals one of the lines read back
--                          from the cold file, so a row changed or added after the export is never removed. It refuses to run unless the register of the month says `exportado`, and returns how many rows it deleted and how many lines of the batch remain (the caller rolls back when any remains).
CREATE TABLE arquivamentos (
  organizacao_id uuid        NOT NULL REFERENCES organizacoes (id),
  categoria      text        NOT NULL CHECK (categoria IN ('vendas')),
  mes            date        NOT NULL CHECK (mes = date_trunc('month', mes)::date),
  estado         text        NOT NULL CHECK (estado IN ('exportado', 'apagado')),
  arquivos       jsonb       NOT NULL,
  exportado_em   timestamptz NOT NULL,
  apagado_em     timestamptz,
  PRIMARY KEY (organizacao_id, categoria, mes),
  CHECK ((estado = 'apagado') = (apagado_em IS NOT NULL))
);

ALTER TABLE arquivamentos ENABLE ROW LEVEL SECURITY;
ALTER TABLE arquivamentos FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON arquivamentos
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE DELETE, TRUNCATE, REFERENCES, TRIGGER ON arquivamentos FROM flow4tech_app;
REVOKE ALL ON arquivamentos FROM PUBLIC;

CREATE FUNCTION arquivamento_exportar(p_tabela text, p_comandas uuid[], p_ini date, p_fim date)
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

CREATE FUNCTION arquivamento_apagar(p_tabela text, p_mes date, p_primeiras uuid[], p_linhas text[])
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
    WHEN 'comandas', 'rodadas', 'itens_comanda', 'pagamentos', 'estornos_pagamento', 'descontos_comanda', 'divisoes', 'outbox_eventos', 'avisos' THEN v_primeira := 'id';
    WHEN 'item_opcoes', 'item_consumos', 'calendario_lembretes' THEN v_primeira := 'item_id';
    WHEN 'divisao_partes' THEN v_primeira := 'divisao_id';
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

REVOKE ALL ON FUNCTION arquivamento_exportar(text, uuid[], date, date) FROM PUBLIC;
REVOKE ALL ON FUNCTION arquivamento_apagar(text, date, uuid[], text[]) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION arquivamento_exportar(text, uuid[], date, date) TO flow4tech_app;
GRANT EXECUTE ON FUNCTION arquivamento_apagar(text, date, uuid[], text[]) TO flow4tech_app;
