-- Relatorios de caixa, perdas, cortesias e CMV (F4-0229, ADR-025): mais quatro tabelas da base de leitura, alimentadas pelos eventos do outbox e reconstruidas
-- junto com as tres de 0227 (a reconstrucao apaga e reaplica). Nada aqui e fonte de verdade e nao ha chave estrangeira para tabela operacional.
--   relatorio_turnos_caixa     um turno por linha: `caixa.aberto` grava operador, fundo e abertura; `caixa.fechado` grava dia, esperado, contado, diferenca e situacao tal como o fechamento
--                              escreveu; `caixa.diferenca-aprovada` grava quem aprovou. `dia` so existe depois do fechamento.
--   relatorio_cortesias        uma linha por item dado de cortesia ou brinde (`comanda.item-cortesia|item-brinde`); `cancelada` quando o item ou a comanda foi cancelado.
--   relatorio_perdas           uma linha por baixa de estoque do tipo `saida-perda` (`estoque.movimentado`); `estornada` quando o movimento foi desfeito. valor_centavos e CUSTO
--                              (positivo): so sai com `relatorio:ver-custos`.
--   relatorio_itens_vendidos   uma linha por item vendido ao fechar a comanda (`comanda.itens-vendidos`), com o custo congelado no lancamento; custo_centavos nulo = produto sem ficha.
CREATE TABLE relatorio_turnos_caixa (
  organizacao_id    uuid   NOT NULL REFERENCES organizacoes (id),
  turno_id          uuid   NOT NULL,
  unidade_id        uuid   NOT NULL,
  operador_id       uuid   NOT NULL,
  dia               date,
  aberto_em         timestamptz,
  fechado_em        timestamptz,
  fundo_centavos    bigint,
  esperado_centavos bigint,
  contado_centavos  bigint,
  diferenca_centavos bigint,
  situacao          text,
  aprovado_por      uuid,
  motivo_aprovacao  text,
  PRIMARY KEY (organizacao_id, turno_id)
);
CREATE INDEX relatorio_turnos_caixa_por_dia ON relatorio_turnos_caixa (organizacao_id, unidade_id, dia);

CREATE TABLE relatorio_cortesias (
  organizacao_id uuid   NOT NULL REFERENCES organizacoes (id),
  item_id        uuid   NOT NULL,
  comanda_id     uuid   NOT NULL,
  unidade_id     uuid   NOT NULL,
  dia            date   NOT NULL,
  ocorrido_em    timestamptz NOT NULL,
  tipo           text   NOT NULL CHECK (tipo IN ('cortesia', 'brinde')),
  produto_id     uuid   NOT NULL,
  produto_nome   text   NOT NULL,
  quantidade     integer NOT NULL CHECK (quantidade > 0),
  valor_centavos bigint NOT NULL CHECK (valor_centavos >= 0),
  motivo         text   NOT NULL,
  responsavel_id uuid   NOT NULL,
  cancelada      boolean NOT NULL DEFAULT false,
  PRIMARY KEY (organizacao_id, item_id)
);
CREATE INDEX relatorio_cortesias_por_dia ON relatorio_cortesias (organizacao_id, unidade_id, dia);
CREATE INDEX relatorio_cortesias_por_comanda ON relatorio_cortesias (organizacao_id, comanda_id);

CREATE TABLE relatorio_perdas (
  organizacao_id uuid   NOT NULL REFERENCES organizacoes (id),
  movimento_id   uuid   NOT NULL,
  unidade_id     uuid   NOT NULL,
  dia            date   NOT NULL,
  ocorrido_em    timestamptz NOT NULL,
  insumo_id      uuid   NOT NULL,
  quantidade     numeric(18,6) NOT NULL CHECK (quantidade >= 0),
  valor_centavos bigint NOT NULL CHECK (valor_centavos >= 0),
  motivo         text   NOT NULL,
  responsavel_id uuid   NOT NULL,
  estornada      boolean NOT NULL DEFAULT false,
  PRIMARY KEY (organizacao_id, movimento_id)
);
CREATE INDEX relatorio_perdas_por_dia ON relatorio_perdas (organizacao_id, unidade_id, dia);

CREATE TABLE relatorio_itens_vendidos (
  organizacao_id  uuid   NOT NULL REFERENCES organizacoes (id),
  item_id         uuid   NOT NULL,
  comanda_id      uuid   NOT NULL,
  unidade_id      uuid   NOT NULL,
  dia             date   NOT NULL,
  produto_id      uuid   NOT NULL,
  produto_nome    text   NOT NULL,
  tipo            text   NOT NULL CHECK (tipo IN ('normal', 'cortesia', 'brinde')),
  quantidade      integer NOT NULL CHECK (quantidade > 0),
  receita_centavos bigint NOT NULL CHECK (receita_centavos >= 0),
  custo_centavos  bigint CHECK (custo_centavos >= 0),
  custo_completo  boolean NOT NULL,
  PRIMARY KEY (organizacao_id, item_id)
);
CREATE INDEX relatorio_itens_vendidos_por_dia ON relatorio_itens_vendidos (organizacao_id, unidade_id, dia, produto_id);

ALTER TABLE relatorio_turnos_caixa ENABLE ROW LEVEL SECURITY;
ALTER TABLE relatorio_turnos_caixa FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON relatorio_turnos_caixa
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

ALTER TABLE relatorio_cortesias ENABLE ROW LEVEL SECURITY;
ALTER TABLE relatorio_cortesias FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON relatorio_cortesias
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

ALTER TABLE relatorio_perdas ENABLE ROW LEVEL SECURITY;
ALTER TABLE relatorio_perdas FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON relatorio_perdas
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

ALTER TABLE relatorio_itens_vendidos ENABLE ROW LEVEL SECURITY;
ALTER TABLE relatorio_itens_vendidos FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON relatorio_itens_vendidos
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE TRUNCATE, REFERENCES, TRIGGER ON relatorio_turnos_caixa, relatorio_cortesias, relatorio_perdas, relatorio_itens_vendidos FROM flow4tech_app;
REVOKE ALL ON relatorio_turnos_caixa, relatorio_cortesias, relatorio_perdas, relatorio_itens_vendidos FROM PUBLIC;
