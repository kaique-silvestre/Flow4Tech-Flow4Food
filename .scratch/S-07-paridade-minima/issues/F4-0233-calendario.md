# F4-0233: Calendário: eventos, recorrência e tarefas

**What to build:** Eventos com dia inteiro ou horário, recorrência com exceções (pular, esta, esta e seguintes, todas), tarefas com conclusão e atraso, visões de dia, semana, mês e lista. Nasce o módulo Calendario. Histórias 53 a 58 e 61.

**Blocked by:** None (can start immediately)

**Touches:** backend/src/Calendario/**, backend/migrations/**, backend/modules.dependencies.json, frontend/app/src/features/agenda/**

**Nature:** mixed

**tdd-scope:** required (seam: rota HTTP autenticada contra PostgreSQL real; regras puras em unitário)

**Status:** ready-for-agent

- [ ] Recorrência determinística (teste de propriedade) e exceções materializadas só quando editadas
- [ ] Quem não edita marca só as próprias tarefas
- [ ] Tarefa vencida e aberta aparece como atrasada
- [ ] Rotas novas: sessão, permissão, auditoria na mesma unidade de trabalho e testes de permitido, negado e outra organização; contrato regenerado; catálogos de permissão e auditoria atualizados; tela conforme o protótipo, com axe
