# F4-0175 · Área: lista de comandas, central e teclado de nova comanda

Referência: `.scratch/S-00-novo-sistema/prototipos/index.html` (`P:linha`). App: build de `dev-v2` em `http://127.0.0.1:4399`.
Pares comparados: 10 a 19, 80 a 83. Capturas extras: `<scratchpad>/capturas/extra-cl-*.png` (hover, menu da tabela, filtro vazio, carregando, 1100 px, 768 px, 360 px, teclado com dígito). Medidas obtidas por `getComputedStyle` nos dois lados.
Caminhos do app relativos a `frontend/`. `APP` = `app/src`, `DS` = `design-system/src`.

## Veredito

- Computador: não é a mesma tela. O protótipo tem cabeçalho de página, 4 cartões de resumo, barra Cartões/Tabela com filtros e ordenação, grade de cartões e tabela em cartão. O app tem a lista de celular esticada em uma coluna com painel vazio ao lado (`/salao`) e uma segunda tela diferente (`/gestao/comandas`).
- Tablet (768 px): quebrado. Os cartões encolhem a ~230 px e o nome vira "M...".
- Celular: próximo. Faltam título, formato dos chips, barra "Nova comanda" fixa, estados e o teclado.
- Tokens de cor e fonte conferem (claro e escuro). A diferença é de escala, componentes e layout.
- Token inexistente em toda a CSS verificada: só `--f4-surface-sunken` (`APP/app.css:1149`, com fallback; é do fechamento de conta, fora desta área).

## Causa transversal 1: não há densidade de computador

O protótipo tem dois "sabores" (`P:150-170`): web e celular. O app usa o de celular em tudo.

| Item | Protótipo web | App no computador |
|---|---|---|
| Corpo | 14px / 1.45 (`P:857`) | 16px / 1.35 (`DS/styles.css:~110`) |
| Botão | 34px, 14/500, pad 0 14, raio 14 | 52px (primário), 17/600, pad 0 16 |
| Botão pequeno | 30px, 13/500, pad 0 10 | não existe |
| Chip | 30px, 14/500, pad 0 10, raio 14 | 44px, 14/400, pad 0 16, pílula |
| Campo / select | 34px (select de ordenar 30px, 13px) | 48px, 16px |
| Segmented | 34px (botões 28px, raio 12) | não existe (dois chips) |
| Badge | 13/500, sem fundo, marcador 8px | 13/600; fora do cartão tem fundo suave e 28px |
| Título de tela | 28/600, ls -0.025em | 20/700 (central), 24/600 (topbar) |
| Padding do conteúdo | 24 28 40, gap 20 (20px até 1180) | 24 |

Correção: em `DS/styles.css`, variáveis de controle (`--f4-control-h`, `--f4-control-fs`, `--f4-control-px`, `--f4-chip-h`, `--f4-field-h`) com os valores de celular como padrão e override sob `[data-faixa="computador"]` (o `data-faixa` já está em `.app-shell`; folhas em portal precisam do atributo no `<html>`). Adicionar `Button size="sm"` e `variant="ghost"`.
Registro: `docs/design/DESIGN.md` ("touch: minimum target 44px; primary buttons 52px", "radius pill 999 (chips...)") difere do protótipo web. O e2e `alvosPequenos` deve continuar valendo só no celular e no tablet.

## Tela 1: Comandas no computador (`/salao` e `/gestao/comandas`; pares 10, 11, 12, 80)

### 1.1 Estrutura (alta, app-feature)
- Protótipo: uma tela só, `#v-com` (`P:2584-2607`): `.head`, `#banner`, `.sum`, `.bar`, `#list`, largura total (1120px em 1440). Clicar no cartão abre a comanda em janela grande `<dialog id="dlg">` sobre a lista (`P:7125-7160`, `select()` `P:~7270`).
- App: `APP/features/comandas/Dividido.tsx` força lista + `.dividido-painel` de 420px (`APP/app.css:1279-1303`) com "Escolha uma comanda para ver a conta."; a visão rica fica em outra rota (`APP/features/central/CentralPage.tsx`) e outro item de menu ("Central", `APP/router.tsx`).
- Correção: no computador, `/salao` renderiza a visão de central (componente único `ComandasWeb`), sem o painel vazio; a comanda aberta vira janela sobre a lista (a janela é da área "comanda"). Item "Central" sai do menu; `/gestao/comandas` redireciona (mantendo os parâmetros).
- Registro: `DESIGN.md` e ADR-019 falam em painel lateral de 420px. No protótipo atual `.panel` só aparece no catálogo de componentes (`P:679`); `body.pn` nunca é ligado; `#m=web&open=3` abre a janela. Divergência a confirmar com o dono.

