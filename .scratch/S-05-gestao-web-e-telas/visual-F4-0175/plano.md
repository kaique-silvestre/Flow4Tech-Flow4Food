# F4-0175: plano para o app ficar igual ao protótipo

Referência única: `.scratch/S-00-novo-sistema/prototipos/index.html` (`#m=web`, `#m=mobile`).
Medidas, linhas do protótipo e valores por componente estão nos relatórios `area-*.md` desta pasta; cada pacote lê o seu antes de codar. Onde este plano contradiz um relatório, vale o plano.
Caminhos: `A/` = `frontend/app/src`, `DS/` = `frontend/design-system/src`, `F/` = `A/features`, `e2e/` = `frontend/app/e2e`.

## 1. Diagnóstico

- O computador usa as medidas do celular (16px, botão 44/52, campo 48, linha 55 a 112px). O protótipo web usa 14px, 30 a 34 e 44 a 60px.
- A casca é outra: sem grupos no menu, organização, usuário, barra de ferramentas, migalhas e cabeçalho de página.
- Comandas e comanda têm outra estrutura: o protótipo tem uma tela única em largura total e a comanda em janela 1120x780; o app tem lista estreita mais painel de 420px.
- Faltam cerca de 20 componentes no design system; as telas de gestão são listas de celular esticadas.
- Cores claras, raios e a fonte Geist já batem.

## 2. Orçamento de bundle: o plano NÃO cabe hoje

Build de `dev-v2` (`6d49493`) feito nesta consolidação, medido por `frontend/scripts/bundle-budget.mjs`:

| Medida (gzip) | Atual (bytes) | Limite | Folga | Estimativa ao fim | Limite proposto |
|---|---|---|---|---|---|
| CSS total | 10230 | 10240 (10 kB) | 10 B | 17 a 19 kB | 20 kB |
| JS de entrada e maior arquivo | 143780 | 144384 (141 kB) | 604 B | 146 a 148 kB | 150 kB |
| JS total | 269231 | 271360 (265 kB) | 2,1 kB | 280 a 285 kB só visual; 300 a 310 kB com a onda 3 completa | 310 kB |

As estimativas são projeção, não medida. Base do CSS: o protótipo tem 4,9 kB (componentes), 19,8 kB (web, com cerca do dobro das telas) e 4,9 kB (celular), em gzip. Parcelas: fundação +3,0; casca +0,9; telas +6,3 a +8; limpeza final -1,2.

- Sem aumento aprovado pelo dono, nada depois do passo 1.1 passa no gate `bundle-budget`.
- Não adicionar dependência de interface: `Menu`, `Select` e `SegmentedControl` são próprios ou nativos (hoje só há Radix Dialog e Tabs).
- Tudo que não é casca ou lista vai em chunk por rota ou `import()`.
- Cada pacote informa o delta (`pnpm --filter @flow4tech/app build && pnpm --filter @flow4tech/app bundle:check`). A onda 4 baixa os limites para o real mais 0,5 kB (CSS) e mais 3 kB (JS).
- O `dist/` que está no repositório é antigo (CSS 9937 B); não usar como base.

## 3. Regras para todos os pacotes

1. Só visual por padrão: comportamento, permissões, auditoria, rotas e textos de erro ficam, salvo decisão registrada (seção 8).
2. Nenhuma tela, coluna, selo ou botão sem dado ou rota. Omitir, não desenhar vazio nem inventado.
3. Axe estrito (WCAG 2.1 AA) verde. Não copiar `--faint` em texto informativo (2,9:1), nem os defeitos do protótipo (botões sem estilo na entrada, tabela de promoções cortada, cabeçalho quebrado a 800px, ações em coluna nas categorias). Foco visível e foco devolvido ao fechar.
4. Celular (< 500) e toque mantêm alvos de 44px.
5. Cortes de tela: só 500, 1000 e 1280 (ADR-019, `DS/faixa.ts`). Os cortes 1100, 1180 e 900 do protótipo viram 1280 ou 1000, ou container query.
6. Dono de arquivo é exclusivo na onda. Fora da sua lista, não editar: `DS/**`, `A/styles/legado.css`, `A/test-utils.tsx`, `e2e/capturas.ts`, `e2e/api-simulada.ts` (no máximo acrescentar no fim), `router.tsx` e `Shell.tsx` (salvo o pacote indicado). Faltou algo no DS: resolver local na feature e avisar o orquestrador; ajuste no DS é um passo em série entre ondas.
   Teste unitário ou e2e de arquivo sem dono na onda (incluindo `acessibilidade.spec`) pode receber ajuste mínimo de seletor ou rótulo pelo pacote que o mudou.
