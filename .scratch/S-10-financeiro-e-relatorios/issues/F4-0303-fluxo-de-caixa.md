# F4-0303: Fluxo de caixa realizado e projetado

**What to build:** Fluxo por semana e mês: realizado pelos lançamentos, projetado pelas contas a pagar e a receber abertas por vencimento, saldo inicial e final, filtro por unidade e conta, dia com saldo projetado negativo destacado (palavra e ícone), abrir a origem de cada linha. Leitura somente leitura com limite de 15 s. Histórias 28 a 31.

**Blocked by:** F4-0301, F4-0302

**Touches:** backend/src/Financeiro/Application/** ou backend/src/Relatorios/** (consulta), backend/src/Api/**, frontend/app/src/features/financeiro/** (aba `visao`)

**Nature:** mixed

**tdd-scope:** required

**Status:** ready-for-agent

- [ ] Totais de um período conhecido batem em centavos (realizado e projetado)
- [ ] Saldo inicial = saldo das contas na data
- [ ] Sem `financeiro:ver` a rota recusa; escopo de unidade aplicado
- [ ] Tela segue `#screen=financeiro&ntab=visao`; axe sem violação
