# F4-0272: Saldo inicial em lote sem segurar os insumos

**What to build:** Importar o saldo inicial de muitos insumos que já existem não faz a venda desses itens esperar vários segundos. Achado do F4-0268, declarado fora do escopo dele. História 33.

Cada saldo inicial ainda grava um evento no outbox com um INSERT próprio, e os saldos ficam travados até o fim da importação: de 4 s a 13 s com 2.000 linhas, número indicativo com a máquina cheia. A saída provável é um método de escrita em lote no `OutboxWriter`.

**Blocked by:** F4-0268

**Touches:** backend/src/Infrastructure/Outbox/**, backend/src/{Estoque,Compras}/**, backend/tests/**, docs/agents/dados-e-tenant.md

**Nature:** objective

**tdd-scope:** required (seam: rota HTTP autenticada contra PostgreSQL real)

**Status:** done (falta a medição oficial, com a máquina parada)

- [x] O número de comandos da importação de saldos não cresce com o número de linhas
- [ ] Com 2.000 saldos, a venda de um desses insumos espera menos de 1 s (medição com a máquina parada)
- [x] Os eventos gravados em lote são os mesmos, com o mesmo registro de pendência por organização