### 1.2 Cabeçalho da página (alta, design-system `PageHeader`)
- Protótipo: `.head` (`P:930-933`, `P:2585-2591`): `h1` "Comandas" 28/600 lh 1.15 ls -0.025em; `p` "Turno noite, Unidade Centro" muted, margin-top 4; ações à direita alinhadas pela base, gap 8: "Filtros" (92x34, secundário, ícone funil 15px) e "Nova comanda" (156x34, primário, `kbd` "N" 20x18, 11px, fundo `--bg`, raio 4).
- App: sem título em `/salao` (h2 oculto); botão "+ Nova comanda" 182x52 no topo da coluna (`APP/app.css:1258-1276`); central com "Central de comandas" 20/700 (`APP/features/central/central.css:2-5`).
- Correção: criar `DS/components/PageHeader.tsx` (`titulo`, `subtitulo`, `acoes`); botão com `<kbd>N</kbd>` só no computador, sem o ícone "+". Subtítulo: unidade de `GET /sessao/contexto` e turno de caixa já lido pelo Shell. "Turno noite" (nome do turno) não existe no backend.

### 1.3 Resumo, 4 cartões (alta, design-system `StatCard` + cálculo em app-feature)
- Protótipo: `.sum` grid 4 colunas gap 12 (`P:938`), 2 colunas até 1180px (`P:1052`). `.stat` (`P:939-944`): card raio 16, borda `--line`, pad 16 18 14, ~271x113; rótulo 13 muted; valor 32/600 mt 6 ls -0.025em (28 até 1180); nota 12 muted mt 4; "Em consumo" com "R$" e centavos em 17/500 muted. Conteúdo (`renderSummary`, `P:7017-7035`): Abertas (nota "N acima de 90 min" / "Nenhuma em alerta"); Em consumo ("N comandas ativas"); Aguardando pagamento ("R$ X a receber"); Tempo médio aberta ("Alerta a partir de 1h30"). Valor que muda pisca `--hl` por 1,4 s.
- App: não existe.
- Correção: sem backend. `resumir(comandas, agora)` a partir de `GET /comandas` (`contaPedidaEm`, `consumoCentavos`, `abertaEm`; lista limitada a 200 em `GestaoDeComandas.cs:44`). Sem `consumoCentavos`, ocultar os dois valores em dinheiro. Para quem não vê as de outros, o resumo é só das próprias (o protótipo do garçom faz o mesmo). Criar `--f4-highlight` (#E6EDFC claro, #1A2A4A escuro).

### 1.4 Barra de visão, filtros e ordenação (alta)
- Protótipo: `.bar` flex gap 12, altura 34 (`P:946-948`, `P:2594-2603`):
  - `.seg` "Cartões | Tabela" (`P:202-204`): borda `--line-strong`, pad 2, raio 14, fundo card; selecionado fundo `--brand`, texto branco, raio 12.
  - `.chips` gap 6: Todas, Abertas, Aguardando, Em alerta, Reservas, **sem contagem**; 30px; não selecionado transparente, borda `--line`, texto muted; selecionado fundo card, borda `--line-strong`, texto ink (`P:156`, `P:196-197`).
  - "Ordenar" + select 146x30 (Mais recentes, Mais antigas, Cozinha primeiro, Maior valor, Mais tempo aberta), à direita, só em Cartões (`P:967-971`).
  - `.info` "17 de 17 comandas" 13 muted.
- App `/salao`: chips Minhas/Todas/Abertas/Aguardando com contagem, pílula 44px, selecionado `surface-2` + borda accent (`DS/styles.css:224-275`). Central: dois chips soltos à direita para a visão e a frase "11 comandas abertas" em 16px.
- Correção: criar `DS/components/SegmentedControl.tsx` (Radix ToggleGroup) e `DS` `Select` compacto; chip web conforme acima. Filtros "Em alerta" (cliente, aberta >= 90 min, `P:6614`, `P:9078`) e ordenação (recentes = `ultimaAtividadeEm`, antigas, valor, tempo) em `APP/features/comandas/lista.ts`. "Minhas" não existe no web do protótipo.
- Precisa de backend: "Reservas" (comanda reservada) e "Cozinha primeiro". Não desenhar até existir.

### 1.5 Grade de cartões (alta, design-system `ComandaCard`)
- Protótipo: `.grid` `repeat(auto-fill,minmax(260px,1fr))` gap 12 (`P:951`), 4 colunas em 1440. `cardHtml` (`P:7041-7050`), CSS `P:952-981`, `P:1136-1140`, `P:1917`:
  - cartão: pad 14 16, coluna gap 10, raio 16, ~271x199; hover borda `--line-strong` e fundo `card 70% + hover`; em alerta borda `--line-strong`;
  - linha 1: pílula do número `.cnum` (12/600, pad 1 8, borda `--line-strong`, fundo `--bg`, muted) + nome 16/600 (sublinha no hover) + fixar (24px, aparece no hover) + estado de cozinha à direita (13/500, ponto 8px);
  - total: "R$" 14 muted + número 26/600 ls -0.025em, à esquerda;
  - meta 13 muted, gap 6 12: "1h37 aberta" (vermelho 600 em alerta), garçom, "9 itens";
  - `.last` borda superior, pad-top 8, uma linha com reticências: "Último: 2× Caldinho de feijão · 21:58" / "Sem itens ainda";
  - ações: badge "Aguardando pagamento" (marcador quadrado âmbar) quando houver; "Fechar conta" ghost 30px alinhado à direita, margin-right -10. O cartão inteiro é clicável.
- App: `.comanda-card` horizontal 692x81 (`APP/app.css:383-447`); central 371x125 com link "Estornar" sublinhado em todos os cartões, inclusive R$ 0,00 (`CentralPage.tsx:41-78`, `central.css:25-53`).
- Correção: criar `ComandaCard` (variante `grade`) em `DS` ou `APP/features/comandas/`; número visível (`numeroTexto`); remover "Estornar" do cartão (vai para o menu da linha ou a janela da comanda); formato de duração web "57 min" / "1h37" (`P:6617`), diferente do celular "1h 37min" (`P:8364`); nome pode quebrar linha. "Fechar conta" navega para a comanda já na conta (parâmetro de rota, só front; respeitar permissão).
- Alerta: no web é idade >= 90 min no tempo, sem badge "Parada". O app aplica a regra do celular (40 min parada, `lista.ts:7`) no computador.
- Precisa de backend: contagem de itens e último item (nome, quantidade, hora). `PostgresResumosDasComandas` já carrega os itens (`backend/src/Comandas/Infrastructure/ComandasInfrastructure.cs:~1340-1358`), então é extensão pequena de `ResumoDaComanda`/`ComandaDto` (`backend/src/Api/ComandasEndpoints.cs:11-31`) + contrato. Estado Em preparo/Pronto/Entregue não existe (sem KDS).

### 1.6 Fixar comanda (baixa, app-feature, só front)
- Protótipo: `.cm__pin` (`P:961-964`), fixadas no topo, `localStorage` (`P:7052-7056`). App: não existe. Correção: botão com `aria-pressed`, chave por navegador.

### 1.7 Botão "Filtros" e filtros da central (média)
- Protótipo: "Filtros" só alterna o chip "Em alerta" com toast (`P:7696`). Não há gaveta nem campos.
- App: formulário permanente Garçom / Mesa / Aberta há (min) / Número com rótulo e placeholder repetidos, campos de 48px (`CentralPage.tsx:212-285`, `central.css:7-19`); no celular quebra em 3 linhas.
- Conflito: o spec S-05 (história 11) exige esses filtros. Recomendação: "Filtros" abre um popover com os quatro campos (34px) e contador de filtros ativos; barra fica igual ao protótipo. Decisão do dono.

### 1.8 Busca (média)
- Protótipo web: sem campo na lista; a topbar abre a paleta `⌘K` (`P:7550`). App: campo "Buscar comanda" 48px acima dos chips; Ctrl+K foca nele.
- Correção: no computador mover para a topbar (shell); enquanto a paleta não existir, campo de 34px na topbar filtrando a lista. Estado 14 no computador não tem par.

## Tela 2: Tabela (par 81)

### 2.1 Tabela (alta, design-system `DataTable`)
- Protótipo `tableHtml` (`P:7058-7064`), CSS `P:984-1001`: cartão `.tw.card` (raio 16, borda, fundo card); `th` 38px 13/500 muted, fundo `bg 50% + card`, sticky, pad 0 14; linhas 44px 14px, hover `--hover`, selecionada com barra interna 3px ink; colunas **Nº** (pílula), **Status** (badge sem fundo: círculo "Aberta", quadrado "Aguardando pagamento"), **Comanda** (600), **Garçom**, **Abertura** (hh:mm), **Tempo** (vermelho 600 em alerta), **Itens** (direita), **Total** (direita 600), ações (kebab). Cabeçalhos ordenam com seta; padrão Tempo decrescente. Linha focável, Enter/Espaço abre.
- App (`CentralPage.tsx:81-136`, `central.css:57-92`): sem cartão, `th` 42px 13/700, linhas 69px 16px, badge com fundo, colunas Comanda(#)/Mesa/Garçom/Valor/Tempo/Situação/Estorno, sem ordenação, só o número é link.
- Correção: colunas e medidas acima, linha clicável, `aria-sort`. "Abertura" sai de `abertaEm` (front). "Itens" precisa de backend (1.5). Atenção: na tabela web o status continua "Aberta" mesmo em alerta.

### 2.2 Menu da linha (média, design-system `Menu`)
- Protótipo: `.kebab` 30x30 + `.menu` 180px, raio 14, borda `--line-strong`, sombra 0 8 24 12%, item 34px (`P:1002-1007`, `P:7702-7709`): "Abrir detalhe", "Transferir", separador, "Mandar ao caixa". Setas e Esc.
- App: não existe; só "Estornar".
- Correção: Radix DropdownMenu. Endpoints já existem (`trocar-mesa`, `trocar-garcom`, `pedir-conta`); "Estornar" entra aqui, com permissão. Ícones novos em `DS/components/Icon.tsx`: filter, more, pin, arrow-up, wifi-off, close, back.

## Tela 3: Estados no computador (pares 13, 16, 82)

| Estado | Protótipo | App | Correção |
|---|---|---|---|
| Vazio | `.empty` (`P:272`, `P:1044-1045`): cartão tracejado, pad 56 24, centro; "Nenhuma comanda aberta", "Tecle [N] e digite o número da mesa ou um nome.", botão 34px; resumo zerado e barra continuam (`P:7074`) | frase muted à esquerda e painel vazio | `DS/EmptyState` (variantes cartão e plain) |
| Filtro sem resultado | mesmo cartão: "Nada encontrado", "Nenhuma comanda corresponde à busca ou ao filtro atual.", "Limpar filtros" | frase + botão 52px (`comandas-nada`) | `EmptyState` |
| Carregando | 8 `.skc` na grade: 158px, 4 barras (20/55%, 30/40%, 14/80%, 14/65%), pulso (`P:1046`, `P:7068`) | 4 faixas 56px com shimmer azulado; barra some (`DS/styles.css:~953`) | skeleton de cartão; manter cabeçalho e barra |
| Erro | `.banner--error` abaixo do cabeçalho (`P:277-278`, `P:7080`): pad 10 14, raio 14, fundo alert-soft, texto ink, negrito + frase, botão sm à direita | `Notice` com texto vermelho, raio 16 | `Notice` com título, texto ink, ação sm |
| Sem conexão | só o banner de erro | **dois** avisos azuis repetidos (`BarraDeFila` + `ComandasPage.tsx:102`) | um só; remover o da lista quando a barra global já avisa |
| Reconectando | não desenhado | `Notice` info (F4-0140, registrado no `DESIGN.md`) | manter, compacto |

## Tela 4: Nova comanda no computador (pares 17, 19)

### 4.1 Janela (alta, app-feature `NovaComandaJanela`)
- Protótipo `.qp` (HTML `P:2616-2623`, CSS `P:1117-1134`, JS `P:6652-6752`): 540px a 13vh, pad 20 20 18, raio 16, borda `--line-strong`, sombra 0 24 64 30%, scrim 45%. Ordem:
  1. "Nova comanda" 20/600, mb 12;
  2. campo composto 52px fundo `--bg` raio 14 (foco: borda brand + anel 3px 25%): ícone "+", input 17/500 com placeholder "Número da mesa ou nome: 7 ou Dona Maria", botão enviar 40x40 brand raio 12 com seta para cima;
  3. dica 13 muted ao vivo: "Toque numa mesa livre..." / "Enter cria Mesa 7 e abre para lançar os itens." / "Mesa 1 já está aberta. Enter abre.";
  4. checkbox "É uma reserva" (+ horário);
  5. "Mesas livres" + chips pílula 32px 14/600 com capacidade 11 muted, um toque abre;
  6. separador, "Cliente (opcional)" + "+ Vincular ou cadastrar cliente".
  Sem rodapé Cancelar/OK.
- App `NovaComandaSheet.tsx` (`janela`): posição e largura iguais; pad 16, raio 20, descrição fixa, rótulo "Mesa ou nome", input 48 com anel 3px, chips redondos 44px sem rótulo nem capacidade, rodapé Cancelar/OK 52px.
- Correção: layout acima; `normIdent` (`P:6655-6661`); `paraMesa` passar a ler `capacidade` (já vem em `MesaDto`). Cliente: só front (`/clientes` + `PUT /comandas/{id}/cliente` após abrir). Reserva: `POST /reservas` existe, mas "abrir comanda já como reserva e lançar itens" não: backend.
- Mesa ocupada: protótipo abre a comanda existente com Enter; app abre confirmação "já está ocupada" com "Abrir outra comanda" (`NovaComandaSheet.tsx:139-182`). Recomendação: dica inline + Enter abre a existente; "abrir outra" como ação secundária pequena. Decisão do dono (muda comportamento).

### 4.2 Bolinha "+" flutuante (baixa, shell)
`#qpb` 48px, right 16 bottom 72 (`P:2615`, `P:1100-1104`) está no template do app web, em qualquer tela. O manifest das capturas a trata como item só do protótipo; pelo código é componente do app. Confirmar com o dono.

## Tela 5: Tablet 500 a 999 px (alta)
- Protótipo a 768: trilho 72, cabeçalho, resumo 2x2, barra, grade de 2 colunas em largura total.
- App: `Dividido.tsx` + `grid-template-columns: 1fr 420px` mesmo sem comanda aberta; sobra ~212px: nomes "M...", chips em 3 linhas (`extra-cl-app-salao-768.png`).
- Correção: mesma tela da web (grade `auto-fill`); painel de 420px só com comanda aberta e, abaixo de ~900px, sobreposto (decisão ADR-019 x protótipo). Barra com `flex-wrap`.

## Tela 6: Lista no celular (pares 10, 11, 12, 15)

| Componente | Sev. | Protótipo | App | Correção |
|---|---|---|---|---|
| Cabeçalho (shell) | alta | `.top` pad 12 16 10; h1 "Comandas" 24/600 ls -0.025em; sub 14: "Unidade (botão de troca na cor brand) · **Turno noite** · Nome (Perfil)"; botão "Tema" 61x44 (`P:2132-2134`, `P:8487-8488`) | h1 "Salão" em todas as telas (`router.tsx` `Shell title`), ícone de tema + "Sair", borda inferior, 80px | título por rota; sem borda; troca de unidade no subtítulo (endpoint existe). "Sair" fica no app até existir a aba "Mais" |
| Busca | baixa | 48px, borda `--line`, ícone 20 a 12px, gap 10, margem 0 16 10 | borda `border-strong`, texto em x=64 (padding 48) | borda `--f4-border`, ícone left 13, padding-left 42 |
| Chips | média | 44px, raio 14, 15/500, pad 0 14, fundo card, borda `--line`; selecionado **azul cheio**, texto branco; contagem 13 opacidade .8; "Aguardando pgto" (`P:165`, `P:2152-2154`, `P:8480`) | pílula, 14, selecionado azul claro com borda; "Aguardando" | override mobile no `DS` Chip (DESIGN.md registra pílula e surface-2) |
| Linha da comanda | média | `.row` min 76, pad 12 14, gap 2 12, raio 16; nome/total 17/600 ls -0.01em; meta 14; badge 13/600 gap 5, ícone 15, "Aguardando pgto" (`P:2156-2162`, `P:8431-8501`) | 81px (badge min-height 28), badge com padding-left 12, "Aguardando pagamento" trunca a meta ("Garcom d...") | zerar min-height e padding do badge no cartão, gap 2px, rótulo curto no celular, ls |
| Barra "Nova comanda" | alta | `.bottom` pad 10 16 12, borda superior, botão 52; **sempre colada acima das abas** (flex com `.scroll` flex 1) (`P:2163`, `P:8493`) | `sticky`; em lista curta, vazia ou sem resultado flutua no meio da tela (pares 13, 14, 360px); 85px por `margin-top: 8` de `.entry-submit` | coluna com altura cheia (`.comandas{flex:1;display:flex}` + lista `flex:1`), remover margin-top; desabilitar em carregando/erro |
| Abas (shell) | média | 65px, pad 6 8, item min 52, ícone 24, 12/600; Agora, Comandas, Calendário, Avisos (selo), Mais (`P:2269-2275`) | 57px, 13px, Comandas/Mesas/Caixa/Cardápio/Pessoas, sem "Mais" | medidas iguais; itens extras vão para "Mais". Agora/Calendário/Avisos dependem de telas e dados inexistentes (DESIGN.md registra o corte) |

Escuro: cores equivalentes, sem diferença própria. Ordem da lista (paradas primeiro) confere.

## Tela 7: Estados no celular (pares 13, 14, 16; `extra-cl-proto-mob-err/skel`)

| Estado | Protótipo (`P:8478-8486`, `P:2165-2169`) | App | Correção |
|---|---|---|---|
| Vazio | busca e chips visíveis; margem 48 8; h2 20/600; "Abra a primeira do turno. Leva uns segundos: escolha mesa ou balcão e já lance os itens."; botão primário auto | frase muted; busca e chips somem | `EmptyState plain` |
| Sem resultado | "Nada por aqui" / "Nenhuma comanda neste filtro com “x”." / "Ver todas" sm 44px 14/500 | "Nada com “x”. Tente o número da comanda." + botão grande | idem |
| Erro | "Não deu para carregar as comandas" / "Confira o sinal do Wi-Fi..." / "Tentar de novo" primário | `Notice` vermelho | idem |
| Carregando | 7 blocos 76px raio 16, opacidade .55 pulsando | 4 de 56px, sem busca/chips | skeleton `row` |
| Sem conexão | banner âmbar: borda `--wait`, fundo card, ícone wifi cortado, **Sem conexão** + "Você pode seguir lançando. Nada se perde.", margem 0 16 10 (`P:279`, `P:281`) | dois avisos azuis empilhados (~170px) | um banner `warning` com título e ícone |

## Tela 8: Teclado de nova comanda no celular (pares 17, 18, 19)

### 8.1 Folha do teclado (média, design-system `BottomSheet`/`Keypad`)
Protótipo (`P:8660-8667`, `P:2224-2237`) x app (`NovaComandaSheet.tsx`, `DS/styles.css` `.f4-sheet`, `.f4-keypad`, `APP/app.css:561-580`):

| Parte | Protótipo | App |
|---|---|---|
| Folha | pad 6 16 14, borda superior, alça 36x4 | pad 16, sem alça |
| Trilha | "Comandas › Nova comanda" 13px | não há |
| Visor | 44/600 ls -0.03em; vazio "Número da mesa" em `--faint`; digitado "Mesa" 16 muted + número | 48px; "Mesa —"; descrição "Digite o número da mesa." acima |
| Status | linha 15 muted: "Digite o número ou toque numa mesa livre" / "Mesa N será aberta agora" / "Mesa N já está aberta: o OK abre ela" | não há |
| Mesas livres | rolagem horizontal, "Mesa 1", 44px raio 14, 15/500 | quebra em linhas, "3", pílula |
| Teclas | min 62, fundo `--bg`, 28/600, gap 10; Apagar/Cancelar 16/600 muted | 64, fundo surface, 20/600, gap 8; ações 14/500 |
| Rodapé | "Dar um nome" largura natural + primário em bloco "OK" / "Abrir Mesa N", sem linha | dois botões iguais, borda superior, sempre "OK" |

Contraste: `--faint` no placeholder é 2,9:1; o `DESIGN.md` proíbe em texto informativo. Texto de 44px passa como decorativo só se a linha de status repetir a informação; caso contrário usar `ink-muted`.

### 8.2 Folha do nome (média)
Protótipo (`P:8668-8671`): "Comanda com nome" / "Para balcão, reserva ou grupo. Aparece assim na lista."; input 52px fundo `--bg` placeholder "Ex.: Dona Lúcia" com "Abrir" ao lado; abaixo "Voltar ao teclado"; trilha "Comandas › Dar um nome". App: "Dar um nome", rótulo "Nome da comanda", rodapé Voltar/OK. Correção: copiar layout e textos.

### 8.3 Mesa ocupada (média)
Mesma decisão de 4.1: protótipo resolve no teclado ("Abrir Mesa 3"); app troca de folha e mostra "#1 · 1". Mesa reservada não existe no protótipo: manter a confirmação só para reserva.

## Shell que afeta estas telas (conferir com a área de shell; alta)
Sidebar com seletor de unidade, grupos (Operação, Gestão, Administração, Sistema), item ativo em cartão branco com borda, contagens e pontos de severidade, usuário no rodapé, fundo `--bg` (app: branco, "Flow4Tech Salão", item ativo azul claro, ícone "•" em Promoções); topbar 59px com recolher, busca `⌘K`, data/turno/relógio, tema, sino (`P:2547-2580`, `P:865-909`); trilha "Operação › Comandas" (`P:913-920`); sem o h1 "Salão". Sidebar de 200px: o protótipo troca em 1180 (`P:1050`), `DESIGN.md`/ADR-019 registram 1000-1279. Destinos e sino sem tela ou dado no backend.

## O que depende de dados ou endpoint

| Item do protótipo | Situação |
|---|---|
| Contagem de itens (cartão e coluna) | estender `ResumoDaComanda`/`ComandaDto` (pequeno) |
| Último item do cartão (quantidade, nome, hora) | idem |
| Estado Em preparo/Pronto/Entregue e ordem "Cozinha primeiro" | não há KDS |
| Chip "Reservas", badge "Reservada · hh:mm", "Chegou", abrir comanda como reserva | comanda não tem vínculo com reserva |
| Nome do turno ("Turno noite") e relógio de turno da unidade | não existe; só turno de caixa do operador |
| Sino/Avisos, abas Agora e Calendário, busca global com dados | não há dados/telas |
| Alerta 90 min / 40 min configurável | constante no front; opção de organização opcional |

Só front: layout, resumo, segmented, "Em alerta", ordenação (4 de 5), fixar, menu da linha, nova comanda com capacidade e cliente, estados, teclado.

## Componentes a criar e ordem sugerida (para dividir entre agentes sem conflito)
1. `DS`: densidade por faixa, `Button` sm/ghost, `Chip` (web e celular), ícones novos, `SegmentedControl`, `Select`, `PageHeader`, `StatCard`, `EmptyState`, `Menu`, `Notice` com título, `Skeleton` card/row, `BottomSheet` com alça e trilha. Um agente (todos tocam `DS/styles.css`).
2. `APP/features/comandas/web/` (CSS próprio, fora de `app.css`): `ComandasWeb`, `Resumo`, `BarraDeVisao`, `ComandaCard`, `TabelaDeComandas`, `MenuDaComanda`, `FiltrosPopover`; lógica pura em `lista.ts`; `router.tsx`/`Dividido.tsx`/`CentralPage.tsx`.
3. `APP`: lista do celular (barra fixa, linha, estados, offline) e `NovaComandaSheet` (janela web, teclado, nome).
4. Backend: itens e último item no resumo + contrato.
5. Shell (área própria): título por rota, sidebar, topbar, trilha, abas.

Testes que vão quebrar e precisam acompanhar: `APP/features/**/*.test.tsx`, `app/e2e/lista-de-comandas.spec.ts` (heading "Minhas comandas", fluxo "Dar um nome" > "OK"), `central-comandas.spec.ts`, `comandas.spec.ts`, e `<scratchpad>/tools/screens.mjs` (rótulos).

## Decisões do dono
1. Unificar `/salao` e Central no computador e abrir a comanda em janela (protótipo) em vez do painel de 420px (DESIGN.md/ADR-019).
2. Filtros da central (spec) dentro do botão "Filtros".
3. Mesa ocupada: abrir a existente (protótipo) ou confirmar (app).
4. Alvos de 30-34px no computador (protótipo) contra os 44px do DESIGN.md.
