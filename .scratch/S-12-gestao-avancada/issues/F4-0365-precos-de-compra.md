# F4-0365: Preço de compra que subiu e melhor fornecedor

**What to build:** Aba "Preços" em Compras: o que subiu além do limite (10% por padrão), com a média anterior e o último preço, e o ranking de fornecedores por insumo com o selo "Melhor preço". Ao receber uma compra com aumento, quem vê preços é avisado. Histórias 40 a 43.

**Blocked by:** None (can start immediately)

**Touches:** backend/src/Compras/**, backend/src/Notificacoes/**, backend/modules.dependencies.json (Compras -> Notificacoes), backend/src/Api/**, frontend/packages/api-client, backend/migrations, frontend/app/src/features/compras/**

**Nature:** mixed

**tdd-scope:** required

**Migrações reservadas:** 0920..0929

**Status:** ready-for-agent

- [ ] Comparação sempre na unidade base (kg, L, un), qualquer que seja a embalagem
- [ ] Média do mesmo fornecedor e insumo em até 180 dias, com pelo menos uma compra anterior; estornada não conta
- [ ] Um aviso por compra, também com entrega repetida do evento
- [ ] Só com `compra:ver-precos`; permitido, negado, outra organização; axe limpo
