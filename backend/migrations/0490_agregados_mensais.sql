-- Agregados mensais e pedidos de relatorio longo (F4-0307, ADR-025). Nada aqui e fonte de verdade: o mes se reconstroi das diarias (e do livro de estoque / contas pagas).
--   relatorio_mes      uma linha por (unidade, mes): o fechamento do mes. `mes` e o primeiro dia do mes (dia operacional). Cada secao e um jsonb com as linhas do mes (vendas por metodo,
--                      produtos com o custo congelado, despesas por categoria, entradas e saidas de estoque por insumo); `comandas` e `bruta_centavos` sao a receita do mes. `congelado`: mes
--                      arquivado, a reconstrucao nao o toca. Sem chave estrangeira para tabela operacional.
--   relatorio_pedidos  pedido de relatorio longo: o job prepara o resultado (jsonb), o pedido expira. So quem pediu le o resultado.
CREATE TABLE relatorio_mes (
  organizacao_id uuid        NOT NULL REFERENCES organizacoes (id),
  unidade_id     uuid        NOT NULL,
  mes            date        NOT NULL CHECK (mes = date_trunc('month', mes)::date),
  gerado_em      timestamptz NOT NULL,
  congelado      boolean     NOT NULL DEFAULT false,
  comandas       integer     NOT NULL CHECK (comandas >= 0),
  bruta_centavos bigint      NOT NULL,
  metodos        jsonb       NOT NULL,
  produtos       jsonb       NOT NULL,
  despesas       jsonb       NOT NULL,
  estoque        jsonb       NOT NULL,
  PRIMARY KEY (organizacao_id, unidade_id, mes),
  FOREIGN KEY (organizacao_id, unidade_id) REFERENCES unidades (organizacao_id, id)
);

CREATE TABLE relatorio_pedidos (
  organizacao_id uuid        NOT NULL REFERENCES organizacoes (id),
  id             uuid        NOT NULL,
  unidade_id     uuid        NOT NULL,
  usuario_id     uuid        NOT NULL,
  de             date        NOT NULL,
  ate            date        NOT NULL CHECK (ate >= de),
  com_custos     boolean     NOT NULL,
  com_despesas   boolean     NOT NULL,
  estado         text        NOT NULL CHECK (estado IN ('pendente', 'pronto', 'falhou', 'expirado')),
  progresso      integer     NOT NULL DEFAULT 0 CHECK (progresso BETWEEN 0 AND 100),
  criado_em      timestamptz NOT NULL,
  pronto_em      timestamptz,
  expira_em      timestamptz,
  resultado      jsonb,
  PRIMARY KEY (organizacao_id, id),
  FOREIGN KEY (organizacao_id, unidade_id) REFERENCES unidades (organizacao_id, id)
);
CREATE INDEX relatorio_pedidos_pendentes ON relatorio_pedidos (organizacao_id, unidade_id, estado);

ALTER TABLE relatorio_mes ENABLE ROW LEVEL SECURITY;
ALTER TABLE relatorio_mes FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON relatorio_mes
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

ALTER TABLE relatorio_pedidos ENABLE ROW LEVEL SECURITY;
ALTER TABLE relatorio_pedidos FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON relatorio_pedidos
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE TRUNCATE, REFERENCES, TRIGGER ON relatorio_mes, relatorio_pedidos FROM flow4tech_app;
REVOKE DELETE ON relatorio_pedidos FROM flow4tech_app;
REVOKE ALL ON relatorio_mes, relatorio_pedidos FROM PUBLIC;
