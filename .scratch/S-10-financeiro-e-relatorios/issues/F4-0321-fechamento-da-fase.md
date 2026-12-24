# F4-0321: Critério de saída e fechamento da Fase 7

**What to build:** Ferramenta de carga gera 12 meses de uma casa grande (1.500 comandas/dia) e mede p95 de vendas, DRE, CMV e fluxo de 12 meses (< 10 s ou 202 assíncrono) e do dia (< 3 s), sem o salão perder a meta. Testes do critério de saída com prefixo `R10_`: relatórios longos, arquivar e restaurar a camada fria, pacote do contador. Suíte completa, CI verde no dev-v2, `docs/agents/` atualizado (arquivo novo de financeiro e ciclo de vida), fatia fechada no índice.

**Blocked by:** todos os tickets F4-0297..F4-0320

**Touches:** backend/tools/Carga/**, testes nomeados `R10_`, docs/tickets.md, spec, docs/agents/** (financeiro, ciclo de vida)

**Nature:** objective

**tdd-scope:** required

**Status:** ready-for-agent

- [ ] Medição registrada no ticket com os números
- [ ] Testes `R10_` verdes
- [ ] Suíte completa e CI verdes no dev-v2
- [ ] Fatia S-10 fechada em `docs/tickets.md` e na spec
