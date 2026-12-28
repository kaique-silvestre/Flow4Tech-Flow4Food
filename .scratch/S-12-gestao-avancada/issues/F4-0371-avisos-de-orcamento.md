# F4-0371: Aviso ao chegar em 80% e 100% do orçamento

**What to build:** Quando uma conta leva a categoria a 80% ou a 100% do mês, quem vê o orçamento é avisado, uma vez por faixa. O lançamento nunca é bloqueado. Histórias 63, 64.

**Blocked by:** F4-0370

**Touches:** backend/src/Financeiro/** (consumidor), backend/src/Notificacoes/**, frontend/app/src/features/avisos/**

**Nature:** mixed

**tdd-scope:** required

**Migrações reservadas:** 0980..0989

**Status:** ready-for-agent

- [ ] Pelo caminho real do outbox, com entrega repetida: um aviso por faixa, mês e categoria
- [ ] Pular direto para mais de 100% gera só o aviso de estouro
- [ ] Cancelar a conta ou aumentar o orçamento encerra o aviso
- [ ] Área desligada não avisa
