# F4-0194: Visual parity 3.6: global search and item summary on the comandas

**Status:** done
**Blocked by:** F4-0188

Package 3.6 of `.scratch/S-05-gestao-web-e-telas/visual-F4-0175/plano.md`, un-deferred by the owner on 2026-12-08. Front only.

## Done
- Global search (Ctrl+K on the computer, button of the top bar on tablet and computer): screens of the menu the person sees and open comandas (number, name, table, waiter). Lazy chunk. No comanda is asked for without `comanda:ver`.
- Ctrl+K no longer focuses the "Buscar comanda" field of the list.
- Card: item count and "Último: N× name · time" or "Sem itens ainda". Table: sortable "Itens" column, as in the prototype (no last item there).

## Left out
Recent items, actions, menu items, products and configuration entries of the prototype palette. The phone list does not show the item summary.

## Follow-up
- `features/comandas/web/itens.ts` reads `GET /comandas` again, only when a comanda changed, because `features/comandas/tipos.ts` was outside this ticket. Mapping the two fields in `paraComanda` removes that request.
- The `buscar` action that `ComandasPage` passes to `useAtalhosDaTela` is now unreachable.
