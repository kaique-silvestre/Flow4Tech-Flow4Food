# F4-0168: the applied promotion is visible on the comanda item

**What to build:** critério de aceite 9 da spec ("Promoção aplicada sozinha no horário e na unidade certos, com a promoção registrada no item"): o servidor já grava a promoção no item (F4-0151) e a tela não mostrava.
**Blocked by:** F4-0151
**Touches:** frontend/design-system/src/{components/ItemRow.tsx,styles.css}, frontend/app/src/features/comandas/**, frontend/app/e2e/promocao-na-comanda.spec.ts, docs/agents/salao.md
**Nature:** ui
**tdd-scope:** required
**Status:** done

## Critérios de aceite
- [x] A linha do item com promoção diz o nome dela e quanto tirou, em palavras, sem corte em 360 px.
- [x] Item sem promoção não mostra nada; quem só lê a comanda também vê.
- [x] O valor mostrado nunca passa do valor da linha; cortesia e brinde não anunciam desconto.
- [x] API sem mudança: `ItemDto` já traz `promocaoId`, `promocaoNome` e `promocaoCentavos` em `GET /comandas/{id}/itens`.

## Closeout
files: ItemRow.tsx, styles.css, comandas/{ComandaPage.tsx,dadosDaComanda.ts,rodada.ts}, docs/agents/salao.md
tests: ItemRow.test.tsx (+3), comandas/PromocaoNoItem.test.tsx (4), e2e/promocao-na-comanda.spec.ts (8: 1440, 820, 390, 360, claro e escuro, axe)
shots: .scratch/S-05-gestao-web-e-telas/shots/F4-0168/ (8 geradas, 3 versionadas)
deviations from DESIGN.md: none (token `success`, o mesmo de aberto/ok)
not covered: prévia do `DescontoSheet` num item com promoção parte do valor cheio da linha (o servidor desconta do que sobrou, ADR-018); pré-conta, recibo e folhas de receber/dividir não repetem a promoção por linha

## Fix 1 (design review)
linha-desalinhada → `.f4-row` com `align-items: baseline` (protótipo, `.items li`); quantidade e preço na primeira linha do nome, conferido no e2e. Único usuário do `ItemRow`: a comanda (itens lançados e em preparo)
ponto-separado-do-valor → espaço não separável entre "·" e o valor
