# F4-0191: Visual parity 3.3: cash register tabs and shift detail

**Status:** done
**Blocked by:** F4-0182

Package 3.3 of `.scratch/S-05-gestao-web-e-telas/visual-F4-0175/plano.md`, un-deferred by the owner on 2026-12-08. Front only, existing routes.

- Tabs Agora, Turnos and Aprovações (`caixa:ver-todos`), kept in `?aba=`.
- Turnos: four numbers, situation filters, paged list (`GET /caixa/turnos`), shift detail (`GET /caixa/turnos/{id}`).
- Aprovações: one card per pending shift with its count, approve and recount, latest approved ones.

Left out for lack of data or route: "Dia operacional"; register number; operator and approver names; sales per shift; number of receipts; receipts and refunds among the movements; tolerance and the reason a profile cannot approve; asking the operator to recount; reopening; event history beyond the decisions; search by operator or register; server paging (the list stops at 100). The list only carries the cash difference, so its numbers say so.
