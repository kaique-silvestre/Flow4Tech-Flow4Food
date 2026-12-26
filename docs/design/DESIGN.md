# Design

register: product
direction: Minimalist (+ Technical touches: tabular figures, controlled density, explicit states)
intensity: internal (transactional; identity comes from type, contrast, grid, data and states, never from effects)
stack: React + Vite SPA, TanStack Router/Query, Tailwind over a project design system (`frontend/design-system`), Radix primitives, React Hook Form + Zod; tests: vitest + testing-library (logic, state, components), Playwright (critical flows and screenshots). Source: `.scratch/S-00-novo-sistema/04-arquitetura.md` A11 (decided; existing stack wins).
viewports: 390x844 (primary: waiter phone), 360x740 (smallest supported), 820x1180 (tablet), 1440x900 (computer)
base source: derived from the approved prototype `.scratch/S-00-novo-sistema/prototipos/index.html` (tokens, components, flows), brief mode `--auto` (2026-11-05). Final font and palette stay open until real use on a device (`05-ux-design` U8): treat token VALUES as provisional, token NAMES as stable.

## Thesis
A calm, neutral phone tool that disappears while a waiter works one-handed in a crowded room: big targets, numbers that line up, one blue action per screen, and no decoration between the waiter and the next item.

## Scene
A waiter standing between tables in a loud, dim-to-bright restaurant, phone in one hand and a tray in the other, glancing for under two seconds at a time: light and dark themes both ship, and every status carries a word or icon so it survives glare and low light.

## Visual parity with the prototype (ADR-022, 2026-11-29)
The prototype also rules density and shape; phone and touch lose no target. Decided by the owner (`.scratch/S-05-gestao-web-e-telas/visual-F4-0175/plano.md`, section 10) and built by the F4-0177 to F4-0195 packages. Deferred, so not yet as the prototype: F4-0188 and F4-0191 to F4-0194. Rationale and the full list: `docs/adr/022-densidade-web-e-janelas.md`.

## Tokens
All values below are OKLCH converted from the prototype hex values (`:root` and `[data-theme=dark]` in the prototype). Neutrals carry 0.005-0.04 chroma toward the brand hue (about 263).

color, light:
- bg `oklch(0.979 0.001 0)` (page), surface `oklch(1 0 0)` (cards, sheets), surface-2 `oklch(0.957 0.019 263)` (brand-soft: selected chip, highlighted row), hover `oklch(0.965 0.002 260)`
- ink `oklch(0.208 0.040 266)`, ink-muted `oklch(0.508 0.032 260)` (5.5:1 on bg, 5.8:1 on surface; the floor for any text), ink-faint `oklch(0.661 0.026 262)` (2.9:1: **decorative or disabled only, never text that carries information**)
- accent `oklch(0.542 0.180 263)`, accent-ink `oklch(1 0 0)` (5.2:1), border `oklch(0.928 0.006 265)`, border-strong `oklch(0.872 0.009 258)`
- semantic: success/open `oklch(0.524 0.086 170)` on soft `oklch(0.957 0.014 169)`; warning/waiting marker `oklch(0.674 0.133 77)`, warning TEXT `oklch(0.496 0.101 72)` on soft `oklch(0.960 0.028 87)` (5.5:1); error/alert `oklch(0.554 0.162 14)` on soft `oklch(0.962 0.013 6)` (4.6:1); info/closed `oklch(0.711 0.035 257)` with text `oklch(0.508 0.032 260)`
- scrim: ink at 45% opacity behind sheets.

color, dark (neutral grey, never brown):
- bg `oklch(0.177 0.009 264)`, surface `oklch(0.217 0.011 261)`, border `oklch(0.288 0.016 264)`, ink `oklch(0.967 0.003 0)` (17:1), ink-muted `oklch(0.737 0.022 264)` (8:1), accent `oklch(0.727 0.143 257)` with accent-ink `oklch(0.187 0.043 266)` (7.7:1), success `oklch(0.742 0.114 165)`, warning `oklch(0.774 0.130 81)`, error `oklch(0.725 0.145 12)`.
- scrim: black at 60%.

