# F4-0352: O mesmo recebimento enviado duas vezes ao mesmo tempo devolve o recibo gravado

**What to build:** `GestaoDoRecebimento.ReceberDentroAsync` confere se o recebimento já está gravado e só depois lê o turno, o saldo e a parte da divisão. Se a primeira cópia grava nesse intervalo, a segunda é recusada por causa do próprio pagamento (`sem-saldo`, `excede-saldo` ou `excede-parte`, 409) em vez de receber o recibo gravado (200). Não há cobrança em dobro. Toda recusa depois da conferência passa a consultar de novo os ids gravados antes de responder. Achado no CI do F4-0323 (run 51986382670), em `Two_receipts_at_once_on_one_comanda_never_apply_more_than_the_balance`.

**Blocked by:** nada

**Touches:** backend/src/Comandas/Application/GestaoDoRecebimento.cs, backend/tests/Flow4Tech.Tests/RecebimentoMistoEndpointsTests.cs, backend/tests/Flow4Tech.Tests/RodadasComPausa.cs

**Nature:** objective

**tdd-scope:** a rota real de recebimento, com a primeira cópia gravada entre a conferência e a leitura do saldo da segunda

**Status:** em revisao

- [x] A repetição recebe 200 com o recibo gravado quando a primeira cópia quitou a conta, quitou a parte da divisão ou deixou saldo menor que o pedido
- [x] Outro recebimento (ids novos) na mesma corrida continua recusado com o mesmo código
- [x] Um só pagamento gravado e a versão da comanda avança uma vez
