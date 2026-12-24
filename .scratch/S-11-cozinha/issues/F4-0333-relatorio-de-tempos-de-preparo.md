# F4-0333: Relatório de tempos de preparo

**What to build:** Contrato `IConsultaDeTemposDePreparo` em `Cozinha` e aresta `Relatorios -> Cozinha`; relatório por praça, produto e faixa horária (até 92 dias): espera, preparo e entrega, média e p90, % no alvo; CSV pelo exportador existente; permissão `relatorio:ver-cozinha` (dono, gerente). Aba nova em Relatórios. Histórias 73 a 76.

**Blocked by:** F4-0326

**Touches:** backend/src/Cozinha/Application/** (contrato), backend/src/Relatorios/**, backend/modules.dependencies.json, backend/src/Api/**, backend/src/Permissoes/**, frontend/app/src/features/relatorios/**, frontend/packages/api-client

**Nature:** mixed

**tdd-scope:** required

**Migrações reservadas:** 0800..0809

**Status:** ready-for-agent

- [ ] Estatística por regra pura (FsCheck contra um cálculo de referência; % no alvo entre 0 e 100)
- [ ] Permitido, negado, outra organização; período acima de 92 dias recusado
- [ ] CSV com neutralização de fórmulas
