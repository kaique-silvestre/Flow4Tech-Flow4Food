# F4-0175: auditoria visual, área "comanda-detalhe"

Referência única: `.scratch/S-00-novo-sistema/prototipos/index.html` (abaixo `P:linha`). App: `frontend/app/src` (abaixo `A/`), design system: `frontend/design-system/src` (`DS/`), `C/` = `A/features/comandas/`.
Capturas: `<scratchpad>/capturas/{app,proto}` e `<scratchpad>/capturas/extra-comanda` (repetir rodada, desfazer, enviado, fechar com pendentes, tablet; o POST de rodada foi simulado no navegador, nada gravado). Script: `<scratchpad>/tools/extra-comanda.mjs`.
`<scratchpad>` = `/private/tmp/claude-501/-Users-kaique-projetos-pessoal-Flow4Tech-Flow4Food/336aeb35-c590-4879-b7a6-47766909852f/scratchpad`.

## 0. Resumo

O dono tem razão: a tela da comanda não é a do protótipo, nem no computador nem no celular. Não é ajuste de cor (os tokens de cor, raio e fonte batem); é estrutura, composição e componentes que faltam.

Tokens: só um `var()` sem definição, `--f4-surface-sunken` (`A/app.css:1149`, `.fechar-troco`, cai no fallback `--f4-surface`). Corrigir para `--f4-bg`.

Defeitos funcionais vistos junto (corrigir antes ou junto do visual):

1. Computador: a folha "Conta fechada" some em menos de 1 s e vira "Esta comanda não está mais aberta ou não é sua" (captura 113). Causa: `C/ComandaPage.tsx:747` só mostra o recibo com `!folhaFechar`, e o retorno de `:782` (`!comanda`, a lista ao vivo já tirou a comanda) desmonta a própria `FecharContaSheet`.
2. Celular: a barra de baixo não tem fundo (`A/app.css:881-890`; só `.dividido-painel .comanda-barra`, l. 1309, define). O aviso "Há ações desta comanda na fila" é impresso por cima das linhas de produto (captura 48) e o botão cobre o cardápio.
3. Painel e celular: `.conta-itens{max-height:36dvh}` (l. 626) mais painel rolável mais barra fixa deixam três rolagens; a 1440x900 sobra 1 produto visível no cardápio e a linha "Serviço" corta o 4º item (captura 20).
4. "Ver pré-conta" e "Fechar conta" ficam depois do cardápio inteiro (`C/ComandaPage.tsx:995-1009`); no celular é preciso rolar cerca de 1500 px para fechar a conta.

## 1. Diferenças que o DESIGN.md registra

| Tema | Protótipo hoje | docs/design/DESIGN.md |
|---|---|---|
| Comanda no computador | só o diálogo grande (`dialog#dlg`, P:1228; `#m=web&open=3` abre o diálogo). O CSS `.panel` 420/380 (P:1010, 1048) só aparece no catálogo (P:679) | l. 117 admite painel lateral OU diálogo; l. 65 deixa a questão aberta na web; "Owner questions" 2. O pedido do dono resolve: diálogo no computador |
| Cardápio na web | grade 2 colunas de cartões `.pk` | l. 66 descartou a grade, no recorte do celular. Na web vale a grade |
| Alvo de toque na web | botões de 26 a 34 px (-1/+1 30x26) | l. "touch" pede 44 px. Decisão do dono: seguir o protótipo só no computador (faixa >= 1000) ou manter 44 |
| Fechar conta no celular | Pix, Crédito, Débito, Dinheiro, VR, "Pedir pagamento", "Dividir igualmente" | l. 102 registra "só dinheiro no recorte base" (já superado: o app tem os métodos; falta o layout) |
| Quebra de colunas | diálogo empilha em <= 900 (P:1354) | faixas 500/1000/1280 (ADR-019); "Owner questions" 1. A 800 px o cabeçalho do próprio protótipo quebra mal (extra-comanda/proto-comanda-tablet.png): não copiar isso, empilhar título e ações |
| Confirmação antes de enviar | web envia direto; celular tem a folha | anti-referência: confirmação é opção (U4). Computador deve enviar direto |

## 2. Por tela

