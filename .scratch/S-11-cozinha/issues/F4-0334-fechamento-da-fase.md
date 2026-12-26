# F4-0334: Critério de saída e fechamento da Fase 9

**What to build:** Ferramenta de carga simula 3 horas de serviço numa unidade com 3 praças (300 itens por hora, 40% bar) e mede p95 do envio da rodada até o pedido no fluxo (< 2 s), sem pedido perdido ou duplicado com reentrega forçada, sem trabalho de impressão duplicado com estação reconectando, e com o lançamento do garçom na meta do salão. Testes `R12_`. Tabelas da cozinha na varredura do `DoisTenantsEndpointsTests`, nos testes de RLS, no arquivamento mensal e na restauração (F4-0318, F4-0319). `docs/agents/cozinha.md` novo e linha no índice do `CLAUDE.md`. Suíte completa, CI verde no dev-v2, fatia fechada.

**Blocked by:** F4-0323, F4-0324, F4-0325, F4-0326, F4-0327, F4-0328, F4-0329, F4-0330, F4-0331, F4-0332, F4-0333

**Touches:** backend/tools/Carga/**, testes nomeados `R12_`, backend/tests/Flow4Tech.Tests (DoisTenantsEndpointsTests), docs/agents/cozinha.md, CLAUDE.md (uma linha), docs/tickets.md, spec

**Nature:** objective

**tdd-scope:** required

**Migrações reservadas:** 0810..0819

**Status:** ready-for-agent

- [ ] Medição registrada no ticket com os números
- [ ] Testes `R12_` verdes
- [ ] Suíte completa e CI verdes no dev-v2
- [ ] Fatia S-11 fechada em `docs/tickets.md` e na spec
