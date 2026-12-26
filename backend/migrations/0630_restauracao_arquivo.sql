-- Restoration of an archived month (F4-0319, ADR-036). The cold file is the source of truth; this file only gives the routine its request register and the one door that puts lines back.
--   restauracoes_arquivo   one row per (organization, category, month): the request (`pedida`), the restoration done with its deadline (`restaurada`, the routine archives the month again after `expira_em`) or the
--                          refusal of a file that does not match its register (`falhou`). No DELETE for the application role.
--   arquivamento_restaurar puts the lines of ONE whitelisted table back with their own ids (jsonb_populate_recordset of the line read from the verified file), under the caller's RLS (SECURITY INVOKER: the
--                          application role already has INSERT on these tables and the append-only ones stay append-only). A line already there is left alone (idempotent); returns how many were inserted and how many of the
--                          batch are now present IDENTICAL to the file (the caller rolls back when that is not all of them).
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
RETURNS TABLE (inseridas bigint, presentes bigint)
LANGUAGE plpgsql SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
  v_primeira text;
BEGIN
  CASE p_tabela
    WHEN 'comandas', 'rodadas', 'itens_comanda', 'pagamentos', 'estornos_pagamento', 'descontos_comanda', 'divisoes', 'outbox_eventos', 'avisos' THEN v_primeira := 'id';
    WHEN 'item_opcoes', 'item_consumos', 'calendario_lembretes' THEN v_primeira := 'item_id';
    WHEN 'divisao_partes' THEN v_primeira := 'divisao_id';
    ELSE
      RAISE EXCEPTION 'tabela fora do arquivamento: %', p_tabela USING ERRCODE = '42501';
  END CASE;
  EXECUTE format('INSERT INTO public.%1$I SELECT * FROM jsonb_populate_recordset(NULL::public.%1$I, (SELECT jsonb_agg(l::jsonb) FROM unnest($1) AS l)) ON CONFLICT DO NOTHING', p_tabela) USING p_linhas;
  GET DIAGNOSTICS inseridas = ROW_COUNT;
  EXECUTE format('SELECT count(*) FROM public.%I t WHERE t.%I = ANY($1) AND to_jsonb(t)::text = ANY($2)', p_tabela, v_primeira) INTO presentes USING p_primeiras, p_linhas;
  RETURN NEXT;
END
$$;

REVOKE ALL ON FUNCTION arquivamento_restaurar(text, uuid[], text[]) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION arquivamento_restaurar(text, uuid[], text[]) TO flow4tech_app;
