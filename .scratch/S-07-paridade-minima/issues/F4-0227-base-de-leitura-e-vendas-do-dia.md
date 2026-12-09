# F4-0227: Base de leitura e vendas do dia

**What to build:** Nasce o módulo Relatorios: pré-agregados por dia e unidade alimentados por eventos, relatório de vendas do dia e histórico de comandas com filtros de período, unidade, operador, método e categoria. Dia fechado é imutável. Histórias 1, 2, 10, 11, 15 e 16.

**Blocked by:** None (can start immediately)

**Touches:** backend/src/Relatorios/**, backend/migrations/**, backend/modules.dependencies.json, frontend/app/src/features/relatorios/**, docs/adr/**

**Nature:** mixed

**tdd-scope:** required (seam: rota HTTP autenticada contra PostgreSQL real; regras puras em unitário)

**Status:** ready-for-agent

- [ ] Dia conhecido monta totais exatos; estorno posterior aparece no dia em que ocorre
- [ ] Pré-agregado reconstruível a partir dos eventos
- [ ] Consulta pesada não bloqueia o salão; permissão `relatorio:ver_vendas` e outra organização negadas
- [ ] Rotas novas: sessão, permissão, auditoria na mesma unidade de trabalho e testes de permitido, negado e outra organização; contrato regenerado; catálogos de permissão e auditoria atualizados; tela conforme o protótipo, com axe