### 2.1 Comanda aberta, computador (20, 22, 27, 41)
Protótipo (P:7138 `dlgRender`): lista de comandas atrás com scrim; diálogo `min(1120px,100vw-96px)` x `min(780px,100vh-48px)`, raio 16, borda `--line-strong`, sombra `0 16px 48px rgb(15 23 42/.22)` (P:1228-1230). Cabeçalho fixo; corpo em grade `minmax(0,1fr) minmax(320px,400px)` (P:1238): esquerda itens (fundo card, padding 18px 24px), direita cardápio (fundo bg, borda esquerda, padding 16, gap 10).
App: `C/Dividido.tsx` + `.dividido` (lista + painel sticky 420 px com padding 16), uma coluna: breadcrumb, nome, total, selo, "Mais", itens, serviço, busca, abas, produtos, pré-conta, fechar, barra.
Severidade alta.

### 2.2 Comanda aberta, celular (20, 22, 27)
Protótipo (P:8512 `renderComanda`): tela cheia sem cabeçalho "Salão" nem tab bar. `header.chead` (voltar 48x48, trilha "Comandas > Mesa 12", selo + tempo, total clicável com "Fechar conta" embaixo); área de itens rolável (flex:1); zona de lançamento fixa com 54% da altura (busca, abas, "Última vez", sugestões, produtos com `×N` e `+`); `sendbar` no rodapé.
App: título "Salão" + subtítulo + "Sair" (cerca de 100 px), tab bar (56 px), página rolando inteira. A área útil cai para menos da metade.
Severidade alta.

### 2.3 Rodada não enviada e envio (22, 23, desfazer)
Web: cartão `.pend` no topo da coluna de itens, fundo `--brand`, texto `--brand-ink`, padding 14px 16px, raio 16, sombra brand 35%; linhas `34px 1fr auto auto` 16px/600 com -/+ circulares; botão branco 48 px 16px/700 "Enviar N itens · R$"; "Descartar"; dica "Com a busca vazia, Enter envia" (P:1249-1258, 1308-1319, 7123). Vazio: caixa tracejada 2px "Nada para enviar". Selo "N para enviar" no cabeçalho (`.dlg__pc`, P:1274). Depois de enviar: itens com fundo brand 8%, selo "novo", flash 1,6 s; toast pílula central a 16 px do rodapé.
App web: itens em preparo no fim da lista dos lançados, com "Não enviado" cinza; envio por barra inferior e folha lateral de confirmação; toast de 448 px sobre a lista de comandas.
Celular: protótipo põe a seção "Nova rodada · não enviada" antes de "Na comanda", quantidade em azul, steppers 44 px com ícones, sem número entre eles; toque no nome abre a barra de observações. App põe no fim, com stepper com número e link "Ajustar".
Folha "Enviar rodada" (P:8638): alça, trilha "Mesa 12 > Enviar rodada", h2 20/600, lead 15 muted com o nome da mesa, linhas 15px, "Voltar" estreito + "Enviar agora" ocupando o resto, sem linha de total. App (`C/Folhas.tsx:26`): sem alça nem trilha, com "Total da rodada", rodapé com borda e botões 50/50.
Toast celular (P:286-290, 8608): "Rodada 3 enviada · 3 produtos" + "Desfazer", min 52 px, raio 14, barra de 3 px. App: "Rodada enviada (8 s)", raio 16, trilho de 4 px, e cobre o botão do rodapé.
Severidade alta (web), média (celular).

### 2.4 Quantidade, opções, código (24, 25, 26)
Quantidade (P:8634, 298-300): grade 4 colunas 1..10, 12, 15, botões 56 px 20/600 fundo bg; um toque já adiciona; "Outra quantidade" + "Adicionar". App não tem o botão `×N` nem a grade; só "Ajustar" depois de lançar, abrindo `C/ItemSheet.tsx`.
Opções do produto e teclado "123": sem par no protótipo. Manter a função de opções, no estilo da folha do protótipo (chips raio 14, 44 px, selecionado preenchido em brand). O botão "123" não existe: remover no computador (a busca aceita código) e avaliar no celular (`inputMode` numérico é decisão do dono).
Severidade alta (falta `×N`).

