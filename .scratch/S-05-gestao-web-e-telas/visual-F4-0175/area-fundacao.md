# F4-0175: fidelidade visual, área "fundação"

Escopo: tokens, fonte, densidade, componentes base, estados, ícones e a casca (menu lateral, trilho, barra superior, migalhas, bloco do usuário, cabeçalho de página, largura, barra de abas).
Referência única: `.scratch/S-00-novo-sistema/prototipos/index.html` (abaixo, "P" + linha). App: `frontend/design-system/src` (abaixo "DS") e `frontend/app/src`.
Método: pares de capturas 1440x900 e 390x844, estilos computados medidos nos dois lados e leitura do CSS. Nada de código de produto foi alterado.
Capturas novas (em `scratchpad/capturas`): `proto/fund-{vazio,skeleton,trilho,usuarios,modal,pend,toast,janela-pend,mesas,ficha}-*.png` e `app/fund-{vazio,skeleton,erro,garcom,trilho}-*.png`.

## 1. Veredito

As cores do tema claro e os raios estão certos (diferença máxima de 2 níveis RGB). O que faz o app parecer outro produto:

1. O computador usa as medidas de toque do celular: corpo 16px contra 14px, botão 44 a 52px contra 30 a 34px, linha de tabela 69px contra 44px.
2. A casca é outra: cabeçalho de duas linhas "Salão", sem barra de ferramentas, sem migalhas, sem cabeçalho de página, menu branco sem grupos, sem bloco de organização e de usuário.
3. No computador toda tarefa abre como gaveta lateral de altura total; o protótipo só usa janelas centralizadas, e a comanda é uma janela de 1120x780.
4. Faltam componentes: tabs sublinhadas, controle segmentado, tabela em cartão, cartão de indicador, estado vazio, avatar, kbd, menu suspenso, janela com abas, migalhas.
5. No celular a comanda mantém cabeçalho e abas (137px perdidos) e a barra "Nova comanda" flutua no meio da tela quando a lista é curta.

## 2. Por tela

### 2.1 Casca no computador (10-comandas 1440x900)

| Região | Protótipo | App | Correção |
| --- | --- | --- | --- |
| Menu | 264px (200 até 1180), fundo `--bg`, padding 12 (P865-868, P1049) | 264/200px, fundo `surface` branco (`app.css:204`) | fundo `var(--f4-bg)` |
| Topo do menu | cartão `.org` 51px: marca 28px raio 12 com inicial, nome 13/600, unidade 12 muted, seta (P869-872) | "F4 Flow4Tech Salão" (`Shell.tsx:168`) | `OrgSwitcher` com `contexto.organizacao` e `unidade`; troca por `/unidades` + `/sessao/unidade-ativa` |
| Grupos | rótulos "Operação", "Gestão", "Administração" 12/500 muted, margem 22 8 6 (P873) | lista única de 11 itens | `grupo` em `TabItem` (`router.tsx`) |
| Item | 36px, 14/500 muted, raio 14, gap 6, ícone 16px traço 1.5 em caixa de 28px (P874-882) | 44px, 14/500, gap 12, ícone 20px traço 2, espaçamento 4 | `.app-lateral-nav .app-tab` |
| Item ativo | fundo `card`, contorno `inset 0 0 0 1px line`, texto `ink` (P876) | fundo azul claro, texto azul (`app.css:176`) | trocar no menu lateral (a barra do celular continua azul) |
| Contagem e gravidade | número 12px à direita; ponto vermelho ou âmbar sobre o ícone (P880-886, P6903-6924) | não existe | contagem de comandas e "paradas" derivam de `/comandas`; o resto precisa de backend |
| Usuário | base do menu: borda superior, avatar 28 circular, nome 13/600, papel 12 muted (P888-892) | nome no cabeçalho, botão "Sair" no topo, "Recolher menu" na base | `UserBlock` com menu (Sair); o papel precisa de backend |
| Barra superior | 59px, padding 10 28: botão recolher 34px, busca 360px com `⌘K`, data e turno, tema 34px, sino 38px azul (P906-912, P1360) | 80px: h1 "Salão", linha de contexto, tema 44px, "Sair" (`app.css:62-127`, `Shell.tsx:187-215`) | barra de uma linha; recolher sai do menu e vai para cá |
| Migalhas | padding 14 28 0, 13px muted, separador "›" `faint`, atual 500 `ink` (P913-920) | nenhuma na casca; a comanda tem "Comandas › #1" azul sublinhado (`app.css:548`) | `Breadcrumbs` na casca, alimentado pela rota |
| Cabeçalho de página | h1 28/600, -0.025em, subtítulo muted a 4px, ações à direita alinhadas embaixo (P930-933) | h2 20px (`.app-empty-title`, `.central-titulo`); em Comandas o h2 é oculto | `PageHeader` no DS e trocar todas as telas |
| Conteúdo | padding 24 28 40, gap 20, sem largura máxima (P929); 20px até 1180 | padding 24 nos quatro lados | `.app-content` |

