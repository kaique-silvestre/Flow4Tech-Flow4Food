-- Which organizations have warning rules (F4-0203), so the reconciliation job can visit each under its own context. Same shape as the outbox registry (0011): ids only, no RLS,
-- no privilege for the application role, written by a trigger and read by a SECURITY DEFINER function that refuses to run inside an organization context.
CREATE TABLE estoque_alerta_organizacoes (
  organizacao_id uuid PRIMARY KEY REFERENCES organizacoes (id)
);
REVOKE ALL ON estoque_alerta_organizacoes FROM PUBLIC;
REVOKE ALL ON estoque_alerta_organizacoes FROM flow4tech_app;

CREATE FUNCTION estoque_registrar_organizacao_com_alerta()
RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp
AS $$
BEGIN
  IF NEW.organizacao_id IS DISTINCT FROM public.app_organizacao_id() THEN
    RAISE EXCEPTION 'regra fora do contexto da organizacao' USING ERRCODE = '42501';
  END IF;
  INSERT INTO public.estoque_alerta_organizacoes (organizacao_id) VALUES (NEW.organizacao_id) ON CONFLICT DO NOTHING;
  RETURN NULL;
END
$$;

CREATE TRIGGER estoque_alerta_regras_registrar
  AFTER INSERT ON estoque_alerta_regras
  FOR EACH ROW EXECUTE FUNCTION estoque_registrar_organizacao_com_alerta();

CREATE FUNCTION estoque_organizacoes_com_alerta()
RETURNS TABLE (o_organizacao_id uuid)
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp
AS $$
BEGIN
  IF public.app_organizacao_id() IS NOT NULL THEN
    RAISE EXCEPTION 'a descoberta de organizacoes nao roda dentro de um contexto de organizacao' USING ERRCODE = '42501';
  END IF;
  RETURN QUERY SELECT r.organizacao_id FROM public.estoque_alerta_organizacoes r ORDER BY r.organizacao_id;
END
$$;

REVOKE ALL ON FUNCTION estoque_registrar_organizacao_com_alerta() FROM PUBLIC;
REVOKE ALL ON FUNCTION estoque_organizacoes_com_alerta() FROM PUBLIC;
GRANT EXECUTE ON FUNCTION estoque_organizacoes_com_alerta() TO flow4tech_app;