type:
- family: Geist (one family for titles, UI and numbers), fallback `system-ui, -apple-system, "Segoe UI", sans-serif`. Self-host the font files (no Google Fonts request at runtime: the app must load on a weak connection).
- `font-variant-numeric: tabular-nums` on every price, quantity, number and count; amounts always as `R$ 1.234,56`.
- scale, phone (fixed rem, base 16px): 0.8125 (meta), 0.875 (secondary), 1 (body), 1.0625-1.125 (buttons and list rows), 1.25 (sheet title), 1.5 (screen title), 2 (big total), 2.75 (keypad entry). Line heights 1.35 body, 1.15 numerals and titles.
- scale, web (from 500px, ADR-022, base 14px): 12 (label), 13 (meta, table heading, small button), 14 (body, button), 16 (name on a card), 20 (window title), 22 (record title), 26 (total on a card), 28 (page title), 32 (indicator), 44 (keypad entry). 11 only for the `kbd` hint.
- Weights 400, 500, 600, 700. `text-wrap: balance` and slightly negative tracking on titles.

space: 4 / 8 / 12 / 16 / 24 / 32 / 48. Screen side gutter 16. Row padding 12-14 vertical. Vary rhythm: tight inside a row, 24 between groups.

pressed chip: on the phone it fills with the accent. From 500px it takes the prototype look (surface fill, ink text, border-strong), and only inside a sheet, where the pressed and the idle chip sit on the same white, it adds an ink frame twice as thick (F4-0177); outside a sheet that frame read as a focus ring that never left.

radius: sm 12 (inputs inside sheets, small buttons), md 14 (buttons, fields, chips), lg 16 (cards, grouped blocks, windows), sheet 20 (top corners only), pill 999 (only what the prototype draws as a pill). Tabs are underlined and status badges have no pill (ADR-022). Nothing at or above 24 on cards or inputs.

shadow: none on content. One level for a sheet over scrim: `0 -2px 8px` at 10% ink. On the web, the three levels of the prototype for what floats: menu `0 8px 24px` at 12%, popover `0 14px 40px` at 22%, window `0 16px 48px` at 28% (ADR-022). Content is separated by 1px borders.

motion: 150-250ms, ease-out-expo (`cubic-bezier(0.16, 1, 0.3, 1)`). Sheets slide on transform; button press `scale(0.98)`; undo countdown is a linear bar. `prefers-reduced-motion`: sheets crossfade, no scale, countdown stays but without animation of position. No page-load choreography.

touch (phone, and any coarse pointer): minimum target 44px; primary buttons 52px high; keypad keys at least 62px high; quantity steppers 44x44 with 8px between them.
web density (`(min-width: 500px) and (pointer: fine)`, set on `:root`, ADR-022), touch / web: button 52/34, small button 44/30, field 48/34, chip 44/30, tab 46/42, list or table row 52/44, focus ring 3/2.

## Layout fingerprint
shell: single column, safe-area aware. Sticky top bar (back, breadcrumb "Comandas > Mesa 12", running total, state badge with elapsed time). Content scrolls. Sticky bottom action bar for the one primary action of the screen, above the bottom tab bar when there is one. Bottom sheets for short tasks (new comanda keypad, send round, close bill). Tab bar at the bottom filtered by permission; the first slice shows only what the profile can use (Comandas, Caixa).
composition: split working surface on the comanda screen: what is already on the bill on top (compact rows, 4 to 5 visible), the picker below (search, category tabs, frequent items) so the waiter never leaves the screen to add an item; the bill area shrinks as the picker is used.
rhythm: dense inside rows (quantity, name with small modifier line, price on one baseline), generous around the primary action; on the phone, 1px dividers inside a list and cards where the prototype draws them; on the web, tables inside cards, indicator cards and sectioned cards as the prototype draws them (ADR-022).
responsive shift: 390 is the design size; 360 drops the third line of secondary text and keeps targets at 44px; from 500px up the tablet and computer layouts take over (ADR-019, "Several screens and web management").

