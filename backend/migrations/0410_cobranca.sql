-- F4-0287: cobranca manual (decisao 4 da spec: manual agora, atras de uma porta que um provedor implemente depois). Tres coisas:
-- 1) pagamentos registrados pela plataforma (dado da plataforma, sem RLS, como as tabelas de 0350): o papel da plataforma so LE; a gravacao e a renovacao do periodo pago na linha da organizacao
--    acontecem juntas em UMA funcao SECURITY DEFINER (uma transacao: nao ha pagamento sem periodo renovado nem periodo renovado sem pagamento);
-- 2) ajustes de cobranca (desconto pontual de UMA cobranca, a do vencimento vigente), so SELECT e INSERT para o papel da plataforma;
-- 3) a coluna por plano da matriz de funcionalidades (ficou de fora de F4-0283/F4-0285): regra de funcionalidade por plano.

-- 1) Pagamentos. Nunca mudam nem somem (sem UPDATE e sem DELETE para ninguem alem do dono). A referencia (id do Pix, numero do boleto) e unica por organizacao: registrar o mesmo pagamento duas vezes e recusado.
CREATE TABLE plataforma_pagamentos (
  id               uuid        PRIMARY KEY,
  organizacao_id   uuid        NOT NULL,
  valor_centavos   bigint      NOT NULL CHECK (valor_centavos > 0),
  moeda            text        NOT NULL CHECK (moeda = 'BRL'),
  pago_em          date        NOT NULL,
  referencia       text        NOT NULL CHECK (length(referencia) BETWEEN 1 AND 120),
  observacao       text        CHECK (length(observacao) <= 500),
  estado_antes     text        NOT NULL,
  estado_depois    text        NOT NULL,
  periodo_antes    timestamptz,
  periodo_depois   timestamptz NOT NULL,
  administrador_id uuid        NOT NULL REFERENCES plataforma_administradores (id),
  registrado_em    timestamptz NOT NULL
);
CREATE UNIQUE INDEX plataforma_pagamentos_referencia ON plataforma_pagamentos (organizacao_id, referencia);
CREATE INDEX plataforma_pagamentos_recentes ON plataforma_pagamentos (registrado_em DESC, id);
REVOKE ALL ON plataforma_pagamentos FROM PUBLIC;
REVOKE ALL ON plataforma_pagamentos FROM flow4tech_app;
GRANT SELECT ON plataforma_pagamentos TO flow4tech_plataforma;

-- 2) Ajustes: o valor de UMA cobranca (a que vence em `vencimento`, o periodo pago vigente) abaixo do preco do plano, ate o limite [L] do perfil (decidido no codigo). Um por cobranca.
CREATE TABLE plataforma_ajustes_de_cobranca (
  id                      uuid        PRIMARY KEY,
  organizacao_id          uuid        NOT NULL,
  vencimento              timestamptz NOT NULL,
  preco_centavos          bigint      NOT NULL CHECK (preco_centavos > 0),
  valor_centavos          bigint      NOT NULL CHECK (valor_centavos >= 0),
  moeda                   text        NOT NULL CHECK (moeda = 'BRL'),
  percentual              integer     NOT NULL CHECK (percentual BETWEEN 1 AND 100),
  motivo                  text        NOT NULL CHECK (length(motivo) BETWEEN 1 AND 500),
  administrador_id        uuid        NOT NULL REFERENCES plataforma_administradores (id),
  criado_em               timestamptz NOT NULL,
  CHECK (valor_centavos < preco_centavos)
);
CREATE UNIQUE INDEX plataforma_ajustes_de_cobranca_vencimento ON plataforma_ajustes_de_cobranca (organizacao_id, vencimento);
REVOKE ALL ON plataforma_ajustes_de_cobranca FROM PUBLIC;
REVOKE ALL ON plataforma_ajustes_de_cobranca FROM flow4tech_app;
GRANT SELECT, INSERT ON plataforma_ajustes_de_cobranca TO flow4tech_plataforma;

