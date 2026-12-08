# F4-0205: Perdas e consumo interno

**What to build:** Registrar perda, quebra e consumo interno de insumo ou de produto com ficha, com motivo, consumidor opcional e estorno, também no celular. Histórias 40 e 41.

**Blocked by:** F4-0199

**Touches:** backend/src/Estoque/**, backend/migrations/**, frontend/app/src/features/estoque/**

**Nature:** mixed

**Status:** ready-for-agent

- [ ] Limite diário decidido no handler com valores do servidor, correto sob concorrência
- [ ] Custo congelado no registro; estorno é novo movimento
- [ ] Rotas novas: sessão, permissão, auditoria na mesma unidade de trabalho e testes de permitido, negado e outra organização; contrato regenerado; tela conforme o protótipo, com axe
