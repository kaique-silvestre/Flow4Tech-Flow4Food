# F4-0175: auditoria visual, área Caixa, Mesas e Reservas

Referência única: `.scratch/S-00-novo-sistema/prototipos/index.html` (abaixo `proto l. N`). App: build de `dev-v2`.
Telas: `/salao/caixa`, `/salao/mesas`, `/gestao/reservas`.

Evidência: pares do `manifest.json` (ids 50-53, 60-68, 101-104, 111, 112) e capturas extras do protótipo (Turnos, Dia, Sangria, Mesas a 1100 px e no celular, Calendário, filtro Reservas) em
`/private/tmp/claude-501/-Users-kaique-projetos-pessoal-Flow4Tech-Flow4Food/336aeb35-c590-4879-b7a6-47766909852f/scratchpad/capturas/cmr-extra/` (script `scratchpad/tools/cmr-extra.mjs`).

Tokens: todos os `var(--f4-*)` usados em `caixa.css`, `mesas.css`, `reservas.css`, `agenda.css`, `central.css` e `importacao.css` existem. O único indefinido nos 16 CSS do front é `--f4-surface-sunken` (`app.css` l. 1149, com fallback; é do fechamento da comanda, fora desta área).

Legenda: **V** só visual; **F** precisa montar dado no front com rotas que já existem; **B** precisa de dado ou rota que o backend não tem.

## 0. Resumo

- Caixa e Mesas não são "a mesma tela com outro estilo": a estrutura é outra. O protótipo é um painel de computador (cabeçalho de página, abas, 4 indicadores, grade de 2 colunas, tabelas, mapa em cartões com painel lateral). O app é a coluna de celular esticada a 1128 px (botões de 1128 x 52 px, listas de largura total, folhas laterais).
- Reservas não tem tela no protótipo. Hoje usa coluna de 720 px com classes da Agenda; deve passar a usar as peças do protótipo (e há decisão do dono, item 5).
- A causa comum é o design-system: só tem a densidade do celular. O protótipo tem dois "sabores" de componente (proto l. 150-168: web `--fl-btn-h:34px; --fl-btn-fs:14px; --fl-sm-h:30px; --fl-chip-h:30px; --fl-field-h:34px; --fl-tab-h:46px`; celular `52/17/44/44/48`).

## 1. Transversal (fazer antes das telas)

Dependem disto as três telas (e quase certamente as outras áreas). Quem implementa o shell (barra superior com busca, data, sino, trilha "Gestão › Caixa", menu agrupado) é outra área; o conteúdo abaixo assume que ele entrega a área de conteúdo.

