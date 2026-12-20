# F4-0271: Id de pagamento que já existe em outra organização responde 500

**What to build:** Receber um pagamento com um id que por acaso existe em outra organização funciona como com qualquer id novo. Hoje responde 500 e revela que o id existe. Achado do teste de isolamento do F4-0248. Histórias 33 e 34.

`POST /comandas/{comandaId}/recebimentos` aceita o `pagamentoId` do aparelho. A chave primária de `pagamentos` é só `id`, então `ON CONFLICT (id) DO NOTHING` (`PagamentosInfrastructure.cs`) bate na linha da outra organização, que a RLS esconde, e `GestaoDePagamentos.cs` lança `InvalidOperationException`. Nenhum dado da outra organização é devolvido.

Um 409 não resolve: continuaria diferente da resposta de um id novo.

**Blocked by:** None. Bloqueia o F4-0248 e o F4-0259.

**Touches:** backend/migrations/0310_*.sql, backend/src/{Pagamentos,Comandas}/**, backend/tests/**, docs/agents/{salao,dados-e-tenant}.md

**Nature:** objective

**tdd-scope:** required (seam: rota HTTP autenticada contra PostgreSQL real)

**Status:** ready-for-agent

- [ ] Teste que falha antes: A recebe com o `pagamentoId` de B e tem a mesma resposta de um id novo; o pagamento de B não muda
- [ ] Repetir o mesmo `pagamentoId` na mesma organização continua sem cobrar duas vezes
- [ ] Estorno, fiado, voucher, fila offline e relatórios seguem ligados ao pagamento certo
- [ ] As outras tabelas com `ON CONFLICT (id)` e id vindo do cliente foram conferidas, com o resultado escrito
