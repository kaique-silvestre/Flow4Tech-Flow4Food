# F4-0204: Disponibilidade automática

**What to build:** O produto fica indisponível quando um insumo da ficha zera e volta com a reposição. História 25.

**Blocked by:** F4-0200

**Touches:** backend/src/Estoque/**, backend/src/Cardapio/**, frontend/app/src/features/cardapio/**

**Nature:** mixed

**Status:** ready-for-agent

- [ ] Um 'acabou' marcado na mão não é desfeito pela reposição
- [ ] Sem dependência do Cardapio para o Estoque (teste de arquitetura)
- [ ] Rotas novas: sessão, permissão, auditoria na mesma unidade de trabalho e testes de permitido, negado e outra organização; contrato regenerado; tela conforme o protótipo, com axe
