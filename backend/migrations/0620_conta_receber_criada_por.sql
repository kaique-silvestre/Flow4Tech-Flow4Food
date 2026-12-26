-- Financeiro (F4-0306): a hand-entered receivable remembers who registered it, so the notice "received" reaches that person. Old rows keep NULL (nobody to tell).
ALTER TABLE contas_receber ADD COLUMN criada_por uuid;