### 2.5 Cancelar item e comanda (29, 42)
Web: caixa inline `.cancel` logo abaixo da lista (margin-top 10, padding 12, borda alert 55%, fundo alert-soft, raio 14): título "Cancelar 5× X", rótulo, `select`, "Confirmar cancelamento" (danger sm) e "Voltar" (P:1038-1040, 7090). Comanda: `.cwarn` no topo da coluna, borda 2px alert (P:1259, 1320, 6845).
App: folha lateral 420 px quase vazia com chips e botões no rodapé; cancelar comanda ainda passa por "Continuar".
Celular (P:8643): "Cancelar 4× Chope Pilsen?", lead, 5 opções empilhadas `.opt` 52 px com check (radiogroup), "Manter item" + "Cancelar item". App: título genérico "Cancelar item", chips soltos, "Voltar".
Severidade média.

### 2.6 Alterar item, desconto, dados (28, 30, 31, 32, 38, 39, 40)
- Alterar: web resolve com -1/+1 na própria linha; celular não tem folha para item enviado. App abre folha "Alterar item".
- Desconto da comanda: no protótipo é uma linha inline na aba Conta (`.cup__edit`: segmentado %/R$, campo 100x42, "Aplicar", "Cancelar", P:6785, 1173-1175). App: folha com teclado numérico gigante, chips de motivo e rodapé (`C/DescontoSheet.tsx`). O servidor exige motivo: manter um `select` de motivo na mesma linha.
- Desconto/cortesia/brinde por item: sem par; levar para a caixa inline no padrão `.cancel` (computador) e folha no padrão `.opt` (celular).
- "Mais ações": no protótipo não há menu; o cabeçalho tem Pré-conta, Cancelar comanda, Fechar conta, mais "+ Cliente", "Histórico" e o lápis. Extras do app (transferir, separar, juntar, estornar, pessoas, garçom) vão num botão `⋯` com `.menu` flutuante (min 180, padding 4, raio 14, itens 7px 10px; P:1004-1007). Hoje é uma folha lateral de altura inteira com linhas de 52 px.
- Renomear: inline no título (`.ren-in` 36 px 18/600 + "Salvar"/"Cancelar", P:2005-2008, 7184). App: folha lateral.
Severidade média.

### 2.7 Transferir, separar, juntar (33, 34, 35)
Sem par no protótipo (o menu da tabela responde "ação não simulada"). Manter a função (`C/MovimentoSheets.tsx`), trocando o contêiner: no computador, janela central (padrão `dialog#amod`, 440 a 600 px, P:1678-1683) no lugar da gaveta; linhas e caixas de seleção no estilo `.check` (20 px, raio 6). Severidade baixa.

### 2.8 Pré-conta (44)
Protótipo (P:6850, 1215-1225): cupom branco 340 px centrado sobre o diálogo escurecido, monoespaçada 13/1.55, raio 6, padding 20x22, cabeçalho organização e unidade, "PRÉ-CONTA · mesa", data e garçom, `hr` tracejado, TOTAL em negrito, "Documento sem valor fiscal.", "Imprimir" + "Fechar".
App (`C/PreContaSheet.tsx` + `CorpoDoComprovante`): folha lateral em Geist, sem cabeçalho do estabelecimento, botões "Voltar", "Compartilhar", "Pedir a conta", sem "Imprimir".
"Pedir a conta" equivale a "Mandar ao caixa" (rodapé da Conta). Celular: sem par; usar o mesmo cupom dentro de folha. Severidade média.

