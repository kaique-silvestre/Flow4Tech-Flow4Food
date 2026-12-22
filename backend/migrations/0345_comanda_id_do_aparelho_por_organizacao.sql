-- F4-0262: the id of a comanda chosen by the device (offline queue, ADR-015) is unique PER ORGANIZATION, like the ids of F4-0271.
--   comandas had `id` alone as primary key. A client id that already exists in ANOTHER organization collided with a row the RLS hides: the insert failed (500), unlike any new id, and so revealed that the id exists elsewhere.
--   The primary key becomes (organizacao_id, id). Every foreign key into comandas is already composite (organizacao_id, id) and rides on the UNIQUE (organizacao_id, id) the table has since 0018, so none is recreated
--   (checked: no foreign key references comandas(id) alone); that UNIQUE stays (the foreign keys keep depending on it). The insert names the same pair in ON CONFLICT.
ALTER TABLE comandas DROP CONSTRAINT comandas_pkey;
ALTER TABLE comandas ADD PRIMARY KEY (organizacao_id, id);
