-- Relatorios (F4-0333): the report of kitchen times reads the items a unit sent in a period (up to 92 days). Items that never pass by a station have no time to measure.
CREATE INDEX itens_de_preparo_por_envio ON itens_de_preparo (organizacao_id, unidade_id, enviado_em) WHERE pedido_id IS NOT NULL;
