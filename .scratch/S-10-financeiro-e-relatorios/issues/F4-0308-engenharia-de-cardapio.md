# F4-0308: Engenharia de cardápio (popularidade × margem)

**What to build:** Matriz por produto no período sobre `relatorio_itens_vendidos`: popularidade (participação ≥ 70% de 1/N) × margem de contribuição unitária média ponderada; quadrantes estrela, vaca leiteira, abacaxi, cão com sugestão de ação; produto sem custo completo em lista à parte. Exige `relatorio:ver-custos`. Histórias 47, 48 e 54. Tela pelo protótipo (`rtab=prod`).

**Blocked by:** None (can start immediately)

**Touches:** backend/src/Relatorios/Domain/**, backend/src/Relatorios/Application/**, backend/src/Api/RelatoriosEndpoints*, frontend/app/src/features/relatorios/** (aba de produtos/custos)

**Nature:** mixed

**tdd-scope:** required

**Status:** ready-for-agent

- [ ] Classificação por regra pura com casos de borda (empate no limiar, um só produto)
- [ ] Produto sem ficha nunca recebe margem inventada
- [ ] Sem `relatorio:ver-custos` a rota recusa
- [ ] axe sem violação
