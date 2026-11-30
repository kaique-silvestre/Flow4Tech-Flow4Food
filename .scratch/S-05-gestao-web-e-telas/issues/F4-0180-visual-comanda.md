# F4-0180: Visual parity 2.2: comanda window, header, items, round and menu picker

**Status:** done
**Blocked by:** F4-0178

Package 2.2 of `.scratch/S-05-gestao-web-e-telas/visual-F4-0175/plano.md`: files, deliverables, e2e specs and acceptance captures are listed there.

## Entregue
- Computador: janela 1120x780 em duas colunas (conta e cardápio), cartão "Para enviar", setas e Enter (busca vazia envia). Tablet: painel de 420px sobre a lista. Celular: tela inteira, barra de rodada em três estados e folha `×N`.
- Correções: folha "Conta fechada" derrubada pela lista ao vivo, barra sem fundo e três rolagens. `conta/AbaConta` e `comanda/Cliente` ficam como encaixes para F4-0189 e F4-0190.
- Fora: `-1/+1` na linha lançada, faixa de observações rápidas e aviso ao fechar com rodada não enviada (ação ou dado que não existe).

## Correções da revisão do Lote 1
- O que se lança com a rodada em voo continua na rodada nova: o envio (ou a fila) tira só as quantidades que saíram.
- Cabeçalho do celular e do painel: abaixo de 430 a trilha vira só a seta, com 12px ou mais entre nome e valor.
- No tablet o "Desfazer" fica acima da barra do painel, sem cobrir "Repetir" nem "Fechar conta".
- A janela do computador mostra o aviso de conexão e a fila, que o shell mostra atrás dela.
- A tela da comanda recomeça a cada `comandaId`: no tablet, trocar de comanda descarta a rodada não enviada (como no celular e no computador ao fechar), em vez de levá-la para a outra conta.
