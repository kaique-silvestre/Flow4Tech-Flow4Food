# F4-0380: Critério de saída e fechamento da Fase 8

**What to build:** Uma simulação de um mês (compras com aumento, eventos semanais, pedidos, orçamento e uso do assistente) confere margem, resultado do evento e gasto contra valores calculados à parte. O lançamento do garçom mantém a meta de tempo. As telas são conferidas juntas quanto à simplicidade. Histórias 97 a 101.

**Blocked by:** F4-0355 a F4-0379

**Touches:** backend/tests/**, backend/tools/Carga, docs/**, .scratch/S-12-gestao-avancada/**

**Nature:** mixed

**tdd-scope:** required

**Migrações reservadas:** 1070..1079

**Status:** ready-for-agent

- [ ] Testes `R11_` da simulação passam
- [ ] Envio da rodada dentro da meta com os consumidores novos ligados
- [ ] Mês com evento e venda arquiva e volta; tabelas novas nos testes de isolamento
- [ ] Com tudo desligado, os menus e as telas ficam como antes da fase
- [ ] Suíte completa e CI verdes no `dev-v2`; guias de uso e `docs/agents` atualizados
- [ ] Um mês de operação real registrado como pendência do piloto
