# F4-0334: Critério de saída e fechamento da Fase 9

**What to build:** Ferramenta de carga simula 3 horas de serviço numa unidade com 3 praças (300 itens por hora, 40% bar) e mede p95 do envio da rodada até o pedido no fluxo (< 2 s), sem pedido perdido ou duplicado com reentrega forçada, sem trabalho de impressão duplicado com estação reconectando, e com o lançamento do garçom na meta do salão. Testes `R12_`. Tabelas da cozinha na varredura do `DoisTenantsEndpointsTests`, nos testes de RLS, no arquivamento mensal e na restauração (F4-0318, F4-0319). `docs/agents/cozinha.md` novo e linha no índice do `CLAUDE.md`. Suíte completa, CI verde no dev-v2, fatia fechada.

**Blocked by:** F4-0323, F4-0324, F4-0325, F4-0326, F4-0327, F4-0328, F4-0329, F4-0330, F4-0331, F4-0332, F4-0333

**Touches:** backend/tools/Carga/**, testes nomeados `R12_`, backend/tests/Flow4Tech.Tests (DoisTenantsEndpointsTests), docs/agents/cozinha.md, CLAUDE.md (uma linha), docs/tickets.md, spec

**Nature:** objective

**tdd-scope:** required

**Migrações reservadas:** 0810..0819

**Status:** done

- [x] Medição registrada no ticket com os números
- [x] Testes `R12_` verdes
- [x] Suíte completa (local: verde, 3.6 mil testes) e CI verdes no dev-v2
- [x] Fatia S-11 fechada em `docs/tickets.md` e na spec

## Medição (2026-12-26)
Nuvem, 4 CPUs; PostgreSQL 17 em contêiner com 2 CPUs e 2 GB, API presa a 2 CPUs, perfil `pequeno`, varredura do outbox a cada 1 s. As 3 horas (900 itens, 300 por hora, 40% bar) foram tocadas em 9 minutos, 20 vezes mais rápido que o serviço real.

| medida | amostras | p50 ms | p95 ms | p99 ms | máximo ms | meta p95 ms |
|---|---|---|---|---|---|---|
| rodada até o pedido na tela da praça | 900 | 896 | 1409 | 1578 | 1903 | 2000 |
| lançamento do garçom | 450 | 40 | 62 | 445 | 451 | 300 |

- 900 itens lançados e 900 na tela; 688 pedidos esperados e 688 criados; nenhum item sem pedido ou duplicado, com 1.070 eventos reentregues à força.
- 688 papéis para 688 pedidos, todos confirmados na primeira tentativa e nenhum em duas estações, com 761 quedas de conexão.
- Nenhum evento falhou de vez.

O que a medição mudou:
- Com a varredura de 2 s, o p95 no ensaio (75 itens em 1 min) foi de 2.206 ms e reprovou. O padrão passou a 1 s, e o limite de tentativas a 80, para manter os cerca de 80 s antes de estacionar um evento.
- A primeira rodada completa mostrou p95 de 12 s. A causa era o simulador: a cada queda do fluxo ele esperava os pratos em andamento antes de reconectar. Corrigido nele, sem mudança no sistema.

Não coberto: volume `completo` (12 meses de histórico) e várias casas ao mesmo tempo.

CI completo verde no dev-v2 em ca2976c3: https://github.com/kaique-silvestre/Flow4Tech-Flow4Food/actions/runs/52021176233
