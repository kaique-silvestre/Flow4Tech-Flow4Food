# F4-0211: Lacunas de permissão e grupos inativos

**What to build:** `/sessao/permissoes` devolve `usuario:redefinir-acesso` e `cardapio:preco-alterar`; a tela de usuários deixa de copiar a regra no cliente e a de cardápio esconde o preço de quem não pode; salvar as opções de um produto não desvincula grupos inativos.

**Blocked by:** F4-0192, F4-0193

**Status:** ready-for-agent

- [ ] Rota com teste de permitido, negado e outra organização
- [ ] Grupo inativo continua vinculado depois de salvar
