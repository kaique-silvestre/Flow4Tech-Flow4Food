# F4-0358: Simulador de preço

**What to build:** Na lista ou no produto, "Simular preço" sugere o preço que recupera o alvo, já com a terminação da casa (,90 por padrão), e responde "e se eu subir 5%?" para um produto, vários ou uma categoria: preço, margem, custo sobre a venda e lucro antes e depois, com as vendas do período. A pessoa pode informar uma queda de volume e ver quanto pode perder antes de deixar de valer. Só simula. Histórias 12 a 18, 23.

**Blocked by:** F4-0356

**Touches:** backend/src/Estoque/** (regra pura), backend/src/Relatorios/**, backend/src/Permissoes/**, backend/src/Api/**, frontend/packages/api-client, frontend/app/src/features/cardapio/**

**Nature:** mixed

**tdd-scope:** required

**Migrações reservadas:** 0850..0859

**Status:** ready-for-agent

- [ ] FsCheck: o preço sugerido nunca fica abaixo do alvo e sempre tem a terminação pedida
- [ ] Cortesia e brinde fora do volume; período até 92 dias
- [ ] Produto sem venda no período mostra só preço e margem, sem lucro inventado
- [ ] `margem:simular` permite simular sem poder aplicar; permitido, negado, outra organização
- [ ] axe limpo; imagens para o dono ver