Divisão de produto (decidir antes): "Central", "Agenda" e "Reservas" não são itens de menu no protótipo (Central é a visão Tabela de Comandas; horário de funcionamento fica em Configurações; reservas ficam em Comandas e Mesas). "Pessoas" chama-se "Usuários" e "Perfis" chama-se "Perfis e permissões" (P9098-9128). Mapeamento sugerido: Operação = Comandas, Mesas, Cardápio, Clientes, (Reservas, Central); Gestão = Caixa, Promoções; Administração = Usuários, Perfis e permissões, (Agenda).

### 2.2 Trilho (menu recolhido, `app/fund-trilho` x `proto/fund-trilho`)

- Largura 72px igual nos dois.
- Protótipo: itens de 36px, rótulo de grupo vira linha de 1px, contagem vira selo azul no canto, dica escura `.rtip` à direita, marca da organização e avatar continuam (P893-903).
- App: itens de 44px, sem separadores, sem selo, dica só pelo `title` nativo, botão de recolher na base.

### 2.3 Casca no tablet (500 a 999)

Não há captura. ADR-019 e DESIGN.md registram trilho de 72px e comanda em painel lateral de 420px (resposta do dono). Aplicar ao tablet a mesma barra, migalhas, cabeçalho e densidade do computador.

### 2.4 Casca no celular, lista (10-comandas 390x844)

| Região | Protótipo | App | Correção |
| --- | --- | --- | --- |
| Cabeçalho | `.top` 12 16 10, sem borda; h1 "Comandas" 24/600 -0.025em; sub 14 muted "unidade ˅ · turno · pessoa" com a unidade em azul; botão pequeno 44px "Tema" (P2132-2135, P8487) | h1 "Salão", contexto em 2 linhas, ícone de tema e "Sair", com borda | título por rota, sem borda no celular, "Sair" vai para a aba "Mais" |
| Abas | `.tabbar` padding 6 8, gap 4; item mín. 52px, 12/600, ícone 24, ativo azul sobre `brand-soft`, selo de contagem (P2269-2274) | item 48px com margem 4, 13/500, ícone 20 (`app.css:150-185`) | medidas do protótipo |
| Conjunto de abas | Agora, Comandas, Calendário, Avisos, Mais (P8705) | Comandas, Mesas, Caixa, Cardápio, Pessoas | criar "Mais" (lista `.mlist`, linhas de 56px, P2357) com Mesas, Caixa, Cardápio, Pessoas e Sair; Agora, Calendário e Avisos precisam de backend. DESIGN.md registra que a fatia 1 só mostrava Comandas e Caixa |
| Barra "Nova comanda" | fixa logo acima das abas (`.bottom`, P2163) | com lista curta, vazia, erro ou carregando fica no meio da tela (`app.css:533`, ver `app/fund-garcom-390.png`) | `.app-content` e `.comandas` em coluna flex, `.comandas-acao{margin-top:auto}` |
| Espaçamentos | busca com margem inferior 10, chips 0 16 12, cartões gap 8 | busca começa a 16px do cabeçalho | alinhar |

