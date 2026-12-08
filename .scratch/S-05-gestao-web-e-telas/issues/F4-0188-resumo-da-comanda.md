# F4-0188: Item count and last launched item in the comanda list summary

**Status:** done
**Blocked by:** F4-0179

Package 2.10 of `.scratch/S-05-gestao-web-e-telas/visual-F4-0175/plano.md`, deferred on 2026-11-29 and un-deferred by the owner on 2026-12-08. Backend and contract only; the card and table show it in F4-0194.

## Definition

- Counted: items launched and not cancelled (an undone round cancels its items). Courtesies and gifts count.
- `quantidadeDeItens`: sum of the quantities of those items (units, as in the prototype), 0 when none.
- `ultimoItem` `{nome, quantidade, lancadoEm}`: among those items, the one of the latest sent round, highest position in it; `lancadoEm` is the round's send instant. Null when none.
- Both are filled by `GET /comandas` and `GET /comandas/central`, null on every other route.

## Acceptance

- Count and last item, also after cancelling the last one, and empty comanda: `ListaDeComandasEndpointsTests` (integration).
- Another organization sees none of it: same file.