7. Cada onda parte de `dev-v2` com a anterior integrada. Um worktree por pacote, `PW_PORT` próprio.
8. Registrar o ID em `docs/tickets.md` antes (sugestão abaixo, a partir de F4-0176). Branch `feat/F4-NNNN-...`.
9. Pronto = `pnpm lint`, `pnpm -r typecheck`, `pnpm -r --if-present test`, `pnpm arch:front`, `pnpm dead:front`, e2e do pacote, axe, orçamento, e as capturas.

Aceite por captura (IDs de `T/screens.mjs`): 1440x900 e 390x844, claro e escuro, lado a lado com o par do protótipo; mesma ordem de blocos, mesmos componentes, alturas e fontes com diferença máxima de 2px (`getComputedStyle`); sem rolagem lateral em 360 e 820. Os dados diferem por projeto (seed x amostra). Onde o protótipo de celular não tem a tela (cardápio, usuários, perfis, clientes, promoções, reservas, agenda, central), o celular mantém o layout e usa os componentes novos.

## 4. Componentes (lista única, sem repetição)

Em `DS/` (todos no passo 1.2):

- Tokens: 7 valores do escuro (fundação 3.1), `--f4-highlight`, `--f4-paid-ink`, sombras de menu, popover e janela, escala 12/14/16/20/22/26/28/32/44, densidade (botão 52/34, pequeno 44/30, campo 48/34, chip 44/30, aba 46/42, linha 52/44, foco 3/2), suavização de fonte, tracking de títulos. Trocar o uso de `--f4-surface-sunken` (não existe).
- Ajustar: `Button` (`size="sm"`, `ghost`, `iconOnly`), `Chip` (web transparente; celular selecionado azul cheio; raio 14), `Tabs` (sublinhada), `TextField`, `SearchField`, `MoneyField`, `Switch`, `StatusBadge`/`ToneBadge` (sem pílula, formas do protótipo, mantendo palavra mais forma), `Notice` (título, ação `sm`, aviso em contorno, fila clicável), `Skeleton` (linha e cartão), `UndoToast`, `Keypad`, `ItemRow`/`Stepper` (web e toque), `RoundBar` (três estados), `Icon` (conjunto do menu e back, undo, x, off, more, filter, kebab, chevron-down, panel, pencil, pin).
- `BottomSheet`: celular com alça, trilha e rodapé sem linha; de 500 para cima, janela central `sm` 440, `md` 600, `lg` 760, `xl` 1040, `ficha` 820x760 (cabeçalho, abas, corpo, barra de salvar). Substitui `RecordDialog`, `RecordWindow`, `FormDialog` e `Modal` dos relatórios.
- Novos: `PageHeader`, `StatCard`/`StatGrid`, `DataTable` (cartão, linha clicável, `aria-sort`) com `Toolbar`, `Pagination`, `SegmentedControl`, `Select`, `Textarea`, `Checkbox`, `Radio`/`RadioCard`, `OptionList`, `Menu`, `EmptyState`, `Avatar`, `Tag`, `SectionCard`/`LogList`, `KeyValue`/`Money`, `Toast`, `Kbd`.

Na casca (1.3): menu e trilho, organização e unidade, usuário, barra superior, migalhas, abas do celular e "Mais", aviso de fila. Nas features (um uso): `ComandaCard`, resumo, `ComandaDialog`, rodada pendente, cupom e aba Conta, `TileDeMesa`, `PainelDaMesa`, `ProductPicker`.

## 5. Onda 1: fundação (UM agente, em série, um commit por passo)

