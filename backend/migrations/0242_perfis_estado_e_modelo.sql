-- F4-0232 (S-07, stories 64 to 69): a custom profile can be deactivated and locked against manual rule edits, and remembers which ready-made model it came from.
--   * ativo: a deactivated profile cannot be assigned; the service refuses to deactivate (or delete) a profile that still has holders or followers.
--   * bloqueado: the owner locks a standardised profile; the rule editor refuses it until it is unlocked.
--   * modelo_chave: the key of the ready-made model (ModelosDePerfil) the profile was created from, so the owner can see which permissions that model gained
--     later and distribute them on purpose. Nothing is distributed automatically. Profiles created before this column are linked by their original model name, once.
ALTER TABLE perfis
  ADD COLUMN ativo boolean NOT NULL DEFAULT true,
  ADD COLUMN bloqueado boolean NOT NULL DEFAULT false,
  ADD COLUMN modelo_chave text CHECK (length(modelo_chave) <= 40);

UPDATE perfis SET modelo_chave = CASE nome
  WHEN 'Garçom' THEN 'garcom'
  WHEN 'Caixa' THEN 'caixa'
  WHEN 'Gerente' THEN 'gerente'
  WHEN 'Estoquista' THEN 'estoquista'
  WHEN 'Financeiro' THEN 'financeiro'
END
WHERE modelo IS NULL AND nome IN ('Garçom', 'Caixa', 'Gerente', 'Estoquista', 'Financeiro');
