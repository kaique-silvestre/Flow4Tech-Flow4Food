# F4-0268: Importação de estoque sem segurar a casa

**What to build:** Importar uma planilha de estoque grande não faz os lançamentos esperarem, não dá deadlock e não soma saldo em dobro. Achados da revisão do F4-0266, todos anteriores a ele. Histórias 33 e 34.

1. `Compras/Application/GestaoDaImportacaoDeEstoque.cs` audita insumo por insumo e segura a trava da auditoria até o fim (cerca de 22 s com 2.000 insumos novos, máquina ocupada).
2. Deadlock com outra unidade de trabalho criando o mesmo insumo ou fornecedor (chave única). Reproduzido.
3. Deadlock com a renomeação de um insumo cujo saldo a planilha abre. Reproduzido.
4. Saldo errado: se uma entrada do mesmo insumo é gravada entre o plano e a trava, a importação soma (40 + 7 = 47) em vez de recusar. Reproduzido.
5. Só por leitura: `ImportadorDeComissoes.cs:144` trava linhas em ordem diferente do pagamento de comissões.

**Blocked by:** F4-0253 (mexe em Estoque). Bloqueia o piloto.

**Touches:** backend/src/{Compras,Estoque,Equipe}/**, backend/audit.catalog.txt, backend/tests/**, docs/adr/003-*, docs/agents/{dados-e-tenant,salao}.md

**Nature:** objective

**tdd-scope:** required (seam: rota HTTP autenticada contra PostgreSQL real, com intercalação controlada)

**Status:** done (falta só a medição oficial, com a máquina parada)

- [x] Com 2.000 insumos novos, outra escrita auditada da mesma casa espera menos de 1 s
- [x] Os casos 2, 3 e 4 têm teste que falha antes e passa depois; o 5 tem teste ou explicação de por que não é alcançável
- [x] A auditoria continua permitindo saber o que a importação criou
- [x] As exceções saem da lista do ADR-003
