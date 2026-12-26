-- Cozinha (F4-0329): the station refuses an item. The reason lives in the history (append-only), beside the step it explains; the item only says it is "recusado".
ALTER TABLE transicoes_de_preparo
  DROP CONSTRAINT transicoes_de_preparo_acao_check,
  ADD CONSTRAINT transicoes_de_preparo_acao_check CHECK (acao IN ('comecar', 'pronto', 'entregue', 'voltar', 'recusar')),
  ADD COLUMN motivo text CHECK (motivo IN ('acabou', 'problema', 'outro')),
  ADD COLUMN texto  text CHECK (length(texto) BETWEEN 1 AND 200),
  ADD CONSTRAINT transicoes_de_preparo_motivo_da_recusa CHECK ((acao = 'recusar') = (motivo IS NOT NULL) AND (acao = 'recusar' OR texto IS NULL));