### 2.9 Fechar conta, computador (36, 37, 45, 46, 47)
Protótipo: o MESMO diálogo troca para a aba Conta (cabeçalho ganha "← Itens"). Grade `1.05fr / minmax(380px,.95fr)` (P:1155), três regiões:
- Esquerda `billLeftHtml` (P:6785): "A CONTA" 12/700 maiúscula; linhas cupom com pontilhado (min 36, 15px, qtd 30px) P:1160-1167; resumo com borda 2px `--ink`; "Desconto + adicionar"; checkbox "Serviço 10%"; Total 22/700 com valor 26; "Já recebido" com círculo verde 20 px e link "estornar" (motivo inline) P:1178-1182.
- Direita `billRightHtml` (P:6802): faixa "Falta receber" (card, borda, 14px muted, valor 30/600; quitada: verde 10%) P:1183, 1338-1341; passo 1 "Quem paga" (Tudo/Dividir, 48 px; modos em chips; stepper "Quantas pessoas?"; "Receber outro valor"); passo 2 "Como paga" grade 4 colunas de azulejos 60 px com ícone (P:1204-1209, 1342-1349), "Mais" tracejado, campos extras; passo 3 fixo no rodapé da coluna, botão 100% 50 px "Receber R$ X em Pix".
- Rodapé `.dlg__foot` (P:6841, 1156-1158, 1352): "Imprimir pré-conta", "Mandar ao caixa", "Falta R$ X para fechar", "Fechar comanda" (desabilitado cinza até zerar).
App (`C/FecharConta.tsx:517-826`): gaveta 420 px com `dl`, "Remover serviço", chips de métodos de seleção múltipla, linhas de valor, teclado numérico de 12 teclas, "Receber". Divisão em outra gaveta (`C/DividirSheet.tsx`), estorno em outra (`C/EstornoSheet.tsx`). Não há a conta com os itens.
Comportamento: o app fecha a comanda sozinho quando o saldo zera (`C/FecharConta.tsx:338-350`); o protótipo mostra "Conta quitada" e exige "Fechar comanda". Só front: o endpoint `POST /comandas/{id}/fechar` já é separado.
Severidade alta (a maior diferença da área).

### 2.10 Fechar conta, celular (45, 46)
Protótipo (P:8647, 2215-2218, 2257-2265): folha "Fechar conta · Mesa 12", lead com o tempo; linhas "Consumo", "Serviço 10% · R$" com chip "Incluído/Retirado"; "Total" 24/600; "Dividir igualmente" chips Não,2..6 (44 px, selecionado brand); "Parte 1 de 3 · restará R$" + campo 48 px; "Receber R$ X com": grade 2 colunas, 56 px, primeiro em brand, um toque recebe: Pix, Crédito, Débito, Dinheiro, Vale-refeição, Pedir pagamento.
App: chips de método, linhas, teclado, resumo e "Voltar"/"Receber". Com dinheiro, o teclado fica cortado (46).
Manter troco e gorjeta como complementos (campo que aparece ao escolher Dinheiro). Severidade alta.

### 2.11 Pós-fechamento e recibo (49, 110, 113)
Protótipo (P:6894): fecha o diálogo, toast "Balcão 3 paga e fechada: R$ 126,50", volta à lista; comprovante pelo botão "Imprimir comprovante" no cabeçalho da comanda paga (mesmo cupom de 2.8); celular: toast e volta.
App: folha "Conta fechada / Sem troco / Ver recibo / Concluir" (com o defeito 1); recibo como página no painel (`C/ComprovanteView.tsx:141`), título "Recibo · 3", botão "Voltar às comandas" quebrado em duas linhas (`.comp-botoes .f4-btn{flex:1 1 8rem}`, `C/comprovante.css:89-93`).
Manter o troco grande (valor operacional, sem par) dentro da faixa "Conta quitada". Severidade média.

### 2.12 Sem conexão e fila (48)
Protótipo (P:8502, 277-283; folha P:8682): faixa botão âmbar (borda `--wait`, texto `--wait-ink`, ícone, "Sem conexão" 600 + linha pequena, "Ver"), itens com marca "Na fila"; folha "Ações na fila" com "Fechar" + "Tentar reenviar agora".
App (`A/features/fila/BarraDeFila.tsx`): aviso azul `info` + botão secundário "1 ação pendente" que expande lista; itens sem marca; defeito 2. DESIGN.md (12 e 13) concorda com o protótipo. Severidade média.

## 3. Por componente

Legenda de casa: DS = design system; AF = feature do app; AS = casca do app. "Só front" salvo indicação.

### 3.1 Contêiner da comanda (AS/AF, falta, alta)
- App: `C/Dividido.tsx`, `A/app.css:1279-1317`, `A/router.tsx:73`.
- Fazer: `ComandaDialog` (computador, faixa >= 1000) com as medidas de 2.1, scrim `--f4-scrim`, `grid-template-rows: auto 1fr auto`, duas colunas com rolagem própria; a rota `/salao/comanda/$id` continua, a lista fica atrás; Esc fecha e devolve o foco. Celular: rota em tela cheia, `Shell.tsx:187-218` sem topbar nem tabbar nessa rota, `height:100dvh; display:flex; flex-direction:column`. Tablet: decidir (pergunta 2 do DESIGN.md); sugestão: o mesmo diálogo empilhando em <= 999. Apagar `.comanda{min-height:calc(...)}` e `.conta-itens{max-height:36dvh}`.