## Signature
The **round bar** (barra de rodada): a sticky bar that appears the moment the first item is staged and reads "5 itens não enviados · R$ 96,50 · cozinha e bar só recebem ao enviar" with one accent button "Enviar". After sending, the same slot shows an 8-second **undo** countdown, and a persistent **pending-actions queue** chip when the connection drops ("Sem conexão. Nada se perde."). It is what separates "staged" from "sent" at a glance and carries the offline promise. It appears on the comanda screen only.

## Anti-references
- The prototype's "Agora" home: four metric cards under a hero revenue number (hero-metric template, identical card grid). The home is not built; the indicator cards of the prototype's Comandas, Mesas and Caixa screens on the web are not this anti-reference (ADR-022).
- The floating dashed "configuration bubble" of the prototype: a design tool, never shipped.
- The shell of the old Flow4Tech system (sidebar, top bar, KPI strip, card grid) on a phone.
- A "bar" theme: wood, serif, cream or sand backgrounds, hand-drawn art.
- Status by color alone (a green or red dot without a word).
- A confirmation modal before every send (the decision is send-then-undo; the confirmation before sending stays an option, `05` U4).

## Explored and discarded
- **Wizard** (open comanda, pick table, add items, send, as four full screens): discarded; breaks the "first item in under 10 seconds, each next item in two taps" goal.
- **Side panel / large dialog over the list** for the comanda: discarded on a phone; the full screen with the split bill and picker won (computer: window; tablet: panel; ADR-022).
- **Item grid of product tiles**: discarded on the phone in favor of a dense list with a big `+` and `×N` per row; a tile grid hides price and code and makes the frequent list slower to scan. The web comanda window uses the product grid of the prototype (ADR-022).
- Winner: full-screen comanda with split bill and picker, bottom sheets for short tasks, sticky round bar.

---

