# F4-0179: Visual parity 2.1: comandas list, central and new comanda

**Status:** done
**Blocked by:** F4-0178

Package 2.1 of `.scratch/S-05-gestao-web-e-telas/visual-F4-0175/plano.md`: files, deliverables, e2e specs and acceptance captures are listed there.

## Entregue
- Tela única de comandas no tablet e no computador (cabeçalho, 4 indicadores, troca de visão, chips de situação, ordenação, cartões com fixar, tabela ordenável com menu, filtros do servidor em "Filtros", janela de nova comanda); `/gestao/comandas` redireciona para `/salao` com a busca; o estorno saiu do cartão e fica no menu do cartão e da linha.
- Celular: linhas, chips, estados, teclado e folha de nome do protótipo.
- Fora (sem dado, rota ou por ser comportamento novo): contagem e último item, cozinha, turno, reservas. Textos "Dar um nome" e "OK" mantidos.
- Aguardam decisão do dono (a API existe, mas é ação nova nesta tela): bloco "Cliente (opcional)" da janela de nova comanda; "Transferir" e "Mandar ao caixa" no menu do cartão e da linha.

## Correções da revisão do Lote 1
- Cartão com "Fechar conta" para quem pode fechar e receber: abre a comanda já com a folha de fechamento (pedido no estado do histórico, o endereço não muda).
- Tabela sem rolagem lateral de 500 a 1440: saem Abertura (abaixo de 960 de largura útil), Garçom (720) e Nº (560); nomes e situação quebram linha.
- No tablet com a comanda aberta, a janela de "Filtros" abre para a direita do botão.
