# F4-0298: Motor de importação num lugar neutro (prefactor)

**What to build:** Move `MotorDeImportacaoDeCadastros` para fora de `Cardapio` (lugar técnico sem regra de negócio, como o outbox) e faz os importadores de cardápio e de estoque, hoje próprios, usarem o motor, sem mudar comportamento, rotas nem contrato. Make the change easy para F4-0313.

**Blocked by:** None (can start immediately)

**Touches:** backend/src/Cardapio/Application/ImportacaoDeCadastros*, backend/src/Infrastructure/** (destino do motor), importadores de clientes, comissões, contas a pagar, fichas, histórico legado, cardápio e estoque, backend/src/Api/*ImportacaoEndpoints*, backend/modules.dependencies.json, backend/tests/Architecture

**Nature:** objective

**tdd-scope:** required

**Status:** ready-for-agent

- [ ] Todas as rotas de importação existentes respondem igual (testes atuais verdes sem alteração de asserção)
- [ ] Nenhum módulo passa a depender de `Cardapio` só por causa do motor; teste de arquitetura verde
- [ ] openapi.json sem diferença