### 3.2 Cabeçalho (AF, divergente, alta)
- Web (P:7150-7156, 1231-1237, 1322-1330, 1917, 7096): padding 20/24/16, borda inferior; selo `#8` (`.cnum` pílula 12/600); h2 26/600 -.02em; lápis 28 px; linha 13px muted gap 6/12: selo com ponto (borda, fundo bg), "Aberta às 20:57 · 1h04", "Garçom X", "+ Cliente", "Histórico" (`.cx-add` 24 px pílula 12.5/500 brand), "N para enviar"; à direita botões sm (30 px, 13/500) Pré-conta, Cancelar comanda, "Fechar conta →" (primário); bloco "Consumo" 12/500 + valor 28/600; "Fechar [Esc]".
- Celular (P:8528, 2174-2181, 2139-2143): padding 8/8/10; voltar 48x48; trilha 15/500 muted + nome 20/600; selo texto verde 13/600 sem pílula + "1h 14min aberta" 13; total 22/600 com "Fechar conta" 12 muted, tudo um botão.
- App: `C/ComandaPage.tsx:833-856`, `.comanda-topo/.comanda-total` (20/700), link sublinhado "Comandas › #1", total COM serviço (R$ 203,50 contra 185,00 na lista), sem garçom, cliente, histórico e ações.
- Fazer: novo `ComandaHeader` com duas variantes; mostrar `consumoCentavos` com rótulo "Consumo"; garçom = `ComandaDto.garcomNome`; hora = `abertaEm`.

### 3.3 Linha de item lançado (DS `ItemRow` + AF, divergente, alta)
- Web (P:7084, 1023-1030, 1144-1147, 1286-1296): grade `28px 1fr auto`, padding 12 0, borda `--line-strong`; qtd 16/600 ink; nome 16/600 + "cód. 11" 12 muted; preço 17/700; 2ª linha 13 muted "R$ 9,50 un. · Marcos às 21:01" e à direita -1, +1 (pílulas 30x26) e "Cancelar item" sublinhado 12 muted (hover alert).
- Título da lista (`.lbl--big`, P:1287-1288): "Na comanda · 9 itens" 14/600 + total 18, borda inferior 2px ink.
- Celular (P:8534, 2182-2192): seção 13/600 muted "Na comanda · 8 itens"; `34px 1fr auto auto`, min 52; qtd 18/600 centrada; nome 15 + detalhe 12; "Cancelar" 13/600 muted na própria linha; preço 15; cancelado riscado.
- App: `DS/components/ItemRow.tsx`, `DS/styles.css:603-682`: 17px sem negrito, três links azuis "Desconto / Alterar / Cancelar" numa linha extra (linha de cerca de 92 px contra 52), sem título, linha solta "Serviço".
- Fazer: variantes `densidade="web"|"toque"` com slots `codigo`, `meta`, `acoes`; celular só "Cancelar" visível (desconto e alterar num toque no nome); remover `.conta-taxa` da aba de lançamento; código vem de `produtos` por `produtoId` (só front).
- Dados: autor e horário do lançamento não vêm em `ItemDto` (backend).

### 3.4 Cartão "Para enviar" e "Nada para enviar" (AF, falta, alta)
Ver 2.3. Criar `RodadaPendente` (computador) sobre o estado `emPreparo`; Enter com busca vazia envia, sem folha; "Descartar" limpa. Celular: seção no topo, stepper ícone menos/mais (`.stepper`, P:228-231).