### 2.5 Casca no celular, subtelas (20-comanda 390x844)

- Protótipo: tela cheia, cabeçalho próprio `.chead` (voltar 48px, rastro "Comandas › Mesa 12", total 22/600 com "Fechar conta"), sem barra de abas (P2174-2183, P8523-8535).
- App: cabeçalho "Salão" + migalha + título + abas. Nenhuma aba fica marcada porque `activeOptions.exact` é `true` (`Shell.tsx:116`).
- Correção: a rota declara `semCasca` no celular (`staticData`), e o `Shell` não desenha cabeçalho nem abas. Os `calc()` de `.comanda` (`app.css:867-885`) assumem cabeçalho de 56px, mas ele mede 80 a 99px; `.fila{top:56px}` (`app.css:1082`) tem o mesmo erro.

### 2.6 Folhas e janelas (17, 23, 29, 45, 76)

Celular:

| | Protótipo `.sheet` (P294-300, P2144, P2221) | App `.f4-sheet` (DS `styles.css:425-491`) |
| --- | --- | --- |
| Alça | 36x4 cor `line` | não existe |
| Rastro | "Comandas › Nova comanda" 13/500 | não existe |
| Padding, altura | 6 16 16; máx. 88% | 16; máx. 92dvh |
| Título e texto | 20/600 -0.02em; `.lead` 15 muted, margem 14 | 20/600; 14 muted |
| Rodapé | `.btnrow` sem borda, gap 8, secundário na largura natural, primário ocupa o resto | rodapé fixo com borda, dois botões iguais |
| Escolhas | `.opt` linha de 52px, fundo `bg`, selecionada com contorno `ink` duplo | chips em pílula (motivos de cancelamento) |
| Sombra | borda superior 1px | sombra para cima |

Computador: o protótipo nunca usa gaveta. Janelas centralizadas, raio 16, borda `line-strong`, sombra `0 16px 48px rgb(15 23 42/.28)`:

- confirmação e formulário `#amod`: 440, 600, 760 ou 1040px; cabeçalho 20 22 6 com h2 19/600; corpo 10 22 4; rodapé 14 22 20 com botões de 34px à direita (P1678-1700);
- ficha com abas `#adlg`: 820x760, cabeçalho 20 24 12 com h2 22, abas, corpo `bg` com seções em cartão (P1640-1660);
- comanda `#dlg`: 1120x780, cabeçalho com ações e total, duas colunas (P1228-1355);
- nova comanda `.qp`: 540px a 13vh, sombra `0 24px 64px rgba(0,0,0,.3)` (P1119). O app já acerta largura e posição (`data-janela`), faltam raio 16, sombra, campo de 52px 17px e rodapé sem borda.

App: de 500px para cima toda folha vira gaveta de 420px (`styles.css:493-519`), com título no topo e botão de 52px de ponta a ponta. Correção: `BottomSheet` passa a ser janela centralizada a partir de 500px, com `tamanho: "sm" | "md" | "lg" | "xl" | "ficha"`; `janela` e `dialogo` deixam de ser exceções. A comanda no computador (hoje painel `.dividido-painel`, `app.css:1279`) passa a abrir na janela grande.
Registro: DESIGN.md ("sheets, panels, dialogs") e ADR-019 permitem painel de 420px; a resposta 2 do ADR-019 fixa o painel só no tablet. O protótipo atual não usa `.panel` em nenhuma tela do web (só no catálogo, P679); `#m=web&open=3` abre a janela grande, ao contrário do que o DESIGN.md afirma.

### 2.7 Tabelas (81-central-tabela, 85-clientes)

