# 039. Cozinha: pedido de preparo por reconciliação da comanda

- Status: accepted
- Date: 2026-12-26

## Context
A cozinha e o bar precisam de uma fila com o que preparar, por praça, sem valor em dinheiro (S-11, F4-0325). A verdade do que foi pedido é da comanda, que muda depois do envio: desfazer, alterar, cancelar, transferir e juntar. Os eventos dela chegam pelo outbox ao menos uma vez, podem chegar fora de ordem e não levam as linhas; transferir move os itens para uma cópia da rodada, com outro id.

## Decision
- **Uma operação só, para qualquer evento.** `RodadaEnviada`, `RodadaDesfeita`, `ItemAlterado`, `ItemCancelado`, `ComandaCancelada`, `ComandaTransferida`, `ItensTransferidos` e `ComandaJuntada` apenas dizem QUAL comanda olhar. `FilaDePreparo.ReconciliarAsync` lê a comanda como está agora (`ILeituraParaPreparo`) e compara item a item, pelo id do item, com o que a cozinha tem (`ReconciliacaoDePreparo`, regra pura). Nada depende de qual evento veio, da ordem ou da repetição, então não há inbox.
- **Uma linha por item** (`itens_de_preparo`, chave = id do item da comanda) é a única fonte da etapa. O pedido (`pedidos_de_preparo`) é uma rodada em uma praça; o item guarda a praça com que nasceu, mudar o destino do produto não move o que já foi enviado.
- **A fila vale pelo instante do envio**: o item entra se a unidade usava a fila quando ele foi enviado. Ligar a fila não traz rodadas antigas; desligar não some com as que estavam nela; a unidade que nunca usou não grava nada.
- **Desfeito antes de começar sai sem rastro; qualquer outro cancelamento fica riscado** com `ciente = false` até a praça confirmar. "Não passa pela praça" nasce `entregue`, sem pedido. Unidade sem praça: o pedido aparece sem praça, nada se perde.
- **Versão da fila por unidade** (`filas_de_preparo`): cada mudança trava a linha da unidade e usa o próximo número. As mudanças ficam visíveis na ordem dos números, e o fluxo `GET /cozinha/fluxo` só precisa do último número que enviou, sem janela de folga.
- **Nome, mesa e garçom são lidos na hora de mostrar** (`IdentificarAsync`), porque renomear e trocar o garçom não publicam evento.
- **Sem FK** para `comandas`, `rodadas` e `itens_comanda`: o arquivamento mensal apaga essas linhas.

## Consequences
- As mudanças da fila de uma mesma unidade esperam umas pelas outras; cada uma é curta. O tempo real é medido no teste de carga (F4-0334).
- A chegada à tela depende do intervalo do despachante do outbox (`Flow4Tech:Outbox:IntervaloSegundos`) somado ao do fluxo (1 s). A medição do F4-0334 reprovou o padrão antigo de 2 s (p95 de 2,2 s) e o baixou para 1 s; subir esse valor quebra a meta de 2 s da cozinha.
- Uma troca só de nome ou de garçom não avisa o fluxo; aparece na próxima leitura da fila.
- As etapas `em-preparo`, `pronto` e `recusado` já existem no banco; quem as muda chega no F4-0326.

## Alternatives considered
- Um consumidor por evento aplicando só a sua diferença: depende da ordem, e a transferência antes da leitura perderia o item.
- Consultar as tabelas da comanda direto na tela: a etapa do preparo não é dado da comanda, e a cozinha passaria a ler tabela de outro módulo.
- Hora da mudança em vez de versão no fluxo: exige janela de folga e reenvio, como em `/comandas/fluxo`.

## Amendment (F4-0331, 2026-12-26): impressão do pedido
- **O papel nasce com o pedido**, na mesma transação da reconciliação (`ImpressaoDePreparo.AoNascerAsync`), só para item novo e só no modo `automatica`. Entrega repetida, transferência e mudança de item não imprimem de novo. No modo `manual` o papel nasce quando alguém pede.
- **O navegador é a impressora**: uma estação (`/gestao/cozinha/estacao`) fica aberta no aparelho ligado à impressora, recebe os trabalhos por SSE e imprime. A porta `IImpressoraDePreparo` é o ponto de troca: impressora de rede ou de nuvem é outro adaptador, com ADR próprio.
- **Estados**: `pendente`, `entregue`, `confirmado`, `falhou`. Um trabalho é entregue a uma estação só; a mesma estação pode retirá-lo de novo, outra recebe 409. Confirmar é idempotente e aceito mesmo depois do prazo.
- **Nada reimprime sozinho.** Só uma pessoa pede de novo; a `tentativa` sobe e o papel sai com "2ª VIA", porque o primeiro pode ter saído.
- **A estação anota o papel antes de imprimir e depois.** O que foi e não foi confirmado só confirma; o que a página fechou no meio não imprime nem confirma: vence o prazo e uma pessoa decide.
- **Papel não confirmado no prazo** (`cozinha.confirmacao-impressao-segundos`) vira alerta na tela da cozinha e uma Ação por impressora parada, não uma por pedido. Ela se resolve quando a impressora confirma ou é desligada.
- **Limite conhecido**: o navegador só diz que terminou de imprimir. Falta de papel, atolamento ou "cancelar" na janela de impressão contam como impresso. Fechar esse buraco pede outro adaptador.