### 3.5 Barra de baixo do celular (DS `RoundBar` + AF, divergente, alta)
- Protótipo (P:8568, 2204-2209): padding 8/12/10, fundo bg, borda 1px; com pendência: "5 itens não enviados" 15/600 + "R$ · cozinha e bar só recebem ao enviar" + "Enviar" (min 132x52); sem pendência: "Repetir rodada" (primário, ícone desfazer, flex) + "Fechar conta" (secundário); sem rodada: "Tudo enviado" + "Fechar conta".
- App: `DS/components/RoundBar.tsx`, `DS/styles.css:975-1000`, `C/ComandaPage.tsx:995-1030`: só um botão "Repetir última rodada", raio no topo, pendência sem os outros estados.
- Repetir: o protótipo põe os itens na nova rodada (sem folha); o app abre `RepetirRodadaSheet`. Alinhar: acrescentar a `emPreparo`.

### 3.6 Busca de produto (DS `SearchField`, divergente, média)
- Web (P:7134, 1243-1245, 1300-1301): 44 px, borda 2px ink (foco brand), raio 21, ícone lupa, placeholder "Produto ou código, ex.: 3 chope", autofoco; linha de ajuda 12/500 ("Enter adiciona 1× X. Setas escolhem outro.").
- Celular (P:2195-2196): 48 px, fundo bg, ícone, "Buscar produto (ex.: chope)".
- App: `C/Picker.tsx:179-205` usa input cru sem ícone mais botão "123". Usar `SearchField` com ícone; acrescentar ajuda, setas, destaque do resultado, aceitar "3x chope" (`C/atalhos.ts:59` só aceita espaço), Enter por nome adiciona o destacado.

### 3.7 Categorias (DS `Tabs`/`Chip`, divergente, média)
- Web: chips que quebram linha, gap 6, 30 px, 14/500 muted; selecionado card + borda strong (P:1246, 196-197, 156).
- Celular: abas com sublinhado 3px brand, 15/600, min 46, borda inferior, primeira "Frequentes" (P:207-210).
- App: pílulas com fundo suave, rolagem, "Favoritos" (`DS/styles.css:379-424`). Criar variante `underline` e `chips-wrap`; rótulo "Frequentes" no celular, "Favoritos" na web.

### 3.8 Produto: cartão web (AF, falta, alta) e linha celular (AF, divergente, alta)
- Web `.pk` (P:7166, 1247-1248, 1261-1265, 1302-1307): grade 2 colunas gap 8; min 78, padding 12/14, borda 2px strong, raio 14, fundo card; nome 15/600; rodapé "cód. 12" e preço 13 (700); clique adiciona; destaque brand 14% + anel 2px.
- Celular `.pr-row` (P:8555, 2198-2202, 232-235): `1fr auto auto auto`, min 60; nome 500 + "cód. 21 · 300 ml · R$ 13,00" 13 muted; contador "1×" 18/600 brand; `×N` 48x48 borda line; `+` 56x48 borda ink, ícone.
- App `LinhaDoProduto` (`C/Picker.tsx:34-82`, `A/app.css:765-866`): preço em coluna, "×2" pequeno, "+" 44x44 azul, "⋯"; subtítulos "Seus favoritos"/"Mais vendidos" não existem no protótipo.
- Descrição/volume: backend.

### 3.9 "Última vez desta mesa" (AF, divergente, baixa)
P:2249-2253: margin 8/0/2, padding 8 8 8 14, fundo bg, raio 16; título 14/600, itens em UMA linha com reticências; "Adicionar tudo" sm. App (`C/UltimaVezCard.tsx`, `A/app.css:697-735`): três linhas, "#n · fechada há", fundo card; título "nesta mesa". Cortar a linha do meio, `white-space:nowrap`. Linha "Sugestões para <faixa> · Mudar horário" (`.favh`): a faixa precisa de dado; "Mudar horário" é simulação, não implementar.

### 3.10 Folha de quantidade `×N` (AF, falta, alta)
Ver 2.4. `QuantidadeSheet` novo, chamando o `adicionar(produto, n)` existente.

### 3.11 Barra de observações rápidas (AF, falta, média)
P:8582, 2240-2248: após adicionar, faixa "Obs. <produto>" com chips (sem gelo, com gelo, ...), "Outra…", "Pronto", some em 9 s. Grava em `observacao` (só front); a lista de sugestões por categoria não existe no servidor (lista fixa no front ou endpoint).

