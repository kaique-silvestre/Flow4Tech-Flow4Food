-- Importacao de fichas tecnicas por planilha (F4-0253): o registro das importacoes de cadastros (0250) passa a aceitar o tipo 'fichas-tecnicas'.
-- Nenhuma tabela nova: a ficha e gravada pelas regras de GestaoDeFichas (tabelas fichas e ficha_itens, 0072) e o que desfaz a importacao fica em importacoes_cadastros.desfazer.
ALTER TABLE importacoes_cadastros DROP CONSTRAINT importacoes_cadastros_tipo_check;
ALTER TABLE importacoes_cadastros ADD CONSTRAINT importacoes_cadastros_tipo_check CHECK (tipo IN ('clientes', 'comissoes', 'contas-a-pagar', 'fichas-tecnicas'));

-- Apagar fichas (desfazer 2.000 receitas novas) confere a FK (organizacao_id, receita_id) de ficha_itens a cada linha apagada; sem indice isso varre a tabela inteira por linha, com a trava das fichas presa.
CREATE INDEX ficha_itens_por_receita ON ficha_itens (organizacao_id, receita_id) WHERE receita_id IS NOT NULL;
