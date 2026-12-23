# F4-0289: Critério de saída e fechamento da Fase 6

**What to build:** Exercita o critério de saída de R9 (cada estado de assinatura bloqueia e libera conforme a tabela, impersonação testada, botões de emergência exercitados), integra no dev-v2, roda a suíte completa e o CI, atualiza `docs/agents/plataforma.md`, CLAUDE.md (só ponteiro) e fecha a fatia.

**Blocked by:** F4-0275..F4-0288

**Touches:** docs/**, .scratch/S-09-control-tower-e-cobranca/**, backend/tests/**

**Nature:** objective

**Status:** done

- [x] Critério de saída de R9 coberto por teste nomeado (prefixo `R9_`, lista no packet)
- [x] Build, orçamento de bundle e e2e com axe do `control` no CI (`bundle-budget-control`, `control-e2e`, no `gates`)
- [x] Decisões do dono de 2026-12-21 e pendências em aberto registradas no `spec.md`
- [x] CI verde no dev-v2 (run 51227776908, commit 57f20efb, 2026-12-23)
- [x] Fatia fechada em `docs/tickets.md`
