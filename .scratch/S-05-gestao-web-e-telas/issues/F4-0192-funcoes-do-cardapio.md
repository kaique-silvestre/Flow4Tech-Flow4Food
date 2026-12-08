# F4-0192: Visual parity 3.4: menu functions (new product, categories, product data, options, unit price)

**Status:** done
**Blocked by:** F4-0183

Package 3.4 of `.scratch/S-05-gestao-web-e-telas/visual-F4-0175/plano.md`, un-deferred by the owner on 2026-12-08. Existing API routes only.

## Left out (no route or no data)
- Description, detail, photo, kitchen/bar station, recipe, margin, history, prices of the other units, "not sold here".
- Removing a group of options or a saved option (the API only turns them off).
- The client cannot know `cardapio:preco-alterar` (`/sessao/permissoes` does not answer it): price controls stay visible and a refusal shows the generic message.
- `GET /cardapio/produtos/{id}/grupos-opcao` omits inactive groups: saving a product's options unlinks them (the screen says so).

## Open
- Bundle gate: JS total 314688 B against 313344 B (+4712 B from this ticket). The limit was not raised.
