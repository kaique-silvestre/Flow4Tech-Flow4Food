# F4-0359: Aplicar os preços simulados

**What to build:** Do simulador, "Aplicar preços" mostra a lista de antes e depois e muda tudo de uma vez, até 100 produtos, pelo mesmo caminho e com o mesmo limite de quem altera preço no cadastro. Se um for recusado, nenhum muda, e a tela diz qual. Histórias 19, 20, 21.

**Blocked by:** F4-0355, F4-0358

**Touches:** backend/src/Cardapio/**, backend/src/Api/**, frontend/packages/api-client, frontend/app/src/features/cardapio/**

**Nature:** mixed

**tdd-scope:** required

**Migrações reservadas:** 0860..0869

**Status:** ready-for-agent

- [ ] Tudo ou nada; o limite de `cardapio:preco-alterar` vale para cada produto
- [ ] Produto alterado por outra pessoa no meio: conflito, nada aplicado (teste de concorrência)
- [ ] Histórico e auditoria com a origem "simulador"
- [ ] e2e: custo sobe, produto na lista, simula, aplica, sai da lista
