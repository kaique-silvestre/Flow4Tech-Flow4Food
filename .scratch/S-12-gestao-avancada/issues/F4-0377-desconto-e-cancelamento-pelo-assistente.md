# F4-0377: Desconto e cancelamento pelo assistente

**What to build:** "Dá 10% na mesa 12" e "cancela a última caipirinha" viram cartão com o antes e o depois. O desconto respeita o limite de quem pede; o cancelamento pede motivo e avisa se o item já foi para a cozinha. Histórias 88, 89, 91.

**Blocked by:** F4-0376

**Touches:** backend/src/Assistente/**, backend/src/Api/** (ações), frontend/app/src/features/assistente/**

**Nature:** mixed

**tdd-scope:** required

**Migrações reservadas:** 1040..1049

**Status:** ready-for-agent

- [ ] Acima do limite não há cartão: explica o limite da pessoa
- [ ] Limite cumulativo conferido de novo ao confirmar, com valores do servidor
- [ ] Item cancelado fica riscado na cozinha até o Ciente, como pela tela
- [ ] Comanda paga, item já cancelado e item ambíguo são explicados
