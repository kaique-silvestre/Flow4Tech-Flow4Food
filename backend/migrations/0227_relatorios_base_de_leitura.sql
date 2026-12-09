-- Base de leitura dos relatorios (F4-0227): pre-agregados por dia e unidade, alimentados pelos eventos do outbox. NADA aqui e fonte de verdade: tudo se reconstroi
-- repetindo os eventos (a reconstrucao apaga estas tres tabelas da organizacao e reaplica outbox_eventos). Cada evento cai no dia operacional em que OCORREU, entao um
-- estorno de ontem aparece hoje e o dia passado nunca muda. Sem chaves estrangeiras para as tabelas operacionais: o modulo le so eventos e as consultas nunca as tocam.
--   relatorio_vendas_dia   uma linha por (unidade, dia, operador, metodo): pagamentos e estornos com valores em centavos (estornado_centavos positivo).
--   relatorio_pagamentos   de onde veio cada pagamento (comanda, unidade, metodo): o estorno nao carrega o metodo, e o filtro por metodo do historico precisa dele.
--   relatorio_comandas     uma linha por comanda para o historico; dia = dia da abertura enquanto aberta, do fechamento ou cancelamento depois.
CREATE TABLE relatorio_vendas_dia (
  organizacao_id    uuid   NOT NULL REFERENCES organizacoes (id),
  unidade_id        uuid   NOT NULL,
  dia               date   NOT NULL,
  operador_id       uuid   NOT NULL,
  metodo            text   NOT NULL,
  pagamentos        integer NOT NULL DEFAULT 0 CHECK (pagamentos >= 0),
  aplicado_centavos bigint NOT NULL DEFAULT 0,
  gorjeta_centavos  bigint NOT NULL DEFAULT 0,
  estornos          integer NOT NULL DEFAULT 0 CHECK (estornos >= 0),
  estornado_centavos bigint NOT NULL DEFAULT 0,
  PRIMARY KEY (organizacao_id, unidade_id, dia, operador_id, metodo)
);

CREATE TABLE relatorio_pagamentos (
  organizacao_id uuid NOT NULL REFERENCES organizacoes (id),
  pagamento_id   uuid NOT NULL,
  comanda_id     uuid NOT NULL,
  unidade_id     uuid NOT NULL,
  metodo         text NOT NULL,
  PRIMARY KEY (organizacao_id, pagamento_id)
);
CREATE INDEX relatorio_pagamentos_por_comanda ON relatorio_pagamentos (organizacao_id, comanda_id);

CREATE TABLE relatorio_comandas (
  organizacao_id  uuid NOT NULL REFERENCES organizacoes (id),
  comanda_id      uuid NOT NULL,
  unidade_id      uuid NOT NULL,
  numero          integer NOT NULL,
  estado          text NOT NULL DEFAULT 'aberta' CHECK (estado IN ('aberta', 'fechada', 'cancelada')),
  dia             date NOT NULL,
  garcom_id       uuid,
  encerrada_por   uuid,
  total_centavos  bigint,
  aberta_em       timestamptz,
  encerrada_em    timestamptz,
  PRIMARY KEY (organizacao_id, comanda_id)
);
CREATE INDEX relatorio_comandas_por_dia ON relatorio_comandas (organizacao_id, unidade_id, dia, estado);

ALTER TABLE relatorio_vendas_dia ENABLE ROW LEVEL SECURITY;
ALTER TABLE relatorio_vendas_dia FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON relatorio_vendas_dia
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

ALTER TABLE relatorio_pagamentos ENABLE ROW LEVEL SECURITY;
ALTER TABLE relatorio_pagamentos FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON relatorio_pagamentos
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

ALTER TABLE relatorio_comandas ENABLE ROW LEVEL SECURITY;
ALTER TABLE relatorio_comandas FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON relatorio_comandas
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE TRUNCATE, REFERENCES, TRIGGER ON relatorio_vendas_dia, relatorio_pagamentos, relatorio_comandas FROM flow4tech_app;
REVOKE ALL ON relatorio_vendas_dia, relatorio_pagamentos, relatorio_comandas FROM PUBLIC;
