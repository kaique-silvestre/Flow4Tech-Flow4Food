-- F4-0363: an event may end on the next day (hora_fim before hora_inicio); a task may not. The unnamed CHECK of 0233 (same day for both) gives way to a named one.
ALTER TABLE calendario_itens DROP CONSTRAINT calendario_itens_check4;
ALTER TABLE calendario_itens ADD CONSTRAINT calendario_itens_fim_depois_do_inicio
  CHECK (dia_inteiro OR hora_fim IS NULL OR hora_fim > hora_inicio OR (tipo = 'evento' AND hora_fim < hora_inicio));
