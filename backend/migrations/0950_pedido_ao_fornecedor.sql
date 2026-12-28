-- Pedido ao fornecedor (F4-0368, ADR-042): the order is the scheduled purchase with a state of its own.
--   compras.pedido      rascunho, enviado or confirmado; null: not an order (every purchase so far). A draft has situacao 'rascunho', which no reader of open purchases asks for.
--   compras.versao      of the contents (lines and dates); only a change of them raises it.
--   compras.enviado_em  last time it was marked as sent. Kept when a change takes the order back to draft: the supplier still holds the old version.
ALTER TABLE compras
  ADD COLUMN pedido     text CHECK (pedido IN ('rascunho', 'enviado', 'confirmado')),
  ADD COLUMN versao     integer NOT NULL DEFAULT 1 CHECK (versao >= 1),
  ADD COLUMN enviado_em timestamptz,
  ADD CONSTRAINT compras_pedido_agendado CHECK (pedido IS NULL OR tipo = 'agendada'),
  ADD CONSTRAINT compras_rascunho CHECK (CASE WHEN pedido = 'rascunho' THEN situacao IN ('rascunho', 'cancelada') ELSE situacao <> 'rascunho' END),
  ADD CONSTRAINT compras_enviado_em CHECK (pedido IS NULL OR pedido = 'rascunho' OR enviado_em IS NOT NULL);

-- The lines of a draft are replaced; those of anything else are never deleted.
CREATE FUNCTION compra_itens_so_do_rascunho() RETURNS trigger LANGUAGE plpgsql SET search_path = pg_catalog, pg_temp AS $$
BEGIN
  IF NOT EXISTS (SELECT 1 FROM public.compras c WHERE c.organizacao_id = OLD.organizacao_id AND c.id = OLD.compra_id AND c.situacao = 'rascunho') THEN
    RAISE EXCEPTION 'only the lines of a draft order are deleted' USING ERRCODE = 'check_violation';
  END IF;
  RETURN OLD;
END $$;

CREATE TRIGGER compra_itens_so_do_rascunho BEFORE DELETE ON compra_itens
  FOR EACH ROW EXECUTE FUNCTION compra_itens_so_do_rascunho();

GRANT DELETE ON compra_itens TO flow4tech_app;
