# F4-0265: Lançamentos simultâneos na mesma casa dão erro 500 (deadlock)

**What to build:** Vários garçons da mesma casa abrem comandas e lançam rodadas ao mesmo tempo sem erro. Hoje o PostgreSQL detecta deadlock (40P01) e a API responde 500: a linha de `outbox_organizacoes_pendentes`, gravada pelo gatilho da fila de eventos, e a trava da trilha de auditoria são tomadas em ordens inversas por pedidos da mesma organização. Achado do F4-0252: 11 deadlocks em 25 s com 8 garçons. Histórias 33 e 34.

**Blocked by:** None (can start immediately). Bloqueia a medição oficial do F4-0252 e o piloto.

**Touches:** backend/src/Infrastructure/Outbox/**, backend/src/Infrastructure/Audit/**, backend/migrations/0300_*, backend/tests/**, docs/adr/003-*, docs/agents/dados-e-tenant.md, docs/runbooks/carga.md

**Nature:** objective

**tdd-scope:** required (seam: rota HTTP autenticada contra PostgreSQL real, com pedidos simultâneos)

**Status:** done

- [x] Teste de concorrência por rota falha no código atual com 40P01 e passa depois
- [x] Nenhum evento perdido: organização com evento pendente está sempre registrada, inclusive com o despachante encerrando a pendência ao mesmo tempo
- [x] Trilha de auditoria continua encadeada e verificável sob concorrência
- [x] Ordem das travas por organização escrita no ADR ou no guia de dados
- [x] Cenário `pico` em smoke sem deadlock e sem 500
