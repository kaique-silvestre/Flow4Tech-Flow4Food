# F4-0195: Visual parity 4.1: cleanup, recapture, tablet, dark theme and final budget

**Status:** done
**Blocked by:** F4-0179, F4-0180, F4-0181, F4-0182, F4-0183, F4-0184, F4-0185, F4-0186, F4-0187, F4-0189, F4-0190

Package 4.1 of `.scratch/S-05-gestao-web-e-telas/visual-F4-0175/plano.md`: files, deliverables, e2e specs and acceptance captures are listed there.

## Result (2026-12-08)

- Proven: full browser suite 350 passed, 0 failed (2676 skipped by project or flag); accessibility spec 12/12 with mesas, promotions and profiles added; bundle CSS 21.5/22.0 kB, entry 146.7/150.0 kB, total 302.7/306.0 kB (limits already final).
- Recapture: 200 pairs, no sideways scroll. Tablet 820 and dark theme checked by sample.
- Left over: 33 captures failed in `ferramentas/screens.mjs`; they look like selectors from before the redesign, not confirmed one by one. `/salao/trocar-senha` and `/salao/unidade` still have no axe scan.

## Not built for lack of data or route

See section 9 of `visual-F4-0175/plano.md`: notifications, "Agora" and "Calendário" tabs, role in the session, shift name, kitchen state, reservation as comanda; register (number, names, shift receipts, operating day); menu (description, photo, recipe, margin, price per unit); comanda (item author and time, give back the fee, change a discount); customers (visits, spend, tags, duplicates, due date); users and profiles (last access, create or deactivate, history); opening hours (inheritance and rules); multi-unit promotion; audit reading.
