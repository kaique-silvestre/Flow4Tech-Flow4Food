# F4-0162: total JS and CSS budget raised for the management screens (owner approval)

**What to build:** governança: o dono aprovou em 2026-11-28 subir o teto gzip do app de 240 para 265 kB (JS total) e de 9,5 para 10 kB (CSS), porque as telas F4-0148, F4-0152, F4-0154 e F4-0156 cabem uma a uma e não juntas. Os limites de entrada e de maior arquivo não mudam.
**Blocked by:** F4-0159
**Touches:** frontend/app/bundle-budget.json, docs/agents/ci-gates.md
**Nature:** objective
**tdd-scope:** not-applicable
**Status:** done

- [x] Tetos em frontend/app/bundle-budget.json: jsTotalGzipKb 240 -> 265, cssTotalGzipKb 9.5 -> 10.
- [x] Razão e data registradas em docs/agents/ci-gates.md.