| Peça | Protótipo | App hoje | Onde criar ou alterar |
| --- | --- | --- | --- |
| Área de conteúdo | `.content` l. 929: padding 24/28/40, flex coluna, gap 20; 20 px a 1180 ou menos (l. 1051). Texto base web 14 px | `.app-content` padding 24, sem gap; base 16 px | `app/src/app.css` |
| `PageHeader` | `.head` l. 930-933: h1 28/600, line-height 1.15, tracking -.025em; p muted margin-top 4; `.actions` à direita, alinhadas ao rodapé, gap 8 | `h2.app-empty-title` 20/600, ações empilhadas no corpo; além disso a topbar repete "Salão" 24 px | novo em `design-system` |
| Botão, densidade web | `.btn` l. 179-191 + l. 153-155: 34 px, 0 14, 14/500, raio 14, borda `--line-strong`; `.btn--sm` 30 px, 0 10, 13/500; `--ghost` sem borda, muted | `.f4-btn` 44 px, primário 52 px, 17/600; sem tamanho `sm` nem `ghost` | `design-system/src/styles.css`, `Button.tsx` (aplicar por `data-faixa`; celular fica como está) |
| Abas sublinhadas | `.tabs`/`.tab` l. 207-210 + `.acc-tabs` l. 1654-1655: 42 px, 14/600, sublinhado 3 px `--brand`, linha de 1 px, padding 0 16 | `.f4-tab` pílula com fundo `surface-2`, 14 px | variante em `Tabs` (DESIGN.md diverge, ver 6) |
| `StatCard` e `StatGrid` | `.sum` l. 938 (4 col, gap 12; 2 col a 1180, l. 1052), `.stat` l. 939-943: padding 16/18/14, raio 16, borda; rótulo 13 muted; valor 32/600 -.025em tabular, mt 6 (28 a 1180); nota 12 muted mt 4 | não existe | novo |
| `DataTable` | l. 986-1000 e 1561-1570: `th` 38-40 px, 13/500 muted, fundo `color-mix(bg 50%, card)`, sticky; `td` 44 px (60 nas listas `cd-t`), padding 0 14, 1ª coluna 22; divisória 1 px; hover `--hover`; `.r` à direita; chevron 22 px `faint`; dentro de `.card` raio 16 | só `.central-tabela` (padding 12, sem cartão nem cabeçalho tingido) | novo |
| `Banner` | l. 277-283 e 935-936: padding 10/14, raio 14, título 600 + `small` muted, botão `sm` à direita; **warning = borda `--wait`, fundo card, texto `--wait-ink`**; error borda alert + `alert-soft`; info borda brand + `brand-soft` | `Notice` warning com fundo `warning-soft`, raio 16, margin-bottom 16 | ajustar `Notice` |
| `Modal` central | `dialog#amod` l. 1678-1688, `accModal` l. 2955: 440 px (`wide` 600), centrado na vertical, raio 16, borda `line-strong`, sombra `0 16px 48px rgb(15 23 42/.28)`; cabeçalho 20/22/6, h2 19/600; corpo 10/22/4; rodapé 14/22/20 **alinhado à direita**, "Cancelar" + primário de largura natural | `BottomSheet`: painel lateral de 420 px de altura total, botões `flex:1`; `dialogo` = 540 px a 13vh; `janela` = 540 px | variante `modal`/`largo` no `BottomSheet` (celular continua folha) |
| Campo web | l. 213 e 221: 34 px, padding 0 10, borda `--line`; rótulo 12/500 muted, mb 6; `.acc-g2` l. 1694 (2 col, gap 12) | `.f4-input` 48 px, rótulo 14/500; sem componente `Select` (`select.f4-input` solto) | `styles.css` + novo `SelectField` |
| Selo "ponto + palavra" | `.badge` l. 255-263: sem pílula, marcador 8 px, 13/500 (web), gap 7; celular 600 e "open" em verde | pílula 28 px com fundo soft | variante em `StatusBadge`/`ToneBadge` (DESIGN.md diverge) |
| Chip web | l. 196-199: 30 px, raio 14, transparente muted; ligado = fundo card, texto ink, borda `line-strong`; contagem 13 muted. Celular: 44 px, ligado = `--brand` sólido (l. 165) | `.f4-chip` pílula 44 px, ligado `surface-2` + borda accent | variante no `Chip` (DESIGN.md diverge) |
| `SegmentedControl` | `.seg` l. 202-204 | não existe | novo (Dia operacional) |
| `EmptyState` | `.empty` l. 272-273 e 1044-1045: tracejado, raio 16, padding 56/24, h3 20/600 | parágrafo muted solto | novo |
| `KeyValue` / lista | `.kv` l. 311-313; `.cd-ul` l. 1956-1960 (linha 9 px, divisória, sem a última) | `.caixa-valores` próprio | novo |
| Tokens novos | `--sd-*` l. 1792-1793 (success #14b8a6/#2dd4bf, warning #f59e0b, active #0ea5e9/#38bdf8, queued #d1d5db/#9ca3af); fundo "muted" `color-mix(bg 50%, card)` | não existem | `--f4-dot-*`, `--f4-surface-muted`, `--f4-text-title: 1.75rem`, `--f4-text-stat: 2rem` (atualizar `tokens.ts` e `tokens.test.ts`) |

## 2. Caixa (`/salao/caixa`)

Arquivos: `frontend/app/src/features/caixa/{CaixaPage,Movimentos,Pendentes,FecharCaixaSheet,Conferencia,MovimentoSheet}.tsx`, `caixa.css`, regras `.caixa-*` em `app/src/app.css` l. 470-522.

### 2.1 Estrutura da tela (alta, V + F)
- Protótipo (`cjAgoraHtml` l. 5867-5885, `cjHead` l. 5838, `cjTabs` l. 5832): `PageHeader` "Caixa" / "Recebimentos do turno, sangria e fechamento. {Unidade}." com **Suprimento, Sangria, Fechar caixa** no cabeçalho; abas **Agora, Turnos, Aprovações (selo com número), Dia operacional** por permissão; banners; 4 indicadores; `.fn-two` (l. 1643: `1.4fr / 1fr`, gap 16, 1 coluna a 1100); tabela "Caixas da unidade"; rodapé de regras.
- App: título "Caixa aberto" + "Aberto às HH:MM", cartão de definição de 1128 px, texto de ajuda, 2 botões de 560 px, "Estornar pagamento" de 1128 px, "Fechar caixa" de 1128 x 52 px, lista de movimentos e "Diferenças para aprovar" empilhados. Sem abas.
- Correção: reescrever `CaixaPage` com `PageHeader` + abas (estado na URL, ex. `?aba=turnos`) + componentes abaixo. Remover o h2 "Caixa aberto".
- "Estornar pagamento" não existe no cabeçalho do protótipo (estorno só aparece como tipo de movimento, l. 5855). Manter a função como botão `ghost sm` no cartão "Movimentos do turno".
- Defeito atual: o texto de ajuda encosta nos botões (`.caixa-acoes` só tem margin-bottom e o `.f4-field-hint` não tem margem inferior).

### 2.2 Indicadores do turno (alta)
- Protótipo l. 5874: "Dinheiro na gaveta" (cego: "Oculto" + explicação) · "Vendas no turno" (cego: "Recebimentos", contagem) · "Sangrias" (nota "Suprimentos: +R$") · "Aberto há" ("desde HH:MM · Caixa N · Unidade"; valor em `--alert` se aberto demais).
- App: `dl.caixa-valores` (Fundo, Recebido em dinheiro, Suprimentos, Sangrias, Esperado), 16 px, valores 600.
- F: dinheiro na gaveta (`esperadoDaGaveta`), nota "Fundo X + recebimentos − sangrias", sangrias e suprimentos, "Aberto há" (`abertoEm`), vendas = `recebidoDinheiroCentavos` + soma de `porMetodo[].esperadoCentavos` quando não cego.
- B: número de recebimentos; vendas por forma quando cego (o servidor anula todos os esperados, o protótipo só esconde dinheiro); número/nome do caixa.

### 2.3 "Por forma de pagamento" (alta)
- Protótipo `cjMethods` l. 5860-5864: cartão com h3 (padding 14/16/0) e tabela Forma | Recebimentos | Valor, linha Total; dinheiro cego = "Oculto até a contagem".
- App: não existe na tela (os esperados por método só aparecem como dica na folha de fechamento).
- F: Forma e Valor com `ResumoDoTurnoDto.porMetodo` + dinheiro. B: coluna Recebimentos; valores não dinheiro no modo cego.

### 2.4 "Movimentos do turno" (alta)
- Protótipo `cjMovRows` l. 5854-5859, uso l. 5876: tabela Hora | Tipo (selo Recebimento verde, Suprimento cinza, Sangria âmbar, Estorno carmim) | Forma | Descrição | [Quem] | Valor (positivo `--open` 600, `.fn-in` l. 1644), 8 linhas, "Ver tudo".
- App `Movimentos.tsx`: lista em 2 linhas com divisórias, título 20 px, só suprimento e sangria, sem cartão.
- V: virar `DataTable` em cartão com selo e cor. B: recebimentos e estornos na lista do turno (`MovimentoDto` só tem suprimento/sangria), forma, comanda, nome de quem fez.

### 2.5 "Comandas esperando o caixa" (alta, F)
- Protótipo l. 5877-5879: cartão lateral (padding 16/18), h3 15/600, "Com taxa de serviço de N%"; linhas `#nº` + nome (600), "garçom · aberta há", valor à direita; botões "Registrar recebimento" e "Abrir Comandas" (`sm`).
- App: não existe.
- F: `GET /comandas` (estado aguardando / `contaPedidaEm`, `numeroTexto`, `identificacao`, `garcomNome`, `abertaEm`) com permissão `comanda:ver`; total com taxa: usar `GET /comandas/{id}/conta` (não calcular dinheiro no cliente). "Registrar recebimento" deve levar à comanda (no protótipo é simulação declarada; não copiar o modal nem o rodapé "No protótipo...").

### 2.6 Banners (média)
- Protótipo `cjBanners` l. 5846-5852: recontagem pedida, aberto há muito, "N fechamentos com diferença aguardam aprovação" + soma + "Ver aprovações".
- App: nenhum; a pendência é um botão-linha no fim da página.
- F: pendentes (`/caixa/turnos/pendentes`) e "aberto há" (limite a definir). B: recontagem pedida ao operador (a recontagem do app é feita pelo gerente), janela de funcionamento do caixa.

### 2.7 "Caixas da unidade" e regras (média)
- Protótipo `cjSlotsHtml` l. 5887-5893: tabela Caixa | Operador | Situação | Tempo | Vendas | ›. `cjRules` l. 5841-5845: linha com janela, nº de caixas, conferência cega, tolerância, sangria sem aprovação e link para Configurações.
- App: não existe.
- F parcial: turnos abertos e do dia via `GET /caixa/turnos` com `caixa:ver-todos`; tolerância e cega via `/configuracoes` (se o perfil puder ler). B: cadastro de caixas, nome do operador (`TurnoDto` só traz `operadorId`), total de vendas por turno, janela e limite de sangria.

### 2.8 Aba Turnos (alta, F + B)
- Protótipo `cjTurnosHtml`/`cjRows`/`cjPager` l. 5896-5921: 4 indicadores (Turnos, Em andamento, Com diferença, Saldo das diferenças em `--alert`), busca + chips (Todos, Abertos, Aguardando aprovação, Com diferença, Fechados) com contagem, tabela Turno | Operador | Horário | Vendas | Diferença (`.cj-d` l. 1645) | Situação | ›, paginação (l. 5906, CSS l. 1571).
- App: aba inexistente.
- F: `GET /caixa/historico` / `GET /caixa/turnos` (datas, diferença, situação). B: operador por nome, vendas por turno, número do caixa, paginação no servidor (hoje há limite fixo de lista).

### 2.9 Aba Aprovações (alta)
- Protótipo `cjAprovHtml` l. 5924-5933: um cartão por pendência (h3 "Caixa · Unidade · Operador", diferença 24/600 à direita com "aguarda aprovação"), tabela Forma | Esperado | Contado | Diferença, botões `sm` "Aprovar diferença" (primário), "Pedir recontagem", "Ver turno" (ghost), motivo do bloqueio; tabela "Aprovadas recentemente"; vazio "Nada para aprovar".
- App `Pendentes.tsx`: botão-linha "Caixa de dd/mm, hh a hh" + selo; folha lateral com lista vertical (`Conferencia.tsx`) e 3 botões grandes.
- V/F: mover para a aba, cartão por turno com `GET /caixa/turnos/{id}` e tabela; modal de motivo (`accConfirm` l. 2967) para aprovar; a recontagem do app envia valores, manter os campos no modal. "Aprovadas recentemente" via histórico (situação aprovada) + detalhe. B: nomes de operador e aprovador, limite de aprovação do perfil, tolerância no turno.

### 2.10 Aba Dia operacional (média, B)
- Protótipo `cjDiaHtml` l. 5936-5950: seg Hoje/Ontem/anteontem, banner de bloqueio, 4 indicadores, "Caixas do dia" + "Por forma de pagamento", "Fechar dia operacional".
- App e backend: não existe nada (sem rota de dia operacional). Não renderizar a aba até haver backend (decisão do dono).

### 2.11 Caixa fechado e abrir caixa (alta)
- Protótipo l. 5870 e 5880-5882: cabeçalho com "Abrir caixa"; cartão centrado (padding 28/24) "Você não tem caixa aberto" + frase conforme o caso + botão; abaixo "Caixas da unidade". Modal `cjOpen` l. 5972-5983: "Abrir caixa · Unidade", select Caixa, "Fundo de troco (R$)" pré-preenchido com o último fundo.
- App (`CaixaPage.tsx`, ramo `fechado`): h2 "Caixa fechado", frase repetida, formulário inline de largura total com botão desabilitado de 1128 px.
- V: estado vazio em cartão + modal de abertura (440 px). F: último fundo pelo histórico. B: escolha de caixa.

### 2.12 Suprimento e sangria (média)
- Protótipo `cjMove` l. 5984-5993: modal 440 px "Sangria · Caixa 1", limite no subtítulo, Valor, **Destino em select** (Cofre da casa, Depósito no banco, Pagamento de fornecedor, Outro), Motivo com exemplo no placeholder, "Cancelar" + "Registrar".
- App `MovimentoSheet.tsx`: painel lateral 420 px; ordem Valor, Motivo, Destino em texto livre; "Voltar"; sem placeholder.
- V: modal, ordem Valor/Destino/Motivo, placeholders, "Cancelar". F: select com as 4 opções (o campo `destino` é texto; "Outro" pode abrir campo livre). B: limite do perfil para mostrar no texto.

### 2.13 Fechar caixa (média)
- Protótipo `cjClose` l. 6002-6006: modal 600 px, grade 2 colunas com "Dinheiro (dinheiro contado)" obrigatório e "(total conferido)" opcionais, aviso "N comandas aguardam pagamento e não entram", regra de tolerância.
- App `FecharCaixaSheet.tsx`: painel 420 px, coluna única, campos 48 px com valor 20/600, sem aviso de comandas nem tolerância. Rótulo "Conta crédito conferido" é longo.
- V: modal largo e grade (1 coluna a 760, l. 1701). F: aviso de comandas (`/comandas`); tolerância (`/configuracoes`). Manter a diferença ao vivo (o protótipo não tem).

### 2.14 Resultado e detalhe do turno (alta)
- Protótipo `cjTDlg` l. 5953-5968 (dialog 820 x 760, l. 1640-1656; seções em cartão l. 1639): avatar com iniciais, "Caixa · Unidade", selo + operador + data + diferença, "Fechar Esc"; ações; KV (Abertura, Fechamento, Recebimentos, Vendas, Dinheiro esperado); tabela Conferência + fórmula; Movimentos; Histórico; toast "Caixa fechado com falta de R$ X: aguarda um gerente".
- App (`FecharCaixaSheet` resultado, `DecisaoSheet`): título colado no primeiro item (sem `description`, 0 px de respiro), cada método como bloco de 3 linhas com pílula, frase final em 16/600.
- V/F: criar `DetalheDoTurno` (usado por Turnos, Aprovações e pós-fechamento) com `TurnoDetalheDto`; `Conferencia.tsx` vira tabela com "não conferido" e "Confere/Falta/Sobra" em texto colorido; toast. B: nomes, vendas, nº de recebimentos, histórico de eventos (só há `aprovacoes`), "Reabrir caixa".

### 2.15 Celular (média, decisão)
O protótipo celular não tem Caixa ("Em breve"; DESIGN.md registra). O web a 390 px (trilho + cabeçalho quebrado) é referência fraca e não deve ser copiado literalmente. Proposta: mesmas peças em 1 coluna, indicadores 2 x 2, tabelas viram linhas, botões e campos com a densidade celular, folhas como hoje.

## 3. Mesas (`/salao/mesas`)

Arquivos: `frontend/app/src/features/mesas/{MapaDeMesasPage,FolhaDaMesa,TrocarMesaSheet,SeloDaMesa}.tsx`, `mesas.css`, `tipos.ts`.
Atenção: `.mesas-area` e `.mesa-*` também são importadas por Reservas.

### 3.1 Cabeçalho e resumo (alta)
- Protótipo `salMesasHtml` l. 3810-3825: "Mesas" / "Mapa do salão. O status vem das comandas abertas, nada é digitado aqui."; ação "Gerenciar mesas"; 4 indicadores Livres ("de N mesas"), Ocupadas ("N% do salão em uso"), Aguardando conta ("Prontas para liberar"/"Nenhuma"), Reservadas (horários).
- App: h2 20 px e botão "Ver reservas" de 52 px solto à esquerda; sem resumo.
- V/F: `PageHeader` + `StatGrid` calculado do `/mesas/mapa`. "Ver reservas" vira ação `sm` do cabeçalho. "Gerenciar mesas": B parcial (existe criar mesa e área e trocar área; não há editar número/lugares nem desativar; a tela fica em Configurações, que não tem rota).

### 3.2 Filtros (alta, V)
- Protótipo l. 3820-3821: chips Todas/Livres/Ocupadas/Aguardando conta/Reservadas com contagem + select "Todas as áreas" (min 150 px, l. 1558). Filtro **esmaece** (`.dim` opacidade .35), não remove.
- Celular l. 8899-8903: duas fileiras de chips (rótulos "Conta" e "Reservas"; áreas), 44 px, ligado azul sólido, gap 8, rolagem horizontal.
- App: não há filtro.

### 3.3 Mapa em cartões (alta, a maior diferença)
- Protótipo web `salTile` l. 3827-3833, CSS l. 1880-1902: área com h2 16/600 + "N de M em uso" (muted 500, ml 8); grade `repeat(5, minmax(124px,1fr))`, linhas min 112, gap 10; cartão (medido 145 x 133) padding 10/12, gap 3, raio 14, borda line; número 24/600; "N lugares" 12 muted; ponto de status 8 px em caixa 20 + palavra 13/500 muted (ondulação só em "Aguardando conta", respeitar reduced motion); linha "1h37 · R$ 162,00" 12 muted; selo "Pedido pronto"/"Parada" 11/700 pílula (`open-soft`/`wait-soft`). Variantes: livre = fundo muted; ocupada = borda esquerda 3 px `--open`; aguardando = 3 px `--wait`; reservada = borda tracejada `--wait` + "21:30 · Nome"; selecionada = borda ink + inset 1 px; `pick` = borda brand + halo 2 px; `off` .45.
- Celular `mesaTile` l. 8907-8908, CSS l. 2365-2375: 2 colunas gap 10, min 116, padding 12, gap 4, número 28/600, textos 13, selo texto+ícone 600 (relógio em aguardando/reservada), borda esquerda 4 px, selo 12/700.
- App: lista `.mesa-row` (min 56, nome 17/600, detalhe 13, pílula 28 px à direita), cabeçalho de área 16/600 com "N mesas" à direita. DESIGN.md registra "1px dividers instead of cards for lists"; o protótipo usa cartões: o protótipo vence.
- Correção: componente `TileDeMesa` + grade por área (`data-status` para as variantes); manter os `aria-label` atuais. Número em destaque sem o prefixo "Mesa" quando a identificação é numérica.
- Dados: lugares, status, `abertaDesde`, `reservadaPara` já vêm. F: total (somar `consumoCentavos` de `/comandas` por `mesaId`; mostrar só quando o usuário vê todas as comandas da mesa); "Parada" (`ultimaAtividadeEm`, regra de `comandas/lista.ts`: 40 min sem atividade; o protótipo web usa 90 min de abertura, l. 9078); nome da reserva (`GET /reservas`, cruzar por `mesaId`/horário, com `reserva:ver`). B: "Pedido pronto" (não há cozinha).

### 3.4 Painel de detalhe (alta)
- Protótipo `salDetail` l. 3835-3843, CSS l. 1880 (`.sal-split 1fr 340px` gap 16), 1903-1912, 1943: painel fixo `sticky` ao lado do mapa; vazio "Escolha uma mesa para ver as comandas, abrir ou mudar de mesa."; cabeçalho h2 22/600, "Área · N lugares", selo; banner warning com nome e hora da reserva; "Ocupada há X · consumo R$"; lista de comandas (#nº nome, "garçom · tempo · valor", status de cozinha) com "Abrir" (`sm`) e "Mudar de mesa" (ghost); "Outra comanda nesta mesa" / "Abrir comanda" / "Abrir comanda da reserva".
- App: sem painel; `FolhaDaMesa` = folha lateral de 420 px com scrim; comanda é um botão "#1 · 1" (texto sem sentido para mesa numérica) + "Trocar de mesa"; rodapé "Fechar" / "Abrir outra comanda".
- V: no computador (≥1000, `data-faixa`) renderizar `PainelDaMesa` na coluna direita (sem scrim); abaixo disso, folha. F: valor, garçom, tempo (`ComandaDto`). B: "Em preparo/Pronto".
- Celular `mesaSheet` l. 8927-8930 e CSS l. 294-297, 2221-2224: alça 36 x 4, trilha "Mesas › Mesa 3", h2 20 com selo ao lado, subtítulo 15 muted "N lugares · ocupada há X", linha "**Mesa 3** · garçom · R$" + "Abrir" pequeno, rodapé "Fechar" (largura natural) + primário em bloco. App: sem alça, trilha, selo, garçom nem valor.

### 3.5 Mesa livre (média, comportamento)
- Protótipo: tocar só **seleciona** e mostra "Abrir comanda" (painel ou folha; captura proto 111).
- App: abre a comanda no primeiro toque (`MapaDeMesasPage.linha`). Ajustar para selecionar e confirmar (mais um toque; confirmar com o dono).

### 3.6 Mesa reservada (média)
- Protótipo l. 3840-3842: "Abrir comanda da reserva" (primário).
- App: "Abrir comanda sem a reserva" + "Ver reservas".
- F: com `reserva:chegou`, primário "Abrir comanda da reserva" chamando `POST /reservas/{id}/chegou` (mesma confirmação de chegada antecipada de `logica.ts`); "sem a reserva" fica secundário/ghost.

### 3.7 Mudar de mesa (alta)
- Protótipo l. 3822 e 3845 (captura 52): modo de escolha **no mapa**: banner info "Mudar Mesa 12 de mesa / Escolha uma mesa livre." + "Cancelar"; livres destacadas, demais esmaecidas; um toque move e dá toast.
- App `TrocarMesaSheet.tsx`: folha com lista e botão "Mover".
- V: estado `movendo` no mapa (reusar `trocarMesa` e as mensagens de erro, em banner). Diferença de regra: o protótipo só aceita mesa livre; o app aceita qualquer outra (decisão do dono). `TrocarMesaSheet` só é importado por `MapaDeMesasPage`. No celular o protótipo não tem a troca: manter a folha.

### 3.8 Cabeçalho no celular (média, shell)
Protótipo `subHead` l. 8891: voltar 44 px, h1 24, "Bar · Unidade"; Mesas fica em "Mais". App: "Salão" + contexto + Sair + h2 "Mesas", aba própria. Resolver na área de shell (DESIGN.md registra as abas da fatia).

## 4. Reservas (`/gestao/reservas`)

Arquivos: `frontend/app/src/features/reservas/{ReservasPage,FolhaDeReserva}.tsx`, `reservas.css`; hoje importa `agenda.css`, `importacao.css`, `central.css`, `mesas.css`.

### 4.1 O que o protótipo tem (não há tela)
- Nova comanda web com **"É uma reserva" + Horário** e chips "Mesas livres" (l. 2619, CSS l. 1119-1126, lógica l. 6729-6744; captura proto 102).
- Comandas: filtro **"Reservas"** (l. 7002), selo "Reservada · HH:MM" (l. 6622), botão **"Chegou"** no detalhe (l. 7194).
- Mesas: cartão tracejado e painel da reserva (3.3, 3.4).
- Calendário (captura extra): linha do tempo por dia, não lista reservas.

### 4.2 Composição proposta com peças do protótipo (alta, V)
| Componente | App hoje | Correção |
| --- | --- | --- |
| Cabeçalho | `.agenda` max 720 px, h2 20, "Nova reserva" 52 px | `PageHeader` ("Reservas" / "{Unidade} · {dia}"), "Nova reserva" 34 px, largura cheia (remover max-width) |
| Dia | chip "Hoje" desalinhado (pílula ao lado de campo com rótulo "Outro dia") | `.acc-bar`: `.seg` Hoje/Amanhã + campo data 34 px, alinhados ao centro |
| Resumo | texto "4 reservas · 22 pessoas" | `StatGrid`: Aguardando, Pessoas esperadas, Chegaram, Canceladas/Não vieram (F, calculado da lista) |
| Filtro | grupos "Aguardando"/"Encerradas" | chips com contagem (padrão `cjTurnosHtml` l. 5919) |
| Lista | `li.agenda-excecao`, 3 botões grandes por linha (4 reservas ocupam 600 px; no celular cada uma ~240 px com quebra em 2 linhas de botões) | `DataTable` em cartão: Horário, Nome (+ observação em `small`), Pessoas, Mesa, Telefone, Situação (selo ponto+palavra), Ações (`Chegou` primário `sm`, "Não compareceu" e "Cancelar" ghost). Celular: cartão por reserva, "Chegou" visível e as outras em segunda linha pequena |
| Vazio (104) | parágrafo | `EmptyState` com botão "Nova reserva" |
| Nova reserva (102) | painel 420 px, 7 campos empilhados | modal 600 px, grade 2 colunas (Nome/Telefone, Pessoas/Mesa, Data/Horário, Observação); celular mantém folha |
| Cancelar (103) | painel lateral de altura total quase vazio | diálogo pequeno (`dialogo` já existe no `BottomSheet`; falta usar) |

Aproveitar o mesmo para "Mesa" em chips de mesas livres (`.chips-n` l. 2257) é opcional.

### 4.3 O que depende de backend ou de decisão
- Reserva dentro de "Nova comanda" e reserva como comanda "Reservada" que **aceita itens antes** de "Chegou": B (no backend a reserva é entidade própria e a comanda nasce no `chegou`; não há itens antecipados). O checkbox em si é F (chamar `POST /reservas`), mas o formulário do protótipo não pede nome separado nem pessoas, que o backend exige.
- Filtro "Reservas" e selo na lista de comandas: F (juntar `/reservas`), pertence à área de Comandas.
- Editar reserva: B (sem rota).
- Decisão do dono: manter a rota própria (recomendado, com as peças acima) ou absorver em Comandas como no protótipo.

## 5. Decisões para o dono
1. Computador: formulários curtos em modal central (protótipo) em vez do painel lateral que o app usa. DESIGN.md reserva o painel para a comanda e o diálogo para confirmações curtas.
2. Mesa livre: exigir "Abrir comanda" (protótipo) ou manter um toque.
3. Troca de mesa: só para livre (protótipo) ou qualquer (app).
4. Caixa: abas Turnos/Aprovações/Dia e colunas sem dado: esconder até haver backend (não mostrar vazio ou inventado).
5. Reservas: rota própria ou dentro de Comandas.
6. Breakpoints: o protótipo colapsa `.sal-split`/`.fn-two` a 1100 e `.sum` a 1180; ADR-019 e `faixa.test.ts` só admitem 500/1000/1280 (o próprio DESIGN.md cita 1100 e proíbe outro número). Sugestão: 2 colunas a partir de 1280 (ou container query).

## 6. Divergências DESIGN.md x protótipo (o protótipo vence)
- "pill 999 (chips, tabs, status badges)": protótipo usa chip raio 14, aba sublinhada, selo sem pílula.
- Toque mínimo 44 / botão primário 52 em tudo: no web o protótipo usa 34/30 px.
- "1px dividers instead of cards for lists": mapa de mesas e caixa do protótipo são cartões e tabelas.
- Anti-referência "four metric cards": escrita para a home "Agora"; o protótipo usa 4 indicadores em Caixa, Mesas e Turnos.
- Caixa "authorial mode / sem referência": vale só no celular; no web há referência completa (l. 5765-6046).
Atualizar DESIGN.md no mesmo trabalho.

## 7. Dados ou rotas que faltam no backend
- Caixa: cadastro e número do caixa (e escolha ao abrir); nome de operador/aprovador no `TurnoDto`; recebimentos e estornos nos movimentos do turno (com forma, comanda, autor); contagem de recebimentos por forma; valores não dinheiro no modo cego; total de vendas por turno; limites do perfil (sangria, suprimento, aprovação) expostos à tela; janela de funcionamento e teto de sangria sem aprovação; recontagem pedida ao operador; reabrir caixa; dia operacional; histórico de eventos do turno; paginação.
- Mesas: status de cozinha ("Em preparo", "Pedido pronto"); editar e desativar mesa; nome e id da reserva no `/mesas/mapa` (contornável no front com `/reservas`).
- Reservas: itens antes da chegada; editar reserva; reserva sem nome/pessoas a partir da "Nova comanda".

## 8. Ordem sugerida para subagentes (donos de arquivo sem sobreposição)
1. **DS-base** (sozinho, antes dos demais): tokens, densidade web, Button `sm`/`ghost`, PageHeader, StatCard, DataTable, Tabs sublinhada, Chip web, selo ponto, Banner, Modal, Select, EmptyState (`design-system/**`, `app.css` do conteúdo). Observar `bundle-budget` e axe.
2. **Mesas** (`features/mesas/**`): 3.1 a 3.7.
3. **Caixa Agora** (`features/caixa/**`, `.caixa-*` em `app.css`): 2.1-2.7, 2.11-2.13.
4. **Caixa Turnos/Aprovações/Detalhe** (depois do 3; arquivos novos em `features/caixa/`): 2.8, 2.9, 2.14.
5. **Reservas** (`features/reservas/**`; remover imports de CSS alheio): 4.2.
6. Backend (tickets próprios) para o item 7, depois ligar as colunas.

Testes a atualizar junto (textos e papéis mudam): `CaixaPage.test.tsx`, `CaixaCompleto.test.tsx`, `MapaDeMesasPage.test.tsx`, `ReservasPage.test.tsx`; e2e `caixa.spec.ts`, `caixa-completo.spec.ts`, `atalho-estorno.spec.ts`, `mesas.spec.ts`, `reservas.spec.ts`, `foco-das-camadas.spec.ts`, `acessibilidade.spec.ts` (conferir); e `scratchpad/tools/screens.mjs` antes de recapturar.
