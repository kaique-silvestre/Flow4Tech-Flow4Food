-- F4-0271: ids chosen by the device are unique PER ORGANIZATION, never across the system.
--   pagamentos (pagamentoId), vouchers (voucherId), lancamentos_fiado (recebimentoId of a settlement), divisoes (divisaoId) and rodadas (rodadaId, a plain INSERT: 23505 as a 500) took the id from the request and had `id` alone as primary key. An id that
--   already existed in ANOTHER organization collided with a row the RLS hides: the insert answered 500 (payment) or 409 id-em-uso (the others), unlike any new id, and so revealed that the id exists elsewhere.
--   The primary key becomes (organizacao_id, id). Every foreign key into these tables is already composite (organizacao_id, id) and rides on the UNIQUE (organizacao_id, id) each table has since its
--   creation, so none is recreated; that UNIQUE stays (a foreign key keeps depending on it). The inserts name the same pair in ON CONFLICT.
ALTER TABLE pagamentos DROP CONSTRAINT pagamentos_pkey;
ALTER TABLE pagamentos ADD PRIMARY KEY (organizacao_id, id);

ALTER TABLE lancamentos_fiado DROP CONSTRAINT lancamentos_fiado_pkey;
ALTER TABLE lancamentos_fiado ADD PRIMARY KEY (organizacao_id, id);

ALTER TABLE vouchers DROP CONSTRAINT vouchers_pkey;
ALTER TABLE vouchers ADD PRIMARY KEY (organizacao_id, id);

ALTER TABLE divisoes DROP CONSTRAINT divisoes_pkey;
ALTER TABLE divisoes ADD PRIMARY KEY (organizacao_id, id);

ALTER TABLE rodadas DROP CONSTRAINT rodadas_pkey;
ALTER TABLE rodadas ADD PRIMARY KEY (organizacao_id, id);
