# F4-0167: shortcut to the estorno window from the central and the caixa

**What to build:** a janela de estorno da F4-0146 (`EstornoSheet`) hoje só abre pelo menu "Mais" da comanda. Spec, UI Contract: "Estorno, janela na central e no caixa". Só tela, sobre a API existente.
**Blocked by:** F4-0146
**Touches:** frontend/app/src/features/{comandas,central,caixa}/**, frontend/app/e2e/atalho-estorno.spec.ts, docs/agents/salao.md
**Nature:** ui
**tdd-scope:** required
**Status:** done

## Critérios de aceite
- [x] Central: "Estornar" em cada cartão e linha abre a janela daquela comanda, que diz qual é; ausente sem `pagamento:ver`.
- [x] Caixa aberto: "Estornar pagamento" abre a escolha da comanda (busca por número ou nome) e depois a janela; ausente sem `pagamento:ver` e `comanda:ver`.
- [x] Estorno feito é avisado na tela e o turno é relido; recusa por limite não diz o limite.
- [x] Estados: carregando, vazio, sem resultado, erro com "Tentar novamente", sem conexão.
- [x] No computador as duas abrem como janela central.

## Closeout
files: comandas/{EstornoAtalho.tsx,EstornoSheet.tsx,estorno.ts,ComandaPage.tsx}, central/{CentralPage.tsx,central.css}, caixa/CaixaPage.tsx, docs/agents/salao.md
tests: comandas/EstornoAtalho.test.tsx (11), e2e/atalho-estorno.spec.ts (24: 1440, 820, 390, 360, claro e escuro, axe)
shots: .scratch/S-05-gestao-web-e-telas/shots/F4-0167/ (120 geradas, recorte versionado)
deviations from DESIGN.md: none
not covered: comanda fechada não pode ser estornada pela tela (nenhuma rota lista comandas fechadas nem os pagamentos do turno); caixa fechado não oferece o atalho; `pagamento:estornar` tem limite e não aparece em `/sessao/permissoes`, então quem vê pagamentos vê o botão e o servidor decide

## Fix 1 (design review)
cartao-botao-ambiguo → com estorno, o `li` é o cartão (borda única) e a ação fica dentro, separada por um divisor
estados-sem-captura → capturas do seletor carregando, vazio, erro com "Tentar novamente" e sem conexão, e do botão no cartão em 360
caixa-botao-meia-largura → "Estornar pagamento" ocupa as duas colunas, em uma linha
botao-cartao-pesado → ação discreta como o `.lnk` do protótipo (`f4-row-action` sublinhada), no cartão e na tabela
foco-sem-anel → capturas de foco feitas pelo teclado (Tab), com o anel conferido no teste
