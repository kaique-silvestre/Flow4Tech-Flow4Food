-- Resumo do dia (F4-0236). Um resumo por (unidade, dia operacional), gerado uma vez ao fechar o dia; a chave primaria e a garantia de que um job repetido nao gera de novo.
-- `conteudo` guarda os numeros completos (inclusive custo); quem le recebe so as secoes que a permissao dele cobre. Nenhum dado pessoal de cliente entra: so totais, formas de
-- pagamento, caixa e itens de estoque. Append-only: o app tem SELECT e INSERT.
CREATE TABLE resumos_do_dia (
  organizacao_id uuid        NOT NULL REFERENCES organizacoes (id),
  unidade_id     uuid        NOT NULL,
  dia            date        NOT NULL,
  gerado_em      timestamptz NOT NULL,
  conteudo       jsonb       NOT NULL,
  PRIMARY KEY (organizacao_id, unidade_id, dia),
  FOREIGN KEY (organizacao_id, unidade_id) REFERENCES unidades (organizacao_id, id)
);

-- Quem recebe o resumo da unidade: as secoes que escolheu (texto separado por virgula, ordem do catalogo) e se quer tambem por e-mail. A central mostra o resumo a quem tem a permissao.
CREATE TABLE resumo_do_dia_destinatarios (
  organizacao_id uuid        NOT NULL REFERENCES organizacoes (id),
  unidade_id     uuid        NOT NULL,
  conta_id       uuid        NOT NULL,
  secoes         text        NOT NULL,
  por_email      boolean     NOT NULL,
  atualizado_por uuid        NOT NULL,
  atualizado_em  timestamptz NOT NULL,
  PRIMARY KEY (organizacao_id, unidade_id, conta_id),
  FOREIGN KEY (organizacao_id, unidade_id) REFERENCES unidades (organizacao_id, id)
);

-- Uma linha por e-mail a entregar: criada na mesma transacao que grava o resumo, marcada ao enviar. Pendente (enviado_em nulo) e tentado de novo na proxima rodada.
CREATE TABLE resumo_do_dia_envios (
  organizacao_id uuid        NOT NULL REFERENCES organizacoes (id),
  unidade_id     uuid        NOT NULL,
  dia            date        NOT NULL,
  conta_id       uuid        NOT NULL,
  enviado_em     timestamptz,
  PRIMARY KEY (organizacao_id, unidade_id, dia, conta_id),
  FOREIGN KEY (organizacao_id, unidade_id, dia) REFERENCES resumos_do_dia (organizacao_id, unidade_id, dia)
);

ALTER TABLE resumos_do_dia ENABLE ROW LEVEL SECURITY;
ALTER TABLE resumos_do_dia FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON resumos_do_dia
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

ALTER TABLE resumo_do_dia_destinatarios ENABLE ROW LEVEL SECURITY;
ALTER TABLE resumo_do_dia_destinatarios FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON resumo_do_dia_destinatarios
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

ALTER TABLE resumo_do_dia_envios ENABLE ROW LEVEL SECURITY;
ALTER TABLE resumo_do_dia_envios FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON resumo_do_dia_envios
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE TRUNCATE, REFERENCES, TRIGGER ON resumos_do_dia, resumo_do_dia_destinatarios, resumo_do_dia_envios FROM flow4tech_app;
REVOKE UPDATE, DELETE ON resumos_do_dia FROM flow4tech_app;
REVOKE DELETE ON resumo_do_dia_envios FROM flow4tech_app;
REVOKE ALL ON resumos_do_dia, resumo_do_dia_destinatarios, resumo_do_dia_envios FROM PUBLIC;

-- Quais unidades tem vendas, para o job visitar cada uma sob o proprio contexto (mesma forma do registro de alertas de estoque, 0085): so ids, sem privilegio para o app,
-- escrito por gatilho e lido por funcao SECURITY DEFINER que se recusa a rodar dentro de um contexto de organizacao.
CREATE TABLE resumo_do_dia_unidades (
  organizacao_id uuid NOT NULL REFERENCES organizacoes (id),
  unidade_id     uuid NOT NULL,
  PRIMARY KEY (organizacao_id, unidade_id)
);
REVOKE ALL ON resumo_do_dia_unidades FROM PUBLIC;
REVOKE ALL ON resumo_do_dia_unidades FROM flow4tech_app;

CREATE FUNCTION resumo_do_dia_registrar_unidade()
RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp
AS $$
BEGIN
  IF NEW.organizacao_id IS DISTINCT FROM public.app_organizacao_id() THEN
    RAISE EXCEPTION 'venda fora do contexto da organizacao' USING ERRCODE = '42501';
  END IF;
  INSERT INTO public.resumo_do_dia_unidades (organizacao_id, unidade_id) VALUES (NEW.organizacao_id, NEW.unidade_id) ON CONFLICT DO NOTHING;
  RETURN NULL;
END
$$;

CREATE TRIGGER relatorio_vendas_dia_registrar_unidade
  AFTER INSERT ON relatorio_vendas_dia
  FOR EACH ROW EXECUTE FUNCTION resumo_do_dia_registrar_unidade();

CREATE FUNCTION resumo_do_dia_unidades_com_vendas()
RETURNS TABLE (o_organizacao_id uuid, o_unidade_id uuid)
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp
AS $$
BEGIN
  IF public.app_organizacao_id() IS NOT NULL THEN
    RAISE EXCEPTION 'a descoberta de unidades nao roda dentro de um contexto de organizacao' USING ERRCODE = '42501';
  END IF;
  RETURN QUERY SELECT r.organizacao_id, r.unidade_id FROM public.resumo_do_dia_unidades r ORDER BY r.organizacao_id, r.unidade_id;
END
$$;

REVOKE ALL ON FUNCTION resumo_do_dia_registrar_unidade() FROM PUBLIC;
REVOKE ALL ON FUNCTION resumo_do_dia_unidades_com_vendas() FROM PUBLIC;
GRANT EXECUTE ON FUNCTION resumo_do_dia_unidades_com_vendas() TO flow4tech_app;

-- Unidades que ja venderam antes desta migracao. Com a credencial dona sem BYPASSRLS a RLS forcada esconde as linhas e nada e inserido; o gatilho cobre as vendas novas.
INSERT INTO resumo_do_dia_unidades (organizacao_id, unidade_id)
SELECT DISTINCT organizacao_id, unidade_id FROM relatorio_vendas_dia
ON CONFLICT DO NOTHING;