- Protótipo `.tw` (P985-1002): cartão com borda e raio 16; cabeçalho 38px, 13/500 muted, fundo mistura `bg`+`card`, fixo; linha 44px, 14px, padding 0 14; hover; selecionada com `inset 3px 0 0 ink`; número `#1` em pílula; total 600; menu de três pontos 30px.
- App `.central-tabela` (`central.css:57-92`): sem cartão, direto no fundo; cabeçalho em negrito 13; linha de 55 a 69px com 16px; situação em pílula; "Estornar" como link azul em cada linha.
- Correção: `DataTable` (ou `.f4-table`) no DS; usar em central, clientes, fiado, matriz de perfis, pessoas (hoje lista solta; no protótipo é tabela com avatar) e promoções.
- Filtros: o protótipo usa uma linha só (busca, chips, selects de 30 a 34px sem rótulo visível); o app usa quatro campos rotulados de 48px que no celular ocupam meia tela.

### 2.8 Estados (13 vazio, 16 sem conexão, carregando, erro)

| Estado | Protótipo | App | Correção |
| --- | --- | --- | --- |
| Vazio web | `.empty` tracejado, raio 16, 56 24, centralizado, h3 20/600, texto muted, botão primário 34px (P272, P1044) | parágrafo solto "Nenhuma comanda aberta..." e um painel "Escolha uma comanda" | componente `EmptyState` |
| Vazio celular | `.empty--plain` margem 48 8, h2 20, texto 34ch, botão 52px (P2167-2169) | parágrafo | mesma peça, variante simples |
| Carregando web | grade de cartões `.skc` 158px com 4 barras (P1046, P7068) | 4 faixas de 56px com brilho azulado | `Skeleton` cinza `line`, opacidade pulsando 1.4s; formato do conteúdo |
| Carregando celular | linhas 76px raio 16, cor `line`, opacidade .55 (P274, P2166) | 56px raio 14, gradiente | idem |
| Erro web | `.banner--error` fundo `alert-soft`, borda alerta 55%, texto `ink` com título em negrito, botão 30px à direita, 52px | `.f4-notice` todo em texto vermelho, botão 44px 17px | texto `ink`, título, botão `sm` |
| Erro celular | tela `empty--plain` com h2, texto e "Tentar de novo" primário | aviso vermelho com botão que quebra para baixo | `EmptyState` com ação |
| Sem conexão | um `.banner--warning`: borda âmbar, ícone, "Sem conexão" + `small`, 48px, abre a fila (P277-284) | dois avisos azuis repetidos (casca e lista) | um banner âmbar com ícone; remover o segundo |

### 2.9 Tema escuro (10-comandas dark)

Fundo, superfície, tinta e acento batem. Diferem: menu lateral (protótipo `bg`, app `surface`) e seis tokens (seção 3.1).

## 3. Por componente

### 3.1 Tokens de cor (DS `styles.css:4-107`; P60-100)

