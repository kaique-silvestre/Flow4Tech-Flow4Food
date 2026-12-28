# F4-0368: Pedido ao fornecedor, do rascunho ao recebimento

**What to build:** "Criar pedido" em A pedir, ou um pedido do zero, abre um rascunho editável. A pessoa marca como enviado e depois como confirmado. Ao chegar, recebe pelo fluxo que já existe, conferindo contra o pedido, e a NF-e do fornecedor encontra o pedido. Mudar um enviado o devolve a rascunho. Histórias 52, 55, 57 a 59.

**Blocked by:** F4-0367

**Touches:** backend/src/Compras/**, backend/src/Calendario/** (entregas), backend/src/Permissoes/**, backend/src/Api/**, frontend/packages/api-client, backend/migrations, frontend/app/src/features/compras/**

**Nature:** mixed

**tdd-scope:** required

**Migrações reservadas:** 0950..0959

**Status:** ready-for-agent

- [ ] O pedido é a compra agendada com estado próprio; compras agendadas de antes continuam iguais
- [ ] Rascunho não aparece como entrega esperada, não é recebido e não casa com NF-e
- [ ] Editar e receber ao mesmo tempo: um vence, o outro recebe conflito
- [ ] `pedido-compra:criar` e `pedido-compra:enviar`; permitido, negado, outra organização; ADR-042
- [ ] e2e: a pedir, criar, enviar, receber
