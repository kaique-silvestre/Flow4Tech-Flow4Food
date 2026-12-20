# F4-0249: Matriz de permissões dos perfis de fábrica

**What to build:** Matriz versionada perfil x permissão x limite x escopo, conferida contra o catálogo do código e o motor de autorização. História 26.

**Blocked by:** None (can start immediately)

**Touches:** backend/tests/Authorization/**, backend/tests/Flow4Tech.Tests/**, docs/agents/autorizacao.md

**Nature:** objective

**tdd-scope:** required (seam: rota HTTP autenticada ou linha de comando contra PostgreSQL real; regras puras em unitário)

**Status:** ready-for-agent

- [x] Toda célula é verificada: permitido, negado ou com limite
- [x] Permissão nova sem linha na matriz falha o teste
- [x] Casos fixos: negar vence, ninguém altera as próprias permissões, dono protegido, escopo por unidade, conta operacional sem administração
- [x] Diferenças contra `02d` listadas para o dono, sem mudar perfis por conta própria
