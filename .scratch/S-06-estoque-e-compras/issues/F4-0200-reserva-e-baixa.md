# F4-0200: Reserva e baixa pela comanda

**What to build:** O lançamento reserva o consumo na mesma unidade de trabalho e o fechamento dá a baixa; cancelar libera, estornar devolve, mover entre comandas não duplica; estoque negativo é configurável. Histórias 13 a 18 e 22.

**Blocked by:** F4-0199

**Touches:** backend/src/Comandas/**, backend/src/Estoque/**, frontend/app/src/features/comandas/**

**Nature:** mixed

**Status:** ready-for-agent

- [ ] Duas comandas disputando a última unidade: com bloqueio ligado, só uma consegue (PostgreSQL real), sem deadlock
- [ ] O item guarda consumos e custo do momento do lançamento
- [ ] Recusa vinda da fila offline aparece como não enviada, com o motivo
- [ ] Cortesia e brinde consomem estoque e ficam separados no extrato
- [ ] Rotas novas: sessão, permissão, auditoria na mesma unidade de trabalho e testes de permitido, negado e outra organização; contrato regenerado; tela conforme o protótipo, com axe
