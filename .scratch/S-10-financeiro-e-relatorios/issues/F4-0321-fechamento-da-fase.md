# F4-0321: Critério de saída e fechamento da Fase 7

**What to build:** Ferramenta de carga gera 12 meses de uma casa grande (1.500 comandas/dia) e mede p95 de vendas, DRE, CMV e fluxo de 12 meses (< 10 s ou 202 assíncrono) e do dia (< 3 s), sem o salão perder a meta. Testes do critério de saída com prefixo `R10_`: relatórios longos, arquivar e restaurar a camada fria, pacote do contador. Suíte completa, CI verde no dev-v2, `docs/agents/` atualizado (arquivo novo de financeiro e ciclo de vida), fatia fechada no índice.

**Blocked by:** todos os tickets F4-0297..F4-0320

**Touches:** backend/tools/Carga/**, testes nomeados `R10_`, docs/tickets.md, spec, docs/agents/** (financeiro, ciclo de vida)

**Nature:** objective

**tdd-scope:** required

**Status:** ready-for-agent

- [x] Medição registrada no ticket com os números
- [ ] Testes `R10_` verdes
- [ ] Suíte completa e CI verdes no dev-v2
- [ ] Fatia S-10 fechada em `docs/tickets.md` e na spec

## Medição (2026-12-26, nuvem, 20 garçons ao mesmo tempo)
Casa grande com 361 mil comandas em 12 meses. p95 dos relatórios de 12 meses: 2,1 s (meta 10 s); do dia: 0,7 s (meta 3 s). Maior tempo medido: vendas por garçom 2,8 s, DRE 1,4 s, fluxo de caixa 1,1 s, CMV 0,6 s. `POST /relatorios/periodo` de 12 meses: 202 em 47 ms. Salão: lançar item 142 ms (meta 300), abrir comanda 219 ms (meta 500) com a API aquecida; 575 ms na primeira onda logo após ligar a API. Tabela, ambiente e limites: `docs/runbooks/carga-relatorio-2026-12-26.md`.

A medição achou a lista de contas a receber devolvendo 56 MB, e os filtros da tela com situações que a rota recusa: corrigidos no F4-0350.