### 1.1 Preparo mecânico (F4-0176), sem mudança visual
- Dividir `A/app.css` (1317 linhas). Ele vira só um índice de `@import` na ordem original, para manter a cascata:
  - 1-23 `styles/base.css`; 24-318 `shell/shell.css`; 319-373 `F/entrar/entrada.css`; 374-470 `styles/legado.css`
  - 471-522 `F/caixa/caixa-base.css`; 523-594 `F/comandas/lista.css`; 595-653 `F/comandas/comanda.css`; 654-865 `F/comandas/picker.css`
  - 866-1016 `F/comandas/comanda-barra.css`; 1017-1080 `F/comandas/comanda-acoes.css`; 1081-1102 `F/fila/fila.css`; 1103-1256 `F/comandas/conta-base.css`; 1257-1277 `F/comandas/lista-faixas.css`; 1278-1317 `F/comandas/dividido.css`
- Acabar com CSS importado entre features (reservas, clientes, promoções, mesas, matriz, cardápio): classes compartilhadas vão para `legado.css` (congelado até a onda 4). Separar de `movimento.css` o que `DividirSheet` e `EstornoSheet` usam, para `recebimento.css`.
- Dividir `DS/styles.css` em `DS/styles/*.css` (índice em `styles.css`); ajustar os testes que leem CSS (`tokens`, `QueueList`, `RoundBar`, `StatusBadge`, `Shell.test`).
- Dividir `ComandaPage.tsx` (1296 linhas) em `F/comandas/comanda/{Cabecalho,Itens,Rodada,Barra,Estados,MenuDaComanda,Cliente,Historico}.tsx` e `F/comandas/conta/AbaConta.tsx` (`Cliente` e `AbaConta` nascem vazios).
- Mover `EntryShell` para `F/entrar/EntryShell.tsx`.
- `e2e/capturas.ts`: tamanhos >= 1000 sem `hasTouch`/`isMobile` (o projeto de celular herda toque e esconderia a densidade web); `alvosMenoresQue44` só em tamanhos de toque.
- Copiar as ferramentas de captura do scratchpad da sessão (`/private/tmp/claude-501/-Users-kaique-projetos-pessoal-Flow4Tech-Flow4Food/336aeb35-c590-4879-b7a6-47766909852f/scratchpad/{tools,capturas/*.sh,capturas/compose.f4visual.yml}`) para `visual-F4-0175/ferramentas/`; abaixo, `T` = essa pasta. O scratchpad é temporário.
- ADR-022 (densidade web, janelas) e `DESIGN.md` conforme a seção 8; subir `bundle-budget.json` aprovado.
- Aceite: capturas antes e depois idênticas; testes verdes; CSS dentro de +-100 B.

### 1.2 Design system (F4-0177)
- Arquivos: `DS/**` (seção 4) e testes.
- Densidade: tipografia web a partir de 500px; alturas web em `(min-width:500px) and (pointer:fine)`, no `:root` (folhas saem em portal). Toque mantém 44/52.
- Atualizar `BottomSheet.test` (fim da gaveta), `tokens.test` (cobrir todos os `var(--f4-*)`, teclas 62px).
- Aceite: pares 17, 23, 29, 76, 87 (folhas e janelas); `foco-das-camadas`; axe nos dois temas.

### 1.3 Casca (F4-0178)
- Arquivos: `Shell.tsx`, `Shell.test.tsx`, `router.tsx`, `shell/**`, `F/fila/**`, novo `F/mais/**`; e, só para trocar o título antigo por `PageHeader`, as páginas de cada feature.
- Menu 264/200/72 fundo `bg`, grupos, itens 36px, contagem e ponto de paradas em Comandas (de `/comandas`), organização com troca de unidade (`/unidades`, `/sessao/unidade-ativa`), usuário no rodapé com Sair (sem papel: não vem da API).
- Barra de 59px: recolher, data e "caixa aberto desde", tema. Sem sino. A busca entra no 3.6.
- Migalhas e título por rota (`staticData`); some o h1 "Salão".
- Celular: título por tela sem borda, unidade clicável, abas 52px com ícone 24, "Mais"; comanda em tela cheia sem casca; coluna flex para a barra fixa ficar sempre no pé; corrigir os `calc()` de 56px.
- Um só aviso âmbar de sem conexão.
- Já declarar no `router.tsx` os parâmetros de aba de caixa e cardápio (a onda 3 não toca no router).
- Aceite: 10, 16, 20, 48, 75 e o trilho; `shell`, `offline`; atualizar o título esperado nos e2e.

