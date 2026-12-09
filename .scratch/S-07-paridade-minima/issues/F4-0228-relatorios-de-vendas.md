# F4-0228: Relatórios de vendas

**What to build:** Vendas por garçom, por produto, produtos mais vendidos, pico por horário e dia da semana, comparativo com o período anterior e exportação CSV auditada. Histórias 7 a 9, 12 e 13.

**Blocked by:** F4-0225, F4-0227

**Touches:** backend/src/Relatorios/**, frontend/app/src/features/relatorios/**

**Nature:** mixed

**tdd-scope:** required (seam: rota HTTP autenticada contra PostgreSQL real; regras puras em unitário)

**Status:** ready-for-agent

- [ ] Totais conferem com o relatório de vendas do dia
- [ ] Exportação exige `relatorio:exportar`, é auditada e protegida contra fórmula em CSV
- [ ] Filtros combinados funcionam
- [ ] Rotas novas: sessão, permissão, auditoria na mesma unidade de trabalho e testes de permitido, negado e outra organização; contrato regenerado; catálogos de permissão e auditoria atualizados; tela conforme o protótipo, com axe
