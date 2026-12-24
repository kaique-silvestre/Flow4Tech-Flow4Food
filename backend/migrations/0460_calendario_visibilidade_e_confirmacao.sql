-- Calendario visibility and invitations (F4-0310).
--   calendario_itens.visibilidade        pessoal (only the author and the responsible people, others need calendario:ver-de-outros) | unidade | organizacao.
--   calendario_itens.pede_confirmacao    the responsible people are asked to answer.
--   calendario_responsaveis.confirmacao  the answer of each responsible person (only that person writes it): aceito | recusado | sem-resposta.
-- Existing items keep what they were: organization-wide when unidade_id is null, the unit's otherwise.
ALTER TABLE calendario_itens
  ADD COLUMN visibilidade text NOT NULL DEFAULT 'unidade' CHECK (visibilidade IN ('pessoal', 'unidade', 'organizacao')),
  ADD COLUMN pede_confirmacao boolean NOT NULL DEFAULT false;

-- FORCE binds even the owner, so the toggle is the owner's own DDL inside this migration's transaction.
ALTER TABLE calendario_itens NO FORCE ROW LEVEL SECURITY;
UPDATE calendario_itens SET visibilidade = 'organizacao' WHERE unidade_id IS NULL;
ALTER TABLE calendario_itens FORCE ROW LEVEL SECURITY;

ALTER TABLE calendario_responsaveis
  ADD COLUMN confirmacao text NOT NULL DEFAULT 'sem-resposta' CHECK (confirmacao IN ('aceito', 'recusado', 'sem-resposta'));
