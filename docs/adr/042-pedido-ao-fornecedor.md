# 042. O pedido ao fornecedor é a compra agendada, com um estado a mais

- Status: accepted
- Date: 2026-12-28

## Context
A S-12 quer o caminho do que falta até o que chegou: ver o que pedir, escrever o pedido, enviar, saber se o fornecedor confirmou e receber (histórias 52, 55 e 57 a 59). Já existe a compra agendada, com recebimento parcial, NF-e, conta a pagar, calendário e estorno. O pedido em rascunho não pode aparecer como entrega esperada nem ser recebido, e as compras agendadas de antes não podem mudar.

## Decision
- **Um registro só.** O pedido é uma compra `agendada` com a coluna `pedido` (`rascunho`, `enviado`, `confirmado`; nulo: não é pedido). As compras de antes ficam nulas e se comportam como antes (migração 0950).
- **O rascunho tem `situacao = 'rascunho'`.** Toda leitura existente filtra `aguardando` ou `parcial`, então calendário, painel, recebimento e NF-e o ignoram sem mudar. O banco confere que `situacao` e `pedido` combinam.
- **`versao` é a do conteúdo**: só a edição a aumenta. Editar, enviar, confirmar e descartar dizem de que versão partiram; o recebimento também, quando a informa. Toda ação trava a compra primeiro: editar e receber ao mesmo tempo, uma vence e a outra recebe 409.
- **Editar um pedido enviado o devolve a rascunho** e mantém `enviado_em`: a tela avisa que o fornecedor ainda tem a versão antiga. Salvar o mesmo conteúdo não grava nada.
- **Só rascunho perde linhas**: `flow4tech_app` ganhou `DELETE` em `compra_itens`, limitado por gatilho a compra em rascunho.
- **Preço é opcional.** Sem valor, vale o do mesmo item no pedido atual, depois o último preço pago (primeiro o deste fornecedor). Item nunca comprado fica "sem preço", e o valor é exigido ao receber, para o custo médio não receber zero.
- **Descartar** serve ao rascunho nunca enviado. O que o fornecedor já viu se cancela com `compra:cancelar` e motivo.
- **Duas permissões**: `pedido-compra:criar` (escrever, editar, descartar) e `pedido-compra:enviar` (enviar, confirmar). Os modelos Gerente e Estoquista têm as duas; receber continua em `compra:receber`.
- **"A pedir" conta o rascunho como já pedido**, marcado à parte, para ninguém pedir duas vezes nem esquecer de enviar.

## Consequences
- "Enviar" registra que o pedido foi passado ao fornecedor; o sistema não manda nada sozinho. O PDF (F4-0369) sai por download ou pelo compartilhar do aparelho, e a tela **pergunta** se foi: compartilhar não prova que chegou.
- A observação ao fornecedor (`compras.observacao`, migração 0960) é conteúdo: mudá-la muda a versão. Preço só sai no PDF se o cadastro do fornecedor permitir **e** quem baixa tiver `compra:ver-precos`.
- Perfis que cada casa já criou não ganham as permissões novas sozinhos; o dono as distribui.
- Leitura nova de compras que use outro filtro de `situacao` precisa decidir o que faz com o rascunho.
- O número do rascunho sai da mesma sequência das compras: um rascunho descartado deixa o número usado.

## Alternatives considered
- Tabela própria de pedidos, que vira compra ao receber: duplicaria itens, recebimento parcial, NF-e e contas, e exigiria manter os dois em sincronia.
- Só a coluna `pedido`, com o rascunho em `aguardando`: cada leitura existente teria de aprender a excluí-lo, e uma esquecida mostraria entrega que ninguém pediu.
- Enviar mudando a versão: quem confirma logo depois de enviar receberia conflito sem o conteúdo ter mudado.