-- A UNICA porta que registra um pagamento: confere o estado e o periodo esperados (dois cliques ao mesmo tempo: so um vale, o outro recebe 'estado-mudou'), recusa a referencia ja usada, recusa a
-- trava de emergencia antiga (suspensa_em: so o super a tira), grava o instantaneo novo (a regra pura do codigo decide os valores) na linha da organizacao sob o contexto DELA e insere o pagamento.
-- Respostas: 'feito', 'referencia-ja-registrada', 'estado-mudou'.
CREATE FUNCTION plataforma_registrar_pagamento(
  p_pagamento uuid, p_id uuid, p_estado_esperado text, p_periodo_esperado timestamptz,
  p_estado text, p_modo text, p_desde timestamptz, p_motivo text, p_periodo_pago_ate timestamptz, p_excecao_ate timestamptz,
  p_valor bigint, p_moeda text, p_pago_em date, p_referencia text, p_observacao text, p_administrador uuid, p_em timestamptz)
RETURNS text
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
  anterior text := coalesce(current_setting('app.organizacao_id', true), '');
  n integer;
BEGIN
  IF EXISTS (SELECT 1 FROM public.plataforma_pagamentos WHERE organizacao_id = p_id AND referencia = p_referencia) THEN
    RETURN 'referencia-ja-registrada';
  END IF;

  PERFORM set_config('app.organizacao_id', p_id::text, true);
  UPDATE public.organizacoes
     SET assinatura_estado = p_estado, assinatura_modo = p_modo, assinatura_desde = p_desde, assinatura_motivo = left(p_motivo, 500),
         periodo_pago_ate = p_periodo_pago_ate, excecao_ate = p_excecao_ate
   WHERE id = p_id AND assinatura_estado = p_estado_esperado AND assinatura_estado IN ('ativa', 'suspensa') AND p_estado IN ('ativa', 'suspensa')
     AND periodo_pago_ate IS NOT DISTINCT FROM p_periodo_esperado AND suspensa_em IS NULL;
  GET DIAGNOSTICS n = ROW_COUNT;
  PERFORM set_config('app.organizacao_id', anterior, true);
  IF n = 0 THEN
    RETURN 'estado-mudou';
  END IF;

  INSERT INTO public.plataforma_pagamentos (id, organizacao_id, valor_centavos, moeda, pago_em, referencia, observacao, estado_antes, estado_depois, periodo_antes, periodo_depois, administrador_id, registrado_em)
  VALUES (p_pagamento, p_id, p_valor, p_moeda, p_pago_em, p_referencia, p_observacao, p_estado_esperado, p_estado, p_periodo_esperado, p_periodo_pago_ate, p_administrador, p_em);
  RETURN 'feito';
END
$$;

REVOKE ALL ON FUNCTION plataforma_registrar_pagamento(uuid, uuid, text, timestamptz, text, text, timestamptz, text, timestamptz, timestamptz, bigint, text, date, text, text, uuid, timestamptz) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION plataforma_registrar_pagamento(uuid, uuid, text, timestamptz, text, text, timestamptz, text, timestamptz, timestamptz, bigint, text, date, text, text, uuid, timestamptz) TO flow4tech_plataforma;

-- 3) Regra de funcionalidade por PLANO: vale para as organizacoes do plano, abaixo da regra da organizacao e da excecao da unidade e acima da regra para todas. Plano e organizacao nao se misturam numa regra.
ALTER TABLE plataforma_funcionalidades
  ADD COLUMN plano_id uuid REFERENCES plataforma_planos (id),
  ADD CONSTRAINT plataforma_funcionalidades_plano_sem_organizacao CHECK (plano_id IS NULL OR organizacao_id IS NULL);
DROP INDEX plataforma_funcionalidades_nivel;
CREATE UNIQUE INDEX plataforma_funcionalidades_nivel
  ON plataforma_funcionalidades (funcionalidade, COALESCE(organizacao_id, '00000000-0000-0000-0000-000000000000'::uuid), COALESCE(unidade_id, '00000000-0000-0000-0000-000000000000'::uuid), COALESCE(plano_id, '00000000-0000-0000-0000-000000000000'::uuid));
