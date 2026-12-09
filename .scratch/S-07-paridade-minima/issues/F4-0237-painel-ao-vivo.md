# F4-0237: Painel ao vivo

**What to build:** No celular, a casa agora: comandas abertas e paradas, faturamento da hora e do dia, caixa, estoque crítico e alertas, atualizado em tempo real sem polling por cliente, por unidade e consolidado. Histórias 26 e 27.

**Blocked by:** F4-0227

**Touches:** backend/src/Relatorios/**, frontend/app/src/features/dashboard/**

**Nature:** mixed

**tdd-scope:** required (seam: rota HTTP autenticada contra PostgreSQL real; regras puras em unitário)

**Status:** ready-for-agent

- [ ] Atualiza em até 5 s após uma venda
- [ ] Somente leitura, com atalho só para quem pode agir
- [ ] Leitura pré-agregada, sem varrer tabelas operacionais
- [ ] Rotas novas: sessão, permissão, auditoria na mesma unidade de trabalho e testes de permitido, negado e outra organização; contrato regenerado; catálogos de permissão e auditoria atualizados; tela conforme o protótipo, com axe
