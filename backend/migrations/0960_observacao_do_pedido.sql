-- Pedido em PDF (F4-0369): the note to the supplier, printed in the order. Part of the contents: changing it raises compras.versao like changing a line.
ALTER TABLE compras
  ADD COLUMN observacao text,
  ADD CONSTRAINT compras_observacao CHECK (observacao IS NULL OR (pedido IS NOT NULL AND length(observacao) BETWEEN 1 AND 500));
