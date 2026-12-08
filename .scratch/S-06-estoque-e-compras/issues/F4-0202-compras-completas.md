# F4-0202: Compras completas

**What to build:** Compra agendada e a prazo, recebimento parcial com divergência, cancelamento, estorno e histórico de preços. Histórias 7 e 31 a 33.

**Blocked by:** F4-0201

**Touches:** backend/src/Compras/**, backend/migrations/**, frontend/app/src/features/compras/**

**Nature:** mixed

**Status:** ready-for-agent

- [ ] Estorno de compra recebida desfaz estoque e custo médio e publica o evento
- [ ] Compra recebida não é cancelada, só estornada
- [ ] Rotas novas: sessão, permissão, auditoria na mesma unidade de trabalho e testes de permitido, negado e outra organização; contrato regenerado; tela conforme o protótipo, com axe