## 6. Onda 2: telas em paralelo (arquivos disjuntos)

Cada pacote usa o próprio CSS, para de usar classes de `legado.css` e cuida dos testes `*.test.tsx` da pasta.

| Pacote | Arquivos | Entrega | e2e | Capturas |
|---|---|---|---|---|
| 2.1 Comandas (F4-0179), relatório comandas-lista | `F/comandas/{ComandasPage,NovaComandaSheet}.tsx`, `lista.ts`, `tipos.ts`, `lista*.css`, novo `comandas/web/**`, `F/central/**`, `router.tsx` | Tela única no computador (cabeçalho, 4 cartões, segmentado, chips, ordenar, grade, tabela com menu, fixar), `/gestao/comandas` redireciona; filtros no botão "Filtros"; Estornar sai do cartão e vai ao menu; celular: linha, chips, estados, barra, teclado e nome; janela de nova comanda | `lista-de-comandas`, `central-comandas`, `comandas`, `atalho-estorno` | 10-19, 80-82 |
| 2.2 Comanda (F4-0180), comanda-detalhe 3.1-3.11, 3.24 | `ComandaPage.tsx`, `comanda/{Cabecalho,Itens,Rodada,Barra,Estados}.tsx`, `Dividido.tsx`, `Picker`, `UltimaVezCard`, `ItemSheet`, `Folhas`, nova `QuantidadeSheet`, `atalhos.ts`, `rodada.ts`, `repetir.ts`, `cardapio.ts`, `opcoes.ts`, `fluxo.ts`, `consultas.ts`, `dadosDaComanda.ts`, `comanda.css`, `comanda-barra.css`, `picker.css`, `dividido.css` | Janela 1120x780 em duas colunas, cabeçalho, itens, cartão "Para enviar", grade de produtos, `×N`, barra do celular. Corrigir: "Conta fechada" derrubada (guardas de recibo e `!comanda`), barra sem fundo, três rolagens, Pré-conta e Fechar conta no fim do cardápio. `AbaConta` como encaixe | `lancamento`, `opcoes`, `rapido`, `salao-*`, `foco-das-camadas`, `promocao-na-comanda` | 20-27, 29, 30, 48 |
| 2.3 Mesas e Reservas (F4-0181), caixa-mesas-reservas 3-4 | `F/mesas/**`, `F/reservas/**` | Indicadores, filtros, mapa em cartões, painel lateral no computador, mudar de mesa no mapa; reservas com cabeçalho, cartões, tabela, janela `md`; celular em cartões | `mesas`, `reservas` | 50-53, 111, 101-104 |
| 2.4 Caixa (F4-0182), 2.1-2.7, 2.11-2.13 | `F/caixa/**` | Cabeçalho com ações, 4 indicadores, 2 colunas, formas de pagamento (só dados existentes), movimentos em tabela, comandas esperando, banner de pendências, estado fechado, janelas | `caixa`, `caixa-completo` | 60-68, 112 |
| 2.5 Cardápio (F4-0183), cardapio 3.1, 3.2, 3.4, 3.5 | `F/cardapio/**` | Tabela, cartões calculáveis, filtros, paginação no cliente, janela do produto com o preço atual, importação, vazio | `cardapio`, `importar-cardapio` | 70-74 |
| 2.6 Usuários e Perfis (F4-0184), 3.6, 3.7 (perfil), 3.9, 3.10 | `F/usuarios/**` | Tabela com avatar, ficha em janela, perfis em cartões, matriz | `usuarios`, `perfis` | 75-78 |
| 2.7 Clientes (F4-0185), clientes 4-7 | `F/clientes/**` | Lista, Fiado, ficha 820x760 com abas, cartões, diálogos | `clientes`, `fiado` | 85-95 |
| 2.8 Promoções (F4-0186), clientes 8-9 | `F/promocoes/**` | Cartões, filtros, tabela, editor 1040px em 2 colunas com `ProductPicker` e resumo | `promocoes` | 96-100 |
| 2.9 Entrada e Agenda (F4-0187), cardapio 3.11-3.14 | `F/entrar/**`, `F/conta/**`, `F/agenda/**` | Cartão de entrada, escolha de unidade com opções, agenda em cartões e janelas | `entrar`, `agenda-funcionamento` | 01-06, 84 |
| 2.10 Resumo da comanda (F4-0188), opcional | `backend/src/Comandas/**`, `Api/ComandasEndpoints.cs`, `openapi.json`, `schema.ts`, testes | Contagem de itens e último item no resumo | integração e isolamento | nenhuma |

