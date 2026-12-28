# F4-0376: Abrir comanda e lançar itens pelo assistente

**What to build:** "Abre a mesa 12 e lança 3 chopes": o assistente mostra um cartão por ação com comanda, itens, quantidades e valores, e só grava quando a pessoa toca em Confirmar. Na dúvida, pergunta. As ações começam desligadas e podem ser ligadas à parte das consultas. Histórias 86, 87, 90 a 96.

**Blocked by:** F4-0374

**Touches:** backend/src/Assistente/** (propostas), backend/src/Api/** (ações e confirmação), backend/src/Comandas/** (marca na auditoria), backend/migrations, frontend/app/src/features/assistente/**

**Nature:** mixed

**tdd-scope:** required

**Migrações reservadas:** 1030..1039

**Status:** ready-for-agent

- [ ] Sem confirmar, nada muda no banco; o modelo não tem como confirmar, nem por texto escondido em cadastro
- [ ] O cartão é montado pelo servidor; confirmar duas vezes grava uma vez
- [ ] Recusada: outra pessoa, sessão, unidade ou organização, vencida (5 minutos), comanda alterada, permissão retirada no meio
- [ ] Mesmo efeito da tela em estoque, cozinha, caixa e eventos, pelo mesmo serviço
- [ ] Auditoria com a pessoa, a marca do assistente, o pedido original e o modelo
- [ ] Confirmar não entra na fila offline; e2e: pedido, cartão, confirmar, item na comanda
