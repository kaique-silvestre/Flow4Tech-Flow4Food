# F4-0300: Fechamento do turno e quitação de fiado lançam nas contas financeiras

**What to build:** O consumidor de `caixa.turno-fechado` lança o dinheiro conferido na conta caixa da unidade; sangria com destino informado vira transferência; a quitação de fiado publica evento e vira entrada na conta do método. Idempotente. Arestas `Financeiro -> Caixa, Pagamentos`. Histórias 10 e 20.

**Blocked by:** F4-0299

**Touches:** backend/src/Financeiro/Application/** (consumidores), backend/src/Caixa/Application/** (contrato), backend/src/Pagamentos/Application/** (evento da quitação), backend/modules.dependencies.json

**Nature:** objective

**tdd-scope:** required

**Status:** ready-for-agent

- [ ] Turno fechado gera um lançamento; reentrega do evento não duplica (caminho real do outbox)
- [ ] Unidade sem conta caixa: evento fica pendente com motivo legível, não perde nem quebra o consumidor
- [ ] Quitação de fiado entra na conta do método uma vez
- [ ] Teste de arquitetura sem ciclo
