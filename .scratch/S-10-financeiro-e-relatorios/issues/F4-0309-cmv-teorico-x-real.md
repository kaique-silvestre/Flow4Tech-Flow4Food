# F4-0309: CMV teórico × real por insumo entre contagens

**What to build:** Por insumo e unidade entre duas contagens aprovadas (ou contagem e hoje): teórico pelas saídas de venda, cortesia e brinde; real = saldo valorizado na contagem inicial + entradas − saldo contado final; perdas e consumo interno em coluna própria; diferença não explicada. Resumo por categoria de insumo e unidade. Insumo sem contagem nas pontas aparece como "sem contagem". Histórias 49 a 51 e 54.

**Blocked by:** None (can start immediately)

**Touches:** backend/src/Estoque/Application/** (contrato de leitura), backend/src/Relatorios/**, backend/src/Api/RelatoriosEndpoints*, frontend/app/src/features/relatorios/** (aba `custos`)

**Nature:** mixed

**tdd-scope:** required

**Status:** ready-for-agent

- [ ] Cenário conhecido (compra, vendas, perda, contagem) dá a diferença exata em quantidade e centavos
- [ ] Perda registrada não entra na diferença não explicada
- [ ] Sem `relatorio:ver-custos` recusa; outra organização não aparece
- [ ] Tela pelo protótipo (`rtab=custos`); axe