### 3.12 Histórico (AF, divergente, média)
P:7197, 2020-2024: seção inline abaixo dos itens, borda superior, h3 13 muted, trilho 2px com bolinhas 8 px brand, "Lançou 3× X" 13.5/500 + "Carlos · 21:55" 12; mais recente primeiro; botão "Histórico" alterna. App: `HistoricoSheet` (`C/EdicaoSheets.tsx:299`), gaveta com colunas hora/título. `EventoDoHistoricoDto` basta (só front).

### 3.13 Cliente da comanda (AF, falta, média)
P:7190, 7204, 2009-2019: "+ Cliente" no cabeçalho, chip com nome e "×", caixa inline com busca, lista, "+ Cadastrar novo cliente". App não mostra nada (captura 43). Backend já tem `PUT /comandas/{id}/cliente` (null desvincula), `GET /clientes?busca=`, `POST /clientes`, `ComandaDto.clienteId`. Só um cliente por comanda (vários = backend). Marca "fiado" na lista: cruzar com `GET /clientes/fiado`.

### 3.14 Cancelamento inline e opções (AF, divergente, média)
Ver 2.5. Componentes: `CaixaDeCancelamento` (web) e `OptionList` radiogroup `.opt` 52 px (DS, falta; P:301-302). Arquivos: `C/Folhas.tsx:78`, `C/EdicaoSheets.tsx:359`.

### 3.15 Aba Conta web: `ContaCupom`, `FaixaFaltaReceber`, `PassoQuemPaga`, `MetodoAzulejo`, `RodapeDoDialogo` (AF e DS, falta, alta)
Ver 2.9. Reaproveitar a lógica de `C/recebimento.ts`, `divisao.ts`, `desconto.ts`, `estorno.ts`. Divisão: "Igualmente, Por item, Por %, Valores diferentes" mapeiam em `iguais/item/percentual/valores`; "Por assento" do app não existe no protótipo (manter só quando houver assento). Itens pagos ("pago · nome", opacidade .55) saem de `GET divisao` + `divisaoParte` dos pagamentos (só front, sem nome da pessoa).

### 3.16 Folha de fechamento no celular (AF, divergente, alta)
Ver 2.10. Precisa de DS: chip quadrado de seleção única, `SumRow`, grade de botões de pagamento.

### 3.17 Pré-conta/comprovante como cupom (AF, divergente, média)
Ver 2.8. `CorpoDoComprovante` ganha variante cupom (classe própria; fundo branco fixo nos dois temas), cabeçalho com nome da organização e unidade da sessão, `window.print()` com CSS de impressão.

### 3.18 BottomSheet (DS, divergente, alta, transversal)
- Protótipo celular (P:293-297, 2144-2147, 2221): alça 36x4, padding 6/16/16, max 88%, trilha 13/500, h2 20/600, lead 15 muted, rodapé sem borda, secundário na largura do texto e primário em bloco.
- App (`DS/components/BottomSheet.tsx`, `DS/styles.css:434-540`): sem alça nem trilha, descrição 14, rodapé com borda e filhos `flex:1`; a partir de 500 px vira gaveta lateral, que o protótipo não usa na comanda.
- Fazer: props `trilha`, alça, rodapé `flex` só no primário; nas telas desta área, no computador usar inline ou janela central (`janela`/`dialogo` já existem), nunca a gaveta.

### 3.19 Botão e chip (DS, divergente, média, transversal)
- Web (P:153-159, 179-199, 857): corpo 14px/1.45; botão 34 px 14/500 raio 14 borda strong; sm 30 px 13/500; chip 30 px raio 14 transparente muted, selecionado card.
- Celular (P:161-168, 2116-2118): botão 52 (min 48) 17/600 borda `--line`; sm 44; chip 44 px 15, selecionado preenchido brand.
- App (`DS/styles.css:138-260`): botão 44/52 17/600 em toda faixa; chip pílula com fundo suave e borda accent.
- Fazer: tokens de densidade por `data-faixa` (`--f4-btn-h`, `--f4-btn-fs`, `--f4-chip-*`) iguais aos `--fl-*`.

### 3.20 Selo de estado (DS `StatusBadge`, divergente, baixa)
Web: ponto 8 px + palavra, pílula com borda e fundo bg (P:1325). Celular: sem pílula, texto verde (P:166, 255-264). App: pílula verde suave 28 px "Aberta há ..." (`DS/styles.css:708-770`). Separar estado e tempo.

