# Cozinha e bar (módulo `Cozinha`, S-11)

Aresta `Cozinha -> Comandas, Cardapio, Notificacoes`. Decisões da fila: ADR-039.

- **Praças e destino** (F4-0324, migração 0710): ver "Praças da cozinha" em `salao.md`.
- **Fila de preparo** (F4-0325, migração 0720): `FilaDePreparo.ReconciliarAsync` é o único caminho que cria ou muda item a partir da comanda, chamado por `ConsumidorDaCozinha` (um por tipo de evento, dentro da transação do despachante). Consumidor novo não aplica diferença: chama a reconciliação. A regra é pura (`ReconciliacaoDePreparo` em `Domain/Preparo.cs`).
- **Quem escreve na fila** chama `IFilaDePreparoStore.TravarAsync` antes de ler, marca os pedidos tocados com `versao + 1` e termina em `GravarVersaoAsync`. Sem isso o fluxo perde a mudança.
- **Rotas** (`Api/CozinhaFilaEndpoints.cs`, `cozinha:ver-fila`, sem valores): `GET /cozinha/fila?pracaId=` (pedidos com algo a fazer ou a confirmar, mais antigos primeiro, até 300) e `GET /cozinha/fluxo?pracaId=` (SSE: `resync` ao conectar, `pedido` a cada mudança, também quando o pedido sai da fila). `Sse.TransmitirAsync` é o laço comum com `/comandas/fluxo`: revalida sessão, unidade e permissão.
- **Perfil modelo** "Cozinha e bar" (`cozinha`), coluna K da matriz 02d: vê a fila e o estoque que usa; não vê comanda, preço nem caixa.
- **Testes**: `PreparoRulesTests` (regra) e `FilaDePreparoEndpointsTests` (caminho real do outbox; `EntregarParaACozinhaAsync` espera a entrega mesmo com o despachante do host rodando).
