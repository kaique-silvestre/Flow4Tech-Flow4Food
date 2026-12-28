# F4-0370: Orçamento por categoria

**What to build:** Aba "Orçamento" no Financeiro, desligada por padrão: por mês e unidade, quanto cada categoria pode gastar, quanto já foi e quanto falta, com "Copiar do mês anterior". O realizado é o mesmo do DRE por competência. Histórias 60, 61, 62, 97, 99.

**Blocked by:** None (can start immediately)

**Touches:** backend/src/Financeiro/**, backend/src/Permissoes/**, backend/src/Plataforma/** (área), backend/src/Api/**, frontend/packages/api-client, backend/migrations, frontend/app/src/features/financeiro/**

**Nature:** mixed

**tdd-scope:** required

**Migrações reservadas:** 0970..0979

**Status:** done

- [x] O realizado bate com o DRE por competência no mesmo mês, com rateio entre unidades
- [x] Copiar não sobrescreve o que já foi preenchido
- [x] Categoria sem orçamento mostra só o gasto
- [x] `orcamento:ver` e `orcamento:gerenciar`; permitido, negado, outra organização; axe limpo; imagens para o dono ver
