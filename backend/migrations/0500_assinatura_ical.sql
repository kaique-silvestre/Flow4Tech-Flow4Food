-- Read-only iCal subscription of the calendar (F4-0312, ADR-028).
--   calendario_assinaturas        one address per person: only the SHA-256 of a 256-bit token is stored; revocable (revogado_em), at most one live per person (a new one revokes the old).
--   calendario_assinatura_hashes  ids only, no RLS, no privilege for the application role (same shape as identidade_emails): token hash -> organization, so the PUBLIC route (no session, no
--                                 organization in the address) can find the person. Written by a trigger, read by ONE SECURITY DEFINER function.
CREATE TABLE calendario_assinaturas (
  organizacao_id uuid        NOT NULL REFERENCES organizacoes (id),
  id             uuid        NOT NULL,
  usuario_id     uuid        NOT NULL,
  token_hash     bytea       NOT NULL CHECK (length(token_hash) = 32),
  criado_em      timestamptz NOT NULL,
  revogado_em    timestamptz,
  PRIMARY KEY (organizacao_id, id),
  UNIQUE (organizacao_id, token_hash),
  FOREIGN KEY (organizacao_id, usuario_id) REFERENCES contas (organizacao_id, id)
);
CREATE UNIQUE INDEX calendario_assinaturas_viva ON calendario_assinaturas (organizacao_id, usuario_id) WHERE revogado_em IS NULL;

ALTER TABLE calendario_assinaturas ENABLE ROW LEVEL SECURITY;
ALTER TABLE calendario_assinaturas FORCE ROW LEVEL SECURITY;
CREATE POLICY isolamento ON calendario_assinaturas
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

CREATE TABLE calendario_assinatura_hashes (
  token_hash     bytea PRIMARY KEY CHECK (length(token_hash) = 32),
  organizacao_id uuid  NOT NULL REFERENCES organizacoes (id),
  assinatura_id  uuid  NOT NULL
);
REVOKE ALL ON calendario_assinatura_hashes FROM PUBLIC;
REVOKE ALL ON calendario_assinatura_hashes FROM flow4tech_app;

CREATE FUNCTION calendario_ical_registrar()
RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp
AS $$
BEGIN
  IF NEW.organizacao_id IS DISTINCT FROM public.app_organizacao_id() THEN
    RAISE EXCEPTION 'assinatura fora do contexto da organizacao' USING ERRCODE = '42501';
  END IF;
  INSERT INTO public.calendario_assinatura_hashes (token_hash, organizacao_id, assinatura_id) VALUES (NEW.token_hash, NEW.organizacao_id, NEW.id);
  RETURN NULL;
END
$$;

CREATE TRIGGER calendario_assinaturas_registrar
  AFTER INSERT ON calendario_assinaturas
  FOR EACH ROW EXECUTE FUNCTION calendario_ical_registrar();

-- Pre-session lookup (the public feed). Exact hash in; one row per unit of the person out, ONLY when the subscription is live, the account is active and the organization is not suspended,
-- blocked or closed: any other case returns nothing, so a wrong, revoked, deactivated or suspended answer is the same. Works under RLS of the organization the registry names (set locally,
-- cleared at the end) and refuses to run inside an organization context. Returns ids only; permissions are read again by the caller on every access.
CREATE FUNCTION calendario_ical_localizar(p_hash bytea)
RETURNS TABLE (o_organizacao_id uuid, o_usuario_id uuid, o_assinatura_id uuid, o_unidade_id uuid)
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
  v_organizacao uuid;
  v_assinatura uuid;
BEGIN
  IF public.app_organizacao_id() IS NOT NULL THEN
    RAISE EXCEPTION 'pre-autenticacao nao roda dentro de um contexto de organizacao' USING ERRCODE = '42501';
  END IF;
  IF p_hash IS NULL OR length(p_hash) <> 32 THEN
    RETURN;
  END IF;
  SELECT h.organizacao_id, h.assinatura_id INTO v_organizacao, v_assinatura FROM public.calendario_assinatura_hashes h WHERE h.token_hash = p_hash;
  IF NOT FOUND THEN
    RETURN;
  END IF;
  PERFORM pg_catalog.set_config('app.organizacao_id', v_organizacao::text, true);
  RETURN QUERY
    SELECT a.organizacao_id, a.usuario_id, a.id, u.unidade_id
      FROM public.calendario_assinaturas a
      JOIN public.contas c ON c.organizacao_id = a.organizacao_id AND c.id = a.usuario_id AND c.ativa
      JOIN public.organizacoes o ON o.id = a.organizacao_id AND o.suspensa_em IS NULL AND o.assinatura_estado IN ('em_teste', 'ativa')
      JOIN public.usuario_unidades u ON u.organizacao_id = a.organizacao_id AND u.usuario_id = a.usuario_id
     WHERE a.organizacao_id = v_organizacao AND a.id = v_assinatura AND a.revogado_em IS NULL
     ORDER BY u.unidade_id;
  PERFORM pg_catalog.set_config('app.organizacao_id', '', true);
END
$$;

REVOKE ALL ON FUNCTION calendario_ical_registrar() FROM PUBLIC;
REVOKE ALL ON FUNCTION calendario_ical_localizar(bytea) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION calendario_ical_localizar(bytea) TO flow4tech_app;