## Salão (mobile slice)
refs: docs/design/refs/salao/02.png, 03.png, 04.png, 05.png, 07.png, 12-offline.png, 13-fila.png (01.png only for tokens; not a screen of this slice)
structure:
- 02 (comanda): top bar with back, breadcrumb, total and state badge with elapsed time; bill rows (quantity, name, modifier line, "Cancelar", price); search field; category tabs (Frequentes first); "last time at this table" card with "Adicionar tudo"; frequent rows with `×N` and `+`; bottom bar "Repetir rodada" (accent) and "Fechar conta" (secondary).
- 03 (send round): bottom sheet with breadcrumb, title, one sentence about where it goes and the undo window, itemized list, "Voltar" and the accent "Enviar agora" (focus ring visible).
- 04 (new comanda): bottom sheet with a huge number entry, free-table chips, a 3x4 keypad (Apagar, 0, Cancelar), secondary "Dar um nome", accent "OK" disabled until there is a value.
- 05 (close bill): bottom sheet with consumption, service charge toggle, total, "receive" amount field, and one button per payment method. **Only the cash button exists in this slice**, plus the change calculation (see conflicts).
- 07 (dark, staged round): same layout, staged rows with steppers (− and +) in accent numerals, sticky round bar "N itens não enviados" with accent "Enviar".
- 12 and 13: offline banner above the bill ("Você pode seguir lançando. Nada se perde.") and the visible queue of pending actions.
skin: base tokens (the prototype already uses them). Deviations: none.
components:
- Top bar, bill row, staged row with stepper, product row (`×N`, `+`), search field, category tabs (Radix Tabs), suggestion card, status badge (marker + word; Radix none, project component), bottom sheet (Radix Dialog styled as a sheet, project component), keypad (project component, no native input), round bar (project component), undo toast (Radix Toast with action), offline banner and queue (project component), primary/secondary button, chip (project, from the design system package).
- States for every interactive one: default, hover (pointer only), focus-visible (3px accent ring, never clipped by a sheet), active (`scale(0.98)`), disabled (45% opacity plus the reason in text when it blocks the flow), loading (inline spinner inside the button only while a request is in flight; the staged item is shown immediately), error (inline message with a retry action).
- Status badge vocabulary: Aberta (success marker), Aguardando pagamento (warning marker), Parada há 1h 12min (alert marker), Fechada (neutral marker). Marker shape differs per status in addition to the word.
states:
- loading: skeleton rows for the list of comandas and for the picker; never a centered spinner.
- empty: list of comandas ("Nenhuma comanda aberta. Toque em Nova comanda."), search with no results ("Nada com 'xyz'. Tente o código do produto."), cash register closed ("Caixa fechado. Abra o caixa para receber.").
- error: load failure with a "Tentar novamente" banner; send failure keeps the round staged and shows what did not go.
- success: toast "Rodada enviada · Desfazer" for 8 seconds; closing the bill returns to the list with the comanda marked Fechada.
- live stream down (F4-0140): while the comandas list reconnects to its live stream, a `Notice` (info, polite status) above the list with the clock icon and the words "Reconectando ao vivo. A lista continua aqui e se atualiza sozinha."; never a modal, the list stays usable and the notice leaves when the stream is back (not shown when the offline banner already says there is no connection).
- feature-specific: offline (banner plus queue, items keep being staged and are sent in order when the connection returns), concurrency conflict (the comanda changed on another device: a non-blocking notice "Esta comanda foi alterada" and a refresh that keeps the staged items), no permission (the action is absent, not disabled, unless explaining it helps; a 403 shows "Você não tem permissão" without leaking why), temporary-password session (only the change-password screen is reachable).
flows:
1. Login (e-mail or operational user + password + organization), forced password change when temporary, unit selection when more than one.
2. Open the cash register (choose register, informed float), close it (count, result).
3. New comanda by keypad (table number or name) and first item in under 10 seconds.
4. Add items (`+`, `×N`, search, frequent, repeat last round), stage, send, undo within 8 seconds.
5. Cancel an item with a mandatory reason.
6. Close the bill: total with service charge, amount received in cash, change shown large, confirm; comanda becomes Fechada.
7. Lose and regain connection while staging and sending.
mobile: this slice IS mobile. Route `/salao`, installable PWA. At 360px secondary lines may truncate with an ellipsis but price and quantity never do.
conflicts:
- Prototype close sheet offers Pix, Crédito, Débito, Vale-refeição, "Pedir pagamento" and "Dividir igualmente": **base slice has cash only**; structure kept, the other buttons are not rendered (not shown as disabled), amount field gains the change line. They come back in Phase 2.8.
- Prototype tab bar (Agora, Comandas, Calendário, Avisos, Mais): the app shows Comandas, Mesas, Caixa and "Mais" (Cardápio, Usuários, Sair); Agora, Calendário and Avisos have no data and are not rendered (ADR-022).
- Prototype caixa on mobile is "Em breve" (`05` U18, point 7) but roadmap 1.12 requires open and close in the slice: **no reference image**; designed from the base tokens and the U18 rules (float is not a sale, blind count hides the expected cash, difference shown in words).
- Entry screens (login, unit selection, forced password change; F4-0336): a laid table seen from above on a blue checked tablecloth (`features/entrar/mesa.svg`, drawn for the project) beside the form, which sits directly on the page with no card, the brand above it. From 1000px the table is the left half with one sentence; under 1000px it is a band on top (176px on the phone, 380px on the tablet). The tablecloth is the same in both themes; one accent button, fields 50px with a leading icon, title 28px. Show password is an eye with an accessible name (owner decision, 2026-12-26).
- No reference for login, unit selection, forced password change, comanda list, empty/skeleton/error states: **authorial mode** for these screens; the user can add refs under `docs/design/refs/salao/` or accept authorial.
- The prototype's "dar um nome" and number-only entry both exist; with `Usar mesas` off the field reads "Comanda 7", not "Mesa 7" (`05` U4).
- decided 2026-11-15 by the owner (F4-0133): the ONLY visual identity is the prototype `index.html`, in both `#m=mobile` and `#m=web`; every other identity and palette prototype was deleted. Token values still follow that file.
- approved: 2026-11-06 by the owner: follow the approved prototype `.scratch/S-00-novo-sistema/prototipos/index.html` as the visual reference; the authored screens in `docs/design/refs/salao/autoral/` stand as the first slice. Token VALUES stay provisional (see base source).