Claro: certos. `bg` (#F9F8F8 x #F8F8F9) e `hover` (#F3F3F5 x #F1F2F4) com 1 a 2 níveis de diferença.
Escuro, corrigir nos dois blocos duplicados (linhas 57-80 e 82-107):

| Token | Protótipo | App hoje | Valor certo |
| --- | --- | --- | --- |
| surface-2 (brand-soft) | #15233F | #1F2635 | `oklch(0.260 0.056 263)` |
| ink-faint | #7D8594 | #6C727E | `oklch(0.615 0.025 263)` |
| success-soft | #12261F | #122F25 | `oklch(0.249 0.030 169)` |
| warning-ink | #E0AC48 | #E6BE6D | `oklch(0.774 0.130 81)` |
| warning-soft | #2A2312 | #382C11 | `oklch(0.259 0.031 88)` |
| error-soft | #2C1820 | #412025 | `oklch(0.239 0.035 354)` |
| info (paid) | #9AA1AE | #94A3B8 | `oklch(0.708 0.021 263)` |

Faltam: `--f4-hl` (#E6EDFC / #1A2A4A), `--f4-paid-ink`, e sombras de menu `0 8px 24px /.12`, popover `0 14px 40px /.22`, janela `0 16px 48px /.28`.
Token usado e inexistente: `--f4-surface-sunken` (`app.css:1149`, cai no `surface`; o "troco" fica sem fundo). O teste `tokens.test.ts` só confere os de espaço; estender a todos.

### 3.2 Tipografia e fonte

- Geist carrega (`Geist Variable`, auto-hospedada). Falta `-webkit-font-smoothing: antialiased` (protótipo tem; no macOS o app parece mais pesado).
- Corpo: protótipo 14/1.45 no web e 16/1.4 no celular; app 16/1.35 em tudo.
- Títulos: protótipo com tracking negativo (h1 -0.025em, h2 -0.02em, nomes -0.01em); app nenhum.
- Escala web: 11 (kbd), 12 (rótulo), 13 (meta, cabeçalho de tabela, botão pequeno), 14 (corpo, botão), 16 (nome no cartão), 20 (janela), 26 (total no cartão), 28 (h1), 32 (indicador). Celular: 12, 13, 14, 15, 17, 20, 24, 44 (teclado).
- App tem tamanhos soltos (3rem, 2.5rem, 2.25rem, 1.75rem, 1.5rem): criar tokens.
- DESIGN.md registra base 16px; ele foi escrito para o celular.

### 3.3 Densidade

Criar no DS tokens de controle e redefini-los em `@media (min-width: 500px)` no `:root` (as folhas saem em portal, fora de `.app-shell`), amarrados a `CORTE_TABLET`:

| Token | Celular | Web |
| --- | --- | --- |
| botão | 52 | 34 |
| botão pequeno | 44 | 30 |
| campo | 48 | 34 |
| chip | 44 | 30 |
| aba | 46 | 42 |
| item de menu | 52 | 36 |
| linha de lista/tabela | 52 | 44 |
| anel de foco | 3 | 2 |

Decisão necessária: o protótipo usa alvos de 30 a 36px no web, e o DESIGN.md pede 44px. No tablet com toque dá para manter a área de toque com `@media (pointer: coarse)`. No celular nada muda.

### 3.4 Botões (DS `Button.tsx`, `styles.css:137-200`; P152-195)

- Protótipo web: 34px, 14/500, padding 14, raio 14, borda `line-strong`; `--sm` 30/13; `--ghost`; `--icon` 34x34; `--pill`; hover primário `brightness(.93)`; pressionado `translateY(1px)`; desabilitado .5.
- Celular: 52px (mín. 48), 17/600, padding 20, borda `line`; `--sm` 44/14/500; perigo com borda alerta 55%.
- App: 44 (secundário) ou 52, 17/600 também no computador, padding 16; só primary, secondary, danger.
- Correção: props `size` (`md`, `sm`), `variant` ghost, `iconOnly`; medidas por token; borda do perigo suave; no celular secundário também 52px.

### 3.5 Chip, segmentado e abas

- Chip (P196-200): raio 14 (não pílula), 15px celular / 14 web, contagem 13. Selecionado no celular é azul sólido com texto branco; no web é `card` com borda `line-strong`, e o não selecionado é transparente e muted. App: pílula, azul claro com borda azul (`styles.css:223-277`). DESIGN.md registra pílula.
- Controle segmentado (P202-205): não existe no DS; "Cartões/Tabela" usa dois chips (`CentralPage.tsx`). Criar `SegmentedControl`: moldura 34px (50 no celular), padding 2, selecionado azul sólido raio 12.
- Abas (P207-211): sublinhado de 3px azul, 600, muted para `ink`, linha inferior na lista. App: pílulas (`styles.css:378-423`). Usado em picker, clientes, ficha. Reescrever `.f4-tablist/.f4-tab`.

### 3.6 Campos (DS `TextField`, `SearchField`, `MoneyField`; P213-227)

- Web: 34px, 14px, padding 10, borda `line`, fundo `card`; rótulo 12/500 muted a 6px; foco 2px.
- Celular: 48px, borda `line` (dentro de folha o fundo é `bg`); rótulo 13/600 muted.
- App: 48px, borda `line-strong`, rótulo 14/500 `ink`; busca com recuo 48px (protótipo: ícone a 12px e gap 10, texto a 43px; web ícone 15px).
- `<select>`, radio e checkbox nativos sem estilo (`CentralPage.tsx:201`, `MovimentoSheets.tsx:86`, `DividirSheet.tsx:351`, `EditorDePromocao.tsx:141`, `FolhaDeReserva.tsx:157`, matriz de perfis). Criar `Select`, `Checkbox`, `Radio` (P239-245: 20px, marcado azul).

### 3.7 Switch (`styles.css:279-376`; P246-254)

Protótipo: trilho preenchido `line-strong`, sem borda, botão 20px cor `card`; ligado azul. App: trilho vazado com borda 2px e botão 16px escuro.

### 3.8 Selos de status (DS `StatusBadge`, `ToneBadge`; P255-266)

- Protótipo: sem pílula; marcador 8px + texto 13 (500 web, 600 celular, ícone 15px no celular). Aguardando = quadrado, alerta = losango, fechado = anel; no web o texto "Aberta" fica em `ink`. Pílula com borda só no cabeçalho da comanda.
- App: pílula com fundo suave (aparece nas tabelas e na comanda), aguardando = triângulo, fechado = quadrado cheio; só na lista o fundo é removido.
- DESIGN.md registra pílula e formas próprias; alinhar ao protótipo mantendo palavra + forma.

### 3.9 Cartões

- `.card`: borda `line`, raio 16, sem sombra (P267). App igual.
- Cartão de indicador `.stat` (P938-944): 16 18 14, rótulo 13 muted, valor 32/600 -0.025em, nota 12; grade de 4 (2 até 1180). Não existe no DS (Comandas, Caixa, Usuários). O caixa do app é uma lista chave-valor em largura total.
- Cartão de comanda web `.cm` (P950-983): grade `minmax(260px,1fr)` gap 12, total 26/600, rodapé com ação. O app usa lista de 1 coluna (detalhe na área de comandas).
- Cartão de lista celular `.row` (P2157): 12 14, mín. 76, gap 2 12; app 12 16, 81px, gap 4. Ajuste fino.
- Chave-valor `.kv`, dinheiro `.money` com "R$" menor (P310-318): não existem; hoje cada feature repete CSS.

### 3.10 Toast (DS `UndoToast`, `styles.css:1002-1075`; P286-290, P1041, P2225)

- Celular: 52px, raio 14, a 12px das laterais e 88px do fundo, "Desfazer" 700 sublinhado, barra de 3px em 50% na base.
- App: raio 16, laterais 16, fundo 80px, trilho de 4px e "(8 s)" (o contador atende movimento reduzido; manter se o dono aceitar).
- Web: toast simples centralizado a 16px do fundo, 9 14, 500. O app não tem toast genérico; criar `Toast`.

### 3.11 Teclado e linhas de item (DS `Keypad`, `ItemRow`)

- Teclas do protótipo: 62px, 28/600, fundo `bg`, gap 10; "Apagar" 16/600 muted; visor 44/600 com texto-guia `faint` (P2226-2240). App: 64px, 20px, fundo `surface`, gap 8, visor "Mesa —". `tokens.test.ts` exige 64px.
- Linha de item celular `.it` (P2186-2194): 52px, colunas 34px/nome/ação/preço, nome 15, observação 12, "Cancelar" muted na mesma linha. App `.f4-row`: 92px com "Desconto, Alterar, Cancelar" azuis em segunda linha. É a maior diferença da comanda (detalhe na área própria).

### 3.12 Ícones (DS `Icon.tsx`)

- Protótipo web: viewBox 16, traço 1.5 (menu 16px, botões 15px). Celular: viewBox 24, traço 2, 20px, abas 24px (P6625, P8365).
- App: um conjunto, 20px traço 2; repetidos ou sem sentido: Central = Mesas (`grid`), Clientes = Pessoas (`users`), Promoções = bolinha, Perfis = visto.
- Adicionar do protótipo: menu (P9098-9128: comandas `M3 4h10M3 8h10M3 12h6`, mesas `M2 6h12M4 6v7M12 6v7`, cardápio `M4 2h8v12H4zM6.5 5.5h3M6.5 8h3`, clientes coração, calendário, caixa `M2 5h12v8H2zM2 8h12`, promoções etiqueta, usuários, perfis cadeado, configurações), e `back`, `undo`, `x`, `off`, `more`, `filter`, `kebab`, `chevron-down`, `panel`, `pencil`.

### 3.13 Peças ausentes

`PageHeader`, `Breadcrumbs`, `OrgSwitcher`, `UserBlock`, `Avatar` (28/40px com borda), `Kbd`, `Menu` suspenso (P1004: 180px, raio 14, sombra), `Tooltip` do trilho, `Dialog` com tamanhos, `DataTable`, `StatCard`, `SegmentedControl`, `Select/Checkbox/Radio`, `EmptyState`, `Toast`, paleta de busca `Ctrl+K` (o atalho existe em `atalhos.ts`, mas só foca a busca da lista).

### 3.14 Entrada (`EntryShell`)

Protótipo: coluna de até 520px com cartão (padding 26, borda `line-strong`, sombra `0 8px 28px /.08`), avatar e nome da unidade, campos 46px (P2496-2525). App: formulário solto no fundo. Envolver em cartão. Os botões sem estilo do protótipo são defeito dele; não copiar.

## 4. Diferenças registradas no DESIGN.md ou ADR (pedem decisão ou atualização)

1. Pílula em chips, abas e selos: protótipo usa raio 14, abas sublinhadas e selos sem fundo.
2. Base 16px e alvo 44px: protótipo web usa 14px e 30 a 36px.
3. Painel de 420px no computador: protótipo usa janela; ADR-019 fixa painel só no tablet.
4. Abas do celular: "só Comandas e Caixa"; o app já tem cinco, diferentes das do protótipo.
5. Sombra "só um nível em folha": o protótipo web tem sombra em janela, menu e popover.
6. Home "Agora" é anti-referência; o protótipo a mostra ao dono.
7. A bolinha de configuração não entra. Pelas notas das capturas, a bolinha do assistente e o "+" flutuante do web também ficam fora.

## 5. Só visual x depende de backend

Só visual (dados já existem): densidade, tokens, todos os componentes, estados, casca, migalhas, cabeçalho de página, organização e unidade no menu, troca de unidade (`/unidades`, `/sessao/unidade-ativa`), contagem de comandas e paradas (`/comandas`), indicadores de Comandas calculáveis no cliente, busca de telas e comandas abertas no `Ctrl+K`.

Sem dado ou endpoint (conferido em `backend/src/Api/openapi.json`):

- notificações (sino, aba "Avisos", selos);
- papel/perfil da pessoa em `/sessao/contexto` (bloco do usuário, "(Garçom)" no celular);
- turno nomeado ("Turno noite"); há só a hora de abertura do caixa;
- telas Dashboard e "Agora", Cozinha e bar, Calendário, Estoque, Compras, Financeiro, Relatórios, Equipe e comissões, Auditoria (sem rota de leitura) e seus contadores e pontos de gravidade;
- busca de relatórios e dados fechados na paleta.

Não desenhar item de menu sem tela.

## 6. Ordem sugerida

1. Tokens (escuro, sombras, fonte suavizada, densidade por faixa). Sozinho já muda a percepção no computador.
2. Primitivos: botão, campo, chip, segmentado, abas, selo, switch, ícones.
3. Casca: menu com grupos, organização e usuário; barra superior; migalhas; `PageHeader`; abas do celular, "Mais", telas sem casca.
4. Janelas e folhas.
5. Tabela, cartão de indicador, estados vazio, erro, carregando e offline, toast.
6. Telas (demais áreas).

Testes que vão precisar mudar junto: `Shell.test.tsx` (título "Salão", "Sair", "Recolher menu"), `tokens.test.ts` (52 e 64px), `BottomSheet.test.tsx` (regra de gaveta), `e2e/shell.spec.ts` (h1 "Salão", 44px), `salao-computador.spec.ts` e `salao-tablet.spec.ts` (painel), os usos de `alvosMenoresQue44` em tela larga e os passos de `scratchpad/tools/screens.mjs`. Conferir `bundle-budget` após os componentes novos.
