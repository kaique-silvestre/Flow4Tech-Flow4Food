# F4-0252: Dados de volume e teste de carga

**What to build:** Gerador de volume determinístico e cenários k6: pico do salão, fechamento do turno, relatório longo durante o pico e importação grande. Histórias 33 a 37.

**Blocked by:** None (can start immediately)

**Touches:** backend/tools/**, docs/runbooks/carga.md, compose de carga

**Nature:** objective

**tdd-scope:** required (seam: rota HTTP autenticada ou linha de comando contra PostgreSQL real; regras puras em unitário)

**Status:** em andamento (ferramenta integrada; a medição oficial espera o F4-0265 e a máquina livre)

- [x] Semente fixa gera sempre os mesmos dados; recusa banco que não seja local
- [ ] Uma casa com 1.500 comandas por dia ao lado de outras duas organizações
- [ ] Relatório versionado com máquina, commit, volume, p95, erros e fila do outbox contra as metas de `02b`
- [ ] Medição feita com a máquina sem outra carga; meta não atingida vira ticket com a causa
