# F4-0221: E2E da API simulada sem a rota de estoque e apt sem tentativas no CI

**What to build:** Corrigir o CI do push `0acac9ea` (run 48328214419). (1) O seletor de itens da comanda chama `GET /estoque/producao` (Fase 3); a API simulada do Playwright não conhecia a rota, a chamada ia à API real, voltava 401 e o app caía no login (specs de comandas: promoção, tablet, computador, quatro resoluções; o job estourou os 30 min). (2) O `apt-get update` do F4-0220 falhou uma vez no job `dast` por rede; passa a ter `Acquire::Retries=5`.

**Blocked by:** F4-0220

**Touches:** frontend/app/e2e/api-simulada.ts, Dockerfile, docs/tickets.md

**Nature:** objective

**Status:** done

- [x] `/estoque` entra nas rotas simuladas e `GET /estoque/producao` responde lista vazia por padrão (as 4 specs: 62 passaram, 0 falharam, localmente com a API do compose)
- [x] `apt-get` da imagem com tentativas (imagem local construída: `libc-bin` 2.39-0ubuntu8.13)
