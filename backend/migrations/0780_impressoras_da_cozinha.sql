-- Cozinha (F4-0331): the printers of a unit and the papers they owe (ADR 039).
--   impressoras             one row per printer of the unit. "largura" is the paper in millimetres. estacao_vista_em: last time a printing station (a browser left open) was listening for it. alerta_id: the
--                           paper that opened the alert standing now (NULL = the printer is fine), so a printer that is off tells the manager once, not once per order.
--   impressoras_pracas      the stations a printer serves; NO row = every station, also an order without one.
--   trabalhos_de_impressao  one row per paper: pendente -> entregue (a station took it) -> confirmado, or falhou (nobody confirmed in time). Handing out is a conditional change of the row, so a paper goes to
--                           ONE station however many are open or reconnect. "tentativa" grows only when a person asks for the paper again.
--   impressao_unidades      registry of the units with a printer, so the round that looks for late papers can visit each one under its own context. Same shape as 0085 and 0260: ids only.
CREATE TABLE impressoras (
  id               uuid        PRIMARY KEY,
  organizacao_id   uuid        NOT NULL,
  unidade_id       uuid        NOT NULL,
  nome             text        NOT NULL CHECK (length(nome) BETWEEN 1 AND 40),
  largura          integer     NOT NULL CHECK (largura IN (58, 80)),
  ativa            boolean     NOT NULL DEFAULT true,
  criada_em        timestamptz NOT NULL,
  estacao_vista_em timestamptz,
  alerta_id        uuid,
  UNIQUE (organizacao_id, id),
  FOREIGN KEY (organizacao_id, unidade_id) REFERENCES unidades (organizacao_id, id)
);

CREATE UNIQUE INDEX impressoras_nome_por_unidade ON impressoras (organizacao_id, unidade_id, lower(nome));

CREATE TABLE impressoras_pracas (
  organizacao_id uuid NOT NULL,
  impressora_id  uuid NOT NULL,
  praca_id       uuid NOT NULL,
  PRIMARY KEY (organizacao_id, impressora_id, praca_id),
  FOREIGN KEY (organizacao_id, impressora_id) REFERENCES impressoras (organizacao_id, id),
  FOREIGN KEY (organizacao_id, praca_id) REFERENCES pracas (organizacao_id, id)
);

CREATE TABLE trabalhos_de_impressao (
  id              uuid        PRIMARY KEY,
  organizacao_id  uuid        NOT NULL,
  unidade_id      uuid        NOT NULL,
  impressora_id   uuid        NOT NULL,
  pedido_id       uuid        NOT NULL,
  tipo            text        NOT NULL CHECK (tipo IN ('pedido', 'cancelamento', 'reenvio')),
  -- One line of paper per line; its first character says the size: '!' large (half the columns), ' ' normal.
  conteudo        text        NOT NULL,
  largura         integer     NOT NULL CHECK (largura IN (58, 80)),
  estado          text        NOT NULL CHECK (estado IN ('pendente', 'entregue', 'confirmado', 'falhou')),
  tentativa       integer     NOT NULL DEFAULT 1 CHECK (tentativa >= 1),
  estacao_id      uuid,
  criado_em       timestamptz NOT NULL,
  enfileirado_em  timestamptz NOT NULL,
  entregue_em     timestamptz,
  confirmado_em   timestamptz,
  UNIQUE (organizacao_id, id),
  CHECK (estado <> 'entregue' OR (estacao_id IS NOT NULL AND entregue_em IS NOT NULL)),
  CHECK ((estado = 'confirmado') = (confirmado_em IS NOT NULL)),
  FOREIGN KEY (organizacao_id, unidade_id) REFERENCES unidades (organizacao_id, id),
  FOREIGN KEY (organizacao_id, impressora_id) REFERENCES impressoras (organizacao_id, id),
  FOREIGN KEY (organizacao_id, pedido_id) REFERENCES pedidos_de_preparo (organizacao_id, id)
);

CREATE INDEX trabalhos_de_impressao_por_pedido ON trabalhos_de_impressao (organizacao_id, pedido_id);
-- What a station still has to print, and what the round looks at: small whatever the history grows to.
CREATE INDEX trabalhos_de_impressao_abertos ON trabalhos_de_impressao (organizacao_id, unidade_id, impressora_id) WHERE estado IN ('pendente', 'entregue');
CREATE INDEX trabalhos_de_impressao_falhos ON trabalhos_de_impressao (organizacao_id, unidade_id) WHERE estado = 'falhou';
CREATE INDEX trabalhos_de_impressao_ultimo ON trabalhos_de_impressao (organizacao_id, impressora_id, confirmado_em) WHERE estado = 'confirmado';

ALTER TABLE impressoras ENABLE ROW LEVEL SECURITY;
ALTER TABLE impressoras FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON impressoras
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

ALTER TABLE impressoras_pracas ENABLE ROW LEVEL SECURITY;
ALTER TABLE impressoras_pracas FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON impressoras_pracas
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

ALTER TABLE trabalhos_de_impressao ENABLE ROW LEVEL SECURITY;
ALTER TABLE trabalhos_de_impressao FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON trabalhos_de_impressao
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

-- A printer is switched off, never deleted; a paper keeps its history.
REVOKE DELETE, TRUNCATE, REFERENCES, TRIGGER ON impressoras, trabalhos_de_impressao FROM flow4tech_app;
REVOKE TRUNCATE, REFERENCES, TRIGGER ON impressoras_pracas FROM flow4tech_app;
REVOKE ALL ON impressoras, impressoras_pracas, trabalhos_de_impressao FROM PUBLIC;

CREATE TABLE impressao_unidades (
  organizacao_id uuid NOT NULL,
  unidade_id     uuid NOT NULL,
  PRIMARY KEY (organizacao_id, unidade_id),
  FOREIGN KEY (organizacao_id, unidade_id) REFERENCES unidades (organizacao_id, id)
);
REVOKE ALL ON impressao_unidades FROM PUBLIC;
REVOKE ALL ON impressao_unidades FROM flow4tech_app;

CREATE FUNCTION impressao_registrar_unidade()
RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp
AS $$
BEGIN
  IF NEW.organizacao_id IS DISTINCT FROM public.app_organizacao_id() THEN
    RAISE EXCEPTION 'impressora fora do contexto da organizacao' USING ERRCODE = '42501';
  END IF;
  INSERT INTO public.impressao_unidades (organizacao_id, unidade_id) VALUES (NEW.organizacao_id, NEW.unidade_id) ON CONFLICT DO NOTHING;
  RETURN NULL;
END
$$;

CREATE TRIGGER impressoras_registrar_unidade
  AFTER INSERT ON impressoras
  FOR EACH ROW EXECUTE FUNCTION impressao_registrar_unidade();

CREATE FUNCTION impressao_unidades_com_impressora()
RETURNS TABLE (o_organizacao_id uuid, o_unidade_id uuid)
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp
AS $$
BEGIN
  IF public.app_organizacao_id() IS NOT NULL THEN
    RAISE EXCEPTION 'a descoberta de unidades nao roda dentro de um contexto de organizacao' USING ERRCODE = '42501';
  END IF;
  RETURN QUERY SELECT r.organizacao_id, r.unidade_id FROM public.impressao_unidades r ORDER BY r.organizacao_id, r.unidade_id;
END
$$;

REVOKE ALL ON FUNCTION impressao_registrar_unidade() FROM PUBLIC;
REVOKE ALL ON FUNCTION impressao_unidades_com_impressora() FROM PUBLIC;
GRANT EXECUTE ON FUNCTION impressao_unidades_com_impressora() TO flow4tech_app;