Atenção: `ReservasPage`, mesas e `NovaComandaSheet` se cruzam por testes de reserva (critério C8 em `reservas.spec`); 2.1 mantém os nomes acessíveis. Em `atalho-estorno`, 2.4 mantém o nome do botão de estorno no caixa.

## 7. Onda 3 (depois da 2.2 integrada) e onda 4

| Pacote | Arquivos | Entrega | e2e | Capturas |
|---|---|---|---|---|
| 3.1 Conta (F4-0189), comanda 3.15-3.17 | `F/comandas/conta/**`, `FecharConta`, `DividirSheet`, `DescontoSheet`, `EstornoSheet`, `EstornoAtalho`, `PreContaSheet`, `ComprovanteView`, `recebimento*.css`, `conta-base.css`, `comprovante.*` | Aba Conta em cupom com 3 passos, rodapé, folha do celular de um toque (comportamento atual preservado), cupom, estorno e desconto no padrão | `fechamento`, `recebimento`, `desconto`, `preconta`, `atalho-estorno` | 31, 32, 36, 37, 44-47, 49, 83, 110, 113 |
| 3.2 Ações da comanda (F4-0190), comanda 3.12-3.14, 3.23 | `EdicaoSheets`, `MovimentoSheets`, `Folhas`, `movimento*.css`, `comanda-acoes.css`, `comanda/{MenuDaComanda,Cliente,Historico}.tsx` | Menu flutuante, renomear no título, cancelar inline e lista de opções, histórico em linha do tempo, vincular cliente, movimentos em janela | `edicao`, `movimento` | 28, 33-35, 38-43 |
| 3.3 Caixa: abas (F4-0191) | `F/caixa/**` | Turnos, Aprovações, detalhe do turno (sem Dia operacional) | `caixa-completo` | 65-68, 112 |
| 3.4 Cardápio: funções (F4-0192) | `F/cardapio/**` | Novo produto, aba Categorias, dados e opções do produto, preço da unidade | `cardapio` | 70, 71 |
| 3.5 Usuários: funções (F4-0193) | `F/usuarios/**` | Redefinir acesso, sessões, permissões extras | `usuarios` | 76 |
| 3.6 Busca e cartão (F4-0194) | novo `F/busca/**`, `Shell.tsx`, `shell/**`, `comandas/web/**` | Ctrl+K (telas e comandas abertas), itens e último item no cartão e na tabela | `salao-computador`, `central-comandas` | 10, 81 |

3.3 a 3.6 acrescentam funções com rota existente e só entram com a decisão 8. Na onda 3, `Folhas.tsx` passa da 2.2 para a 3.2, que também é dona de `comanda-acoes.css`; 3.1 e 3.2 não dividem arquivo.

**Onda 4, fechamento (F4-0195), um agente:** apagar `legado.css` e classes mortas; recapturar tudo (`T/recapture.sh`, atualizando os caminhos); cobrir telas em `acessibilidade.spec` e `salao-quatro-resolucoes`; conferir tablet 820 e escuro (pouco auditados); limites finais do orçamento; `DESIGN.md`; lista do que restou por falta de backend. Vigiar o limite de 30 min do job de e2e (capturas seguem atrás de `CAPTURAS=1`).

