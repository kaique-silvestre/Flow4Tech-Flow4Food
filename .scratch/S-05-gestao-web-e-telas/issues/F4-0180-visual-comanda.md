# F4-0180: Visual parity 2.2: comanda window, header, items, round and menu picker

**Status:** done
**Blocked by:** F4-0178

Package 2.2 of `.scratch/S-05-gestao-web-e-telas/visual-F4-0175/plano.md`: files, deliverables, e2e specs and acceptance captures are listed there.

## Entregue
- Computador: janela 1120x780 em duas colunas (conta e cardápio), cartão "Para enviar", setas e Enter (busca vazia envia). Tablet: painel de 420px sobre a lista. Celular: tela inteira, barra de rodada em três estados e folha `×N`.
- Correções: folha "Conta fechada" derrubada pela lista ao vivo, barra sem fundo e três rolagens. `conta/AbaConta` e `comanda/Cliente` ficam como encaixes para F4-0189 e F4-0190.
- Fora: `-1/+1` na linha lançada, faixa de observações rápidas e aviso ao fechar com rodada não enviada (ação ou dado que não existe).

## Pendência anterior ao pacote (pede ticket próprio)
- No tablet, abrir outra comanda pela lista mantém a rodada não enviada da anterior (`useRodada` e o ref de versão não zeram por `comandaId`); a rodada pode ir para a comanda errada.