### 3.21 Toast e desfazer (DS, divergente, média)
Celular: ver 2.3. Web: pílula central `bottom:16px`, padding 9x14, 500, ink/bg (P:1041, 1357, 6634), usada em envio, pagamento e fechamento; o app não tem toast simples (usa `Notice` no topo). Criar `Toast` no DS; `UndoToast` (`DS/styles.css:1003-1070`) acima da barra, sem cobrir botões.

### 3.22 Faixa de conexão e fila (DS `Notice` + AF, divergente, média)
Ver 2.12. Variante `banner--queue` âmbar clicável, marca "Na fila" por item.

### 3.23 Menu de ações (DS, falta, média)
`Menu` flutuante (2.6) no lugar de `MenuDaComandaSheet` (`C/EdicaoSheets.tsx:53`, `A/app.css:1025-1050`).

### 3.24 Teclado: atalhos (AF, divergente, média)
Protótipo: autofoco na busca, setas, Enter adiciona ou envia, Esc fecha por camadas, aviso `.cwarn` "N itens ainda não foram enviados: Enviar e fechar / Descartar e fechar / Voltar" ao fechar com pendências (P:7130; extra-comanda/proto-fechar-pendente-desktop.png). App: `C/atalhos.ts` não tem Enter-envia nem setas, e não há o aviso de fechar com pendência.

### 3.25 Sem diferença relevante
Cores claro e escuro, família Geist, raios 12/14/16/20, formato BRL.

## 4. Visual puro x depende de dados ou endpoint

Só front (dados já existem): tudo das seções 3.1 a 3.9, 3.10, 3.12 a 3.24, código do produto na linha, garçom e hora de abertura, vínculo de um cliente, "Mandar ao caixa" (`pedir-conta`), fechar separado do receber, estorno inline, fiado e voucher (`clienteId`, `voucherId` em `LinhaDeRecebimentoRequest`).

Falta no backend (conferido em `backend/src/Api/openapi.json`):
1. `ItemDto` sem quem lançou e quando ("Marcos às 21:01", "Zé às 22:20").
2. `ProdutoDto` sem descrição/volume ("300 ml", "média").
3. Motivos de cancelamento: só 4 códigos (`C/rodada.ts:185`); protótipo tem "Demora na cozinha" (e "Produto em falta", que é só rótulo).
4. Devolver a taxa de serviço depois de retirada (só existe `taxa-servico/remover`); o checkbox/chip do protótipo vai e volta.
5. Alterar ou remover desconto aplicado ("alterar", "Remover").
6. Limite de desconto do operador ("Seu limite: até 50%"): hoje oculto de propósito; decisão do dono.
7. Mais de um cliente por comanda.
8. Pagamento sem parcelas do crédito e sem nome de quem pagou.
9. Faixa de horário das sugestões ("Sugestões para madrugada"): `frequentes` não informa.
10. Observações rápidas por produto/categoria (pode começar como lista fixa no front).

## 5. Ordem sugerida para os subagentes

1. DS: densidade por faixa, Button, Chip, Tabs, SearchField, BottomSheet, Toast, Menu, OptionList (3.6, 3.7, 3.14, 3.18 a 3.23). Bloqueia o resto.
2. Contêiner, casca do celular e cabeçalho (3.1, 3.2), já corrigindo os defeitos 2, 3 e 4.
3. Itens, rodada pendente, barra, toast (3.3 a 3.5).
4. Cardápio: cartões, linhas, `×N`, observações, última vez, atalhos (3.6 a 3.11, 3.24).
5. Conta web e folha de fechamento, desconto, divisão, estorno, recibo (3.15 a 3.17), com o defeito 1.
6. Cancelar, histórico, cliente, renomear, menu, movimentos, fila (3.12 a 3.14, 3.22, 3.23).
7. Backend (seção 4) em tickets próprios.

Atenção: 2 a 6 mexem em `C/ComandaPage.tsx` (1296 linhas); dividir o arquivo no passo 2 antes de paralelizar. Rótulos e papéis mudam: atualizar testes unitários, e2e, axe e `<scratchpad>/tools/screens.mjs`.
