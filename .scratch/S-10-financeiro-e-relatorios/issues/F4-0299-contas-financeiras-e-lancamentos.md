# F4-0299: Contas financeiras, lançamentos, transferência e pagamento com conta

**What to build:** Contas financeiras (caixa da unidade, banco, operadora) com saldo inicial, saldo derivado de lançamentos append-only (saldo materializado travado, conferência soma × saldo), extrato com saldo após, lançamento avulso com categoria e motivo, transferência entre contas (par de lançamentos) com `conta-financeira:transferir` [A][L] e teto cumulativo, desativar conta. Pagar e estornar conta a pagar passa a exigir a conta financeira e lança na mesma unidade de trabalho (ordem de travas: conta a pagar, saldo, teto, auditoria). Escopo de unidade respeitado. Histórias 1 a 9, 11 e 12. ADR novo de contas financeiras e lançamentos.

**Blocked by:** F4-0297

**Touches:** backend/src/Financeiro/**, backend/src/Api/FinanceiroEndpoints*, backend/migrations (nova), backend/src/Permissoes/Application/ModelosDePerfil.cs, frontend/app/src/features/financeiro/** (aba `contas`, pagar), frontend/app/src/features/usuarios/rotulos.ts

**Nature:** mixed

**tdd-scope:** required

**Status:** ready-for-agent

- [ ] Saldo = saldo inicial + soma dos lançamentos (FsCheck) e o extrato mostra saldo após cada linha
- [ ] Dois pagamentos simultâneos na mesma conta e transferências cruzadas A→B e B→A simultâneas: sem impasse, saldo certo
- [ ] Transferência acima do limite recusada no servidor com a razão; teto cumulativo respeitado sob concorrência
- [ ] Estorno gera lançamento inverso; nada é apagado (sem UPDATE/DELETE para a aplicação)
- [ ] Pessoa de uma unidade não vê contas de outra; permitido, negado e outra organização por rota; tabelas novas na RLS e no `DoisTenantsEndpointsTests`
- [ ] Permissões novas nos catálogos, rótulos e perfis modelo no mesmo ticket
