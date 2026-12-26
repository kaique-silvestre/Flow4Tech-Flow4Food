-- Restoration of an archived month (F4-0319, ADR-036). The cold file is the source of truth; this file only gives the routine its request register and the one door that puts lines back.
--   restauracoes_arquivo   one row per (organization, category, month): the request (`pedida`), the restoration done with its deadline (`restaurada`, the routine archives the month again after `expira_em`) or the
--                          refusal (`falhou`: the file does not match its register or the database refused a line; nothing was inserted). No DELETE for the application role.
--   arquivamento_restaurar puts the lines of ONE whitelisted table back with their own ids (jsonb_populate_recordset of the line read from the verified file), under the caller's RLS (SECURITY INVOKER: the
--                          application role already has INSERT on these tables and the append-only ones stay append-only). Only the columns that are IN the file are written: a column added after the
--                          export takes its default (writing it would store NULL and make the month impossible to restore). A row whose primary key is already there is left alone (idempotent, and a row
--                          changed after the export is newer than the file). Returns how many rows were inserted, how many of them read back IDENTICAL to the file (new columns aside) and how many lines of
--                          the batch are missing from the table (refused by another unique key); the caller rolls back unless every inserted row is identical and none is missing.
CREATE TABLE restauracoes_arquivo (
  organizacao_id uuid        NOT NULL REFERENCES organizacoes (id),
  categoria      text        NOT NULL CHECK (categoria IN ('vendas')),
  mes            date        NOT NULL CHECK (mes = date_trunc('month', mes)::date),
  estado         text        NOT NULL CHECK (estado IN ('pedida', 'restaurada', 'falhou')),
  origem         text        NOT NULL CHECK (origem IN ('app', 'suporte')),
  solicitante    text        NOT NULL,
  pedida_em      timestamptz NOT NULL,
  restaurada_em  timestamptz,
  expira_em      timestamptz,
  PRIMARY KEY (organizacao_id, categoria, mes),
  CHECK ((estado = 'restaurada') = (restaurada_em IS NOT NULL AND expira_em IS NOT NULL))
);

ALTER TABLE restauracoes_arquivo ENABLE ROW LEVEL SECURITY;
ALTER TABLE restauracoes_arquivo FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON restauracoes_arquivo
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE DELETE, TRUNCATE, REFERENCES, TRIGGER ON restauracoes_arquivo FROM flow4tech_app;
REVOKE ALL ON restauracoes_arquivo FROM PUBLIC;

CREATE FUNCTION arquivamento_restaurar(p_tabela text, p_primeiras uuid[], p_linhas text[])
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
    WHEN 'comandas', 'rodadas', 'itens_comanda', 'pagamentos', 'estornos_pagamento', 'descontos_comanda', 'divisoes', 'outbox_eventos', 'avisos' THEN v_primeira := 'id';
    WHEN 'item_opcoes', 'item_consumos', 'calendario_lembretes' THEN v_primeira := 'item_id';
    WHEN 'divisao_partes' THEN v_primeira := 'divisao_id';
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

REVOKE ALL ON FUNCTION arquivamento_restaurar(text, uuid[], text[]) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION arquivamento_restaurar(text, uuid[], text[]) TO flow4tech_app;
