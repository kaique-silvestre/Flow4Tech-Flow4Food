# F4-0362: Gerar a conta a pagar do cachê

**What to build:** No financeiro do evento, cada custo tem "Gerar conta a pagar", com vencimento e categoria. O custo passa a mostrar a conta e a situação dela. Histórias 32.

**Blocked by:** F4-0361

**Touches:** backend/src/Calendario/**, backend/src/Financeiro/** (contrato), backend/src/Api/**, frontend/packages/api-client, frontend/app/src/features/agenda/**

**Nature:** mixed

**tdd-scope:** required

**Migrações reservadas:** 0890..0899

**Status:** ready-for-agent

- [ ] Tocar duas vezes gera uma conta só, por custo e data
- [ ] Exige também a permissão de criar conta a pagar
- [ ] Conta cancelada no financeiro libera gerar de novo; a tela mostra a situação real
- [ ] O valor entra uma vez no DRE
