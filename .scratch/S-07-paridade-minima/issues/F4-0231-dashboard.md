# F4-0231: Dashboard e pendências

**What to build:** Widgets herdados do sistema atual e a lista "a fazer" (estoque, contas vencendo, caixa antigo, divergências, compras a receber, comissões a pagar) filtrada por permissão, com widgets por perfil. Histórias 17 a 25.

**Blocked by:** F4-0223, F4-0226, F4-0227

**Touches:** backend/src/Relatorios/**, frontend/app/src/features/dashboard/**

**Nature:** mixed

**tdd-scope:** required (seam: rota HTTP autenticada contra PostgreSQL real; regras puras em unitário)

**Status:** ready-for-agent

- [ ] Pendência aparece só para quem pode resolvê-la e leva à tela de origem
- [ ] Faturamento hoje, ontem, mês e mês anterior conferem com os relatórios
- [ ] Widgets configuráveis por perfil
- [ ] Rotas novas: sessão, permissão, auditoria na mesma unidade de trabalho e testes de permitido, negado e outra organização; contrato regenerado; catálogos de permissão e auditoria atualizados; tela conforme o protótipo, com axe
