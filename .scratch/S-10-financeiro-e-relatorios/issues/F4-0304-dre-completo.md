# F4-0304: DRE pelo plano de contas, regimes e comparativos

**What to build:** `DreAsync` evolui (não reescreve): linhas pelo plano de contas (receita bruta, deduções com descontos, cortesias e taxas de operadora, receita líquida, CMV, margem de contribuição, despesas por grupo, resultado), regime das despesas caixa|competência (decisão 2) escrito no cabeçalho, comparação com período anterior e mesmo período do ano anterior, por unidade lado a lado e consolidado, rateio aplicado, composição de cada linha. Histórias 32 a 38.

**Blocked by:** F4-0297, F4-0299, F4-0301

**Touches:** backend/src/Relatorios/Application/GestaoDeRelatorios* (DreAsync evolui), backend/src/Relatorios/Domain/**, backend/src/Api/RelatoriosEndpoints*, frontend/app/src/features/relatorios/** (AbaDre)

**Nature:** mixed

**tdd-scope:** required

**Status:** ready-for-agent

- [ ] Com o regime padrão os números de antes continuam iguais
- [ ] Competência usa a data de competência da conta; caixa a do pagamento (teste com conta paga em outro mês)
- [ ] Taxas de operadora e comissões caem nas linhas certas
- [ ] Mais de uma unidade exige `relatorio:ver-todas-unidades`; CMV oculto sem `relatorio:ver-custos`; sem `financeiro:ver-dre` recusa
- [ ] Composição de uma linha soma o valor da linha
