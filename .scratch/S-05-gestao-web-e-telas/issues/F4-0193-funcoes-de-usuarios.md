# F4-0193: Visual parity 3.5: reset access, sessions and extra permissions

**Status:** done
**Blocked by:** F4-0184

Package 3.5 of `.scratch/S-05-gestao-web-e-telas/visual-F4-0175/plano.md`, un-deferred by the owner on 2026-12-08. Front only, existing routes.

## Done
- Reset access (`POST /contas/{id}/redefinir-acesso`): active operational account, never one's own, after a confirmation. The temporary credential lives only in component state and is forgotten on close.
- Sessions tab (`GET /sessoes/todas`, `POST /sessoes/{id}/revogar`): owner only, as the server rules; end one or all (one request each), never the one in use.
- Extra permissions (`GET /contas/{id}/perfis`, `PUT /contas/{id}/overrides`): list, give, block, remove; the whole set is read again before each write.
- `usuario:redefinir-acesso` is not offered by `GET /sessao/permissoes`: for a non-owner the screen reads the person's own rules only to show or hide the button.

## Left out (no route or no field)
Deactivate and reactivate; reset of an e-mail account; reason ("Motivo") of each change; history and notices tabs; last access; unit and limits of a new extra permission (the screen keeps the existing ones as they are).
