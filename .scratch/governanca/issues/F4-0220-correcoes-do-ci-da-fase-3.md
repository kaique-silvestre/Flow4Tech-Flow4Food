# F4-0220: Correções do CI depois do push da Fase 3

**What to build:** Corrigir as falhas do CI do push `8f043906` (run 48314229120): Trivy em `libc-bin` (CVE-2026-136270) e `ObjectDisposedException` no `OutboxWorker.StopAsync` (3 testes de integração).

**Blocked by:** F4-0216

**Touches:** Dockerfile, backend/src/Infrastructure/Outbox/**, backend/tests/Outbox/**, docs/tickets.md

**Nature:** objective

**Status:** done

- [x] Imagem do deploy com `libc-bin` e `libc6` em 2.39-0ubuntu8.13, rodando como `app` (conferido com `docker build` local)
- [x] `OutboxWorker.StopAsync` não falha depois de `Dispose` (teste `OutboxWorkerTests`)
