# F4-0307: Agregados mensais, relatório longo assíncrono e comparativo entre unidades

**What to build:** Tabelas mensais na base de leitura (vendas por unidade, produto e método; CMV; despesas por categoria; entradas e saídas de estoque), geradas por job ao fechar o mês e reconstruíveis das diárias. Período > 62 dias lê meses fechados dos mensais e as pontas dos diários. Quando passa da meta, a rota responde 202 com um pedido; o job prepara e avisa pela central; resultado expira. Comparativo unidade × unidade em vendas. Histórias 52, 53 e 76.

**Blocked by:** F4-0305

**Touches:** backend/src/Relatorios/** (tabelas mensais, job de fechamento do mês, pedidos de relatório), backend/migrations (nova), backend/src/Api/RelatoriosEndpoints*, frontend/app/src/features/relatorios/**

**Nature:** mixed

**tdd-scope:** required

**Status:** ready-for-agent

- [ ] Relatório de 12 meses pelos mensais = soma dos diários (teste com dados conhecidos)
- [ ] Pedido assíncrono: 202, progresso, aviso ao terminar, resultado só para quem pediu
- [ ] Reconstruir refaz os mensais dos meses quentes
- [ ] Comparativo exige `relatorio:ver-todas-unidades`