## 8. Decisões do dono (recomendação entre parênteses)

1. Orçamento: CSS 20 kB, entrada 150 kB, total 310 kB, recalibrar no fim (aprovar; bloqueia a onda 1).
2. Computador com 14px e controles de 30 a 34px, contra 16px e 44/52 do `DESIGN.md` (seguir o protótipo com mouse; toque mantém 44/52).
3. Formato: chip raio 14, aba sublinhada, selo sem pílula, tabelas e cartões, sombras em janelas (seguir o protótipo e atualizar o `DESIGN.md`).
4. Janelas: comanda no computador em janela 1120x780; formulários em janela central de 500px para cima. No tablet o ADR-019 fixou painel de 420px (manter o painel no tablet, só com comanda aberta e sobreposto abaixo de 1000; hoje ele esmaga a lista).
5. Unir `/salao` e Central; filtros atuais dentro do botão "Filtros" (aprovar).
6. Menu: grupos, "Usuários", "Perfis e permissões"; Reservas e Horário de funcionamento, que não são itens no protótipo (manter como itens, em Operação e Administração).
7. Abas do celular (Comandas, Mesas, Caixa, Mais; Cardápio, Pessoas e Sair em "Mais"; sem Agora, Calendário e Avisos).
8. Escopo da onda 3 e do backend 2.10 (fazer 3.1 e 3.2 como visual; aprovar 3.3 a 3.6 e 2.10 como funções; convite, aceite, recuperação de senha e Google ficam para ticket próprio, sem tela de referência completa).
9. Onde o protótipo muda o comportamento: mesa livre exige "Abrir comanda"; troca só para mesa livre; mesa ocupada abre a existente; fechar conta exige "Fechar comanda"; Enter envia sem folha; repetir rodada sem prévia; "Ligada" sai do editor de promoção (manter o atual em todos, exceto Enter envia no computador, já previsto no teclado do `DESIGN.md`).
10. Bolinha "+" flutuante do web (existe no protótipo, distinta da bolinha de configuração) (não incluir: duplica "Nova comanda" e cobre botões dos cartões).

## 9. Conferido nesta consolidação e o que falta no backend

- Confirmado em código ou imagem: protótipo abre a comanda em janela (captura 20; o `DESIGN.md` está desatualizado ao falar em painel com `open=3`); defeito "Conta fechada" (`ComandaPage.tsx` 747 e 782, por leitura); `.comanda-barra` sem fundo; `activeOptions.exact` deixa a comanda sem aba ativa; `--f4-surface-sunken` indefinido.
- Resolvido entre relatórios: densidade (três propostas de corte) fica como no 1.2; "bolinha +" é do template do app web (decisão 10); um único componente de janela.
- Sem dado ou rota (omitir): notificações, abas Agora e Calendário, papel da pessoa na sessão, nome do turno, estado de cozinha, reserva como comanda; caixa (número, nomes, recebimentos no turno, dia operacional); cardápio (descrição, foto, ficha técnica, margem, preço de todas as unidades); comanda (autor e hora do item, devolver taxa, alterar desconto); clientes (visitas, gasto, etiquetas, duplicados, vencimento do fiado); usuários e perfis (último acesso, criar ou desativar, histórico); agenda (herança e regras); várias unidades na promoção; leitura de auditoria.

## 10. Decisões do dono (2026-11-29), valem sobre a seção 8

- Orçamento aprovado: CSS 20 kB, JS de entrada 150 kB, JS total 310 kB (gzip), recalibrados no fim (F4-0195).
- 2026-12-01: CSS sobe para 22 kB nas ondas 3 e 4, até a recalibração da F4-0195.
- Visual: seguir o protótipo (decisões 2 a 7, 9 mantendo o comportamento atual, 10 sem a bolinha "+"). Tablet mantém o painel de 420px.
- Escopo: só visual agora (ondas 1, 2.1 a 2.9, 3.1, 3.2 e 4). 2.10 e 3.3 a 3.6 adiados (F4-0188, F4-0191 a F4-0194).
- Git: commit local em `dev-v2`, um por pacote, sem push.