---

## Several screens and web management
Source of every rule: the prototype `.scratch/S-00-novo-sistema/prototipos/index.html` (`#m=mobile`, `#m=web`); line numbers refer to that file. Breakpoints and rationale: ADR-019. Nothing here is invented beyond the prototype; the gaps the owner answered are listed at the end.

breakpoints (px, mobile-first): phone under 500 (l. 119, `max-width:499.98px`); tablet 500 to 999; computer 1000 and up, compact 1000 to 1279 and full from 1280 (l. 1048, 1050, 1943). No other number in any screen.
navigation: phone = bottom tab bar (`.tabbar`, l. 2269, `#m=mobile`); tablet = rail 72 px (`body.rail`, l. 866); computer = sidebar 200 px compact (l. 1050) or 264 px full (l. 865), collapsible to the rail with `[` (l. 7369). The user's manual choice beats the automatic one (`flow.sidebar`, l. 8338).
sheets, panels, windows (ADR-022): phone keeps bottom sheets (`#m=mobile&c=12&sheet=...`) with a handle and a breadcrumb; from 500 up every sheet is a centered window, `sm` 440, `md` 600, `lg` 760, `xl` 1040 or `ficha` 820x760 (header, tabs, body, save bar). The computer opens the comanda in a 1120x780 window over the list (`#m=web&open=3`); the tablet keeps the 420 px side panel (ADR-019), only while a comanda is open and overlaid on the list.
shell (ADR-022): on the computer `/salao` and the central de comandas are one screen (`/gestao/comandas` redirects; its filters sit behind "Filtros"). The side menu is grouped, with "Usuários" and "Perfis e permissões"; Reservas (Operação) and Horário de funcionamento (Administração) stay as items. The floating web "+" button of the prototype is not built.
behavior: where the prototype would act differently (free table, change of table, occupied table, closing the bill, repeating a round, "Ligada" in the promotion editor) the app keeps its behavior; the one change is Enter sending the round on the computer (keyboard below).
list and detail: the prototype collapses the board and split to one column at 1100 or less (l. 1879, 1943) and puts list and detail side by side above it (`.sal-split`, 1fr + 340 px, l. 1880; `#m=web&view=table` for the table). The app maps the prototype's 900, 1100 and 1180 cuts to 1000 or 1280, or to a container query (ADR-022).
density: the web measures are in "Tokens" above (ADR-022); `--density` and `--text-scale` of the prototype (l. 81-82) are not built. Content padding is the web one of the prototype, tighter below 1280 (l. 1051); the context block `.ctx` hides there (l. 1053). Phone and touch targets stay 44 px.
keyboard (computer, `#m=web`, l. 31 and 7350-7374): `N` new comanda (table or name + Enter); in the dialog, typing "3 chope" + Enter adds the item, Enter with the search empty sends the round, `Esc` closes (innermost layer first: menu, then cancel, then dialog); `[` collapses the menu; `Ctrl+K` / `Cmd+K` opens the search palette. Single-key shortcuts are off while a field has focus or a modifier is held (l. 7366).
focus: visible ring on every control (`:focus-visible`, 2px brand, l. 112); rows are keyboard targets with Enter or Space (l. 3877); arrow keys move inside menus and the picker (l. 3423, 7352); `Esc` returns focus to the control that opened the layer (l. 7372, `b.focus()`); `prefers-reduced-motion` removes animation (l. 123).

Owner answers (the prototype does not decide):
1. The rail stays up to 999 (ADR-019).
2. Tablet 500 to 999: comanda in the 420 px side panel (ADR-019, kept by ADR-022).
3. `N`, `Ctrl+K` and `[` are computer only (ADR-019).
4. Tablet is the web layout with the rail (ADR-019).
