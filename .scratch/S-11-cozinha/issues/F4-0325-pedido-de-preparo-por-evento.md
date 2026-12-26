# F4-0325: Pedido de preparo por evento e fluxo da cozinha

**What to build:** Consumidor de `RodadaEnviada` monta um pedido de preparo por (rodada, praça) com itens em `novo` (decisão 1), lendo pelo contrato do F4-0323; itens "não passa" nascem `entregue`; unidade sem fila não grava nada. Consumidores de `RodadaDesfeita`, `ItemAlterado`, `ItemCancelado`, `ComandaCancelada`, `ItensTransferidos`, `ComandaTransferida`, `ComandaJuntada`. Rota de leitura da fila por unidade e praça (`cozinha:ver-fila`, sem valores) e fluxo SSE `/cozinha/fluxo` no padrão de `/comandas/fluxo`. Perfil modelo Cozinha e bar (K). ADR novo da cozinha. Histórias 15 a 23, 59, 60, 77, 79, 80.

**Blocked by:** F4-0324

**Touches:** backend/src/Cozinha/** (pedidos, itens de preparo, consumidores, fluxo), backend/src/Api/** (rotas e SSE), backend/migrations (nova), backend/src/Permissoes/** (cozinha:ver-fila, perfil K), docs/adr (novo), frontend/packages/api-client

**Nature:** objective

**tdd-scope:** required

**Migrações reservadas:** 0720..0729

**Status:** ready-for-agent

- [ ] Caminho real do outbox: rodada com itens de cozinha e bar vira dois pedidos; reentrega duplicada não duplica
- [ ] Reconciliação pelo id do item: eventos fora de ordem, transferência e junção antes da leitura não perdem nem duplicam item; mudança só na observação aparece
- [ ] Tabelas sem FK para `comandas`, `rodadas` e `itens_comanda` (arquivamento mensal)
- [ ] Desfazer, alterar, cancelar e transferir atualizam o pedido como na spec
- [ ] Fluxo: resync na conexão, evento por pedido alterado, sessão revogada encerra
- [ ] Leitura sem valores; permitido, negado, outra organização; RLS nas tabelas novas
