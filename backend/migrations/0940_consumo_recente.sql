-- A pedir (F4-0367): the suggestion reads what each item below the minimum consumed in the last 28 days. The ledger only grows and its other index follows the sequence, so without this one
-- the whole history of the item would be read. Only the kinds that count as consumption are indexed.
CREATE INDEX estoque_movimentos_consumo ON estoque_movimentos (organizacao_id, unidade_id, insumo_id, criado_em)
  WHERE tipo IN ('saida-venda', 'saida-cortesia', 'saida-brinde', 'saida-consumo');
