# F4-0254: Importação do histórico resumido

**What to build:** Totais por dia, produto, método e garçom do sistema antigo, em estrutura própria de Relatorios marcada como legado, com tela. Histórias 7 e 8.

**Blocked by:** None (can start immediately)

**Touches:** backend/src/Relatorios/**, backend/src/Api/**, backend/migrations/0290_*, backend/*.catalog.txt, backend/tests/**, frontend/app/src/features/relatorios/**, frontend/app/src/features/importacao/**, frontend/packages/api-client/**

**Nature:** mixed

**tdd-scope:** required (seam: rota HTTP autenticada ou linha de comando contra PostgreSQL real; regras puras em unitário)

**Status:** ready-for-agent

- [ ] Agregado importado não cria comanda, pagamento nem evento de venda
- [ ] Reconstruir a base de leitura não apaga o histórico importado
- [ ] Dia que já tem venda no sistema novo é recusado, sem somar em dobro
- [ ] O relatório identifica a origem do número
- [ ] Rotas novas: sessão, permissão, auditoria na mesma unidade de trabalho e testes de permitido, negado e outra organização; contrato regenerado; catálogos de permissão e auditoria atualizados; tela no padrão existente, com axe
