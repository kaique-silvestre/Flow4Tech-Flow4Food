# F4-0174: CI time limits of the browser and integration jobs

**What to build:** governança: o dono aprovou em 2026-11-29 subir o limite do job de testes de navegador de 20 para 30 minutos e o de integração de 30 para 45. Execuções recentes levavam 17-19 e 17-28 minutos e algumas foram canceladas pelo limite.
**Blocked by:** nenhum
**Touches:** .github/workflows/ci.yml, docs/agents/ci-gates.md
**Nature:** objective
**tdd-scope:** not-applicable
**Status:** done

- [x] Limites alterados no ci.yml.
- [x] Razão e data em docs/agents/ci-gates.md.
