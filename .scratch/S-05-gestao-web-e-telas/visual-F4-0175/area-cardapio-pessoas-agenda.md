# F4-0175: auditoria visual, área "cardápio, pessoas, agenda e entrada"

Referência única: `.scratch/S-00-novo-sistema/prototipos/index.html` (as linhas citadas são deste arquivo).
App: bundle de produção da branch `dev-v2` (capturas em `.../scratchpad/capturas`, estados extras do protótipo em `.../scratchpad/capturas/area-cpa`, script `.../scratchpad/tools/area-cpa-proto.mjs`).
Medidas do protótipo tiradas do DOM em 1440x900; medidas do app tiradas do CSS e das capturas.
Caminhos do app relativos a `frontend/`. Nenhum código de produto foi alterado.

Legenda: **[V]** só front (visual ou usa rota que já existe); **[B]** precisa de dado ou rota que o backend não tem; **[D]** decisão do dono.

## 1. Resumo

O usuário tem razão: nenhuma tela desta área está igual. A causa não é detalhe de cor (os tokens de cor batem com o protótipo); são quatro causas estruturais:

1. **O app desenha o computador com o "sabor celular".** O protótipo tem dois sabores (`--fl-*`, l. 152-169). Na web: botão 34px/14px/500, botão pequeno 30px/13px, campo 34px com borda `--line`, chip 30px, corpo 14px/1.45, título de página 28px. No app, em qualquer largura: botão 44px (primário 52px) 17px/600, campo 48px 16px com borda `--f4-border-strong`, chip 44px pílula, corpo 16px, título de tela 20px (`design-system/src/styles.css`, `.f4-btn`, `.f4-input`, `.f4-chip`; `app/src/app.css` `.app-empty-title`).
2. **Faltam componentes de gestão no design system:** cabeçalho de página, cartão de indicador, tabela, paginação, controle segmentado, abas sublinhadas, select, checkbox/radio, janela de ficha, modal de formulário, avatar, etiqueta, estado vazio, barra de salvar. As telas de gestão reaproveitam a lista de celular.
3. **As telas de gestão são listas de celular esticadas** a 1150px: linhas de 100-112px contra linhas de tabela de 60px.
4. **Faltam funções que o protótipo mostra**, várias já com rota no backend (criar produto, categorias, opções, ficha da pessoa, convite, sessões, redefinir acesso, esqueci a senha, Google).

## 2. Diferenças com o `docs/design/DESIGN.md` (ele registra; o protótipo manda)

| Tema | DESIGN.md registra | Protótipo web mostra |
|---|---|---|
| Alvo | primeira fatia é celular; "1440x900 web management, not used by the first slice" | web completa (l. 851-2111) |
| Escala | base 16px; 0.8125/0.875/1/1.0625/1.25/1.5/2 | corpo 14px (l. 857), h1 28px (l. 927), valor 32px (l. 935), rótulo 12px (l. 221) |
| Toque | mínimo 44px, primário 52px | botão 34px, campo 34px, chip 30px (l. 153-159). Manter 44/52 só na faixa celular |
| Sombra | "none on content" | cartão de login com `0 8px 28px` 8% (l. 2517); janelas `0 16px 48px` 28% (l. 1640, 1678) |
| Entrada, troca de senha, unidade | "No reference... authorial mode" | existe entrada (`#entry`, l. 2493-2532, 9810-9840) e seletor de unidade (l. 3413, 8931). Troca de senha e conta sem unidade realmente não existem |
| Separação | "cards only for suggestion and totals; 1px dividers for lists" | na web, tabela dentro de cartão (`.card.acc-card`), indicadores em cartões, seções em cartões |

Recomendação: registrar no DESIGN.md uma seção "densidade web" derivada de `--fl-*` antes de mexer nas telas.

## 3. Por tela

### 3.1 Cardápio, produtos (capturas 70; protótipo `cdProdsHtml` l. 4128, `cdRows` l. 4114)

Alto.

| Bloco | Protótipo | App | Correção |
|---|---|---|---|
| Cabeçalho | trilha "Operação > Cardápio"; h1 28px/600/-0.025em; frase "Unidade X: preço e disponibilidade seguem a unidade; o resto é da organização."; "Novo produto" primário à direita (`.head`, l. 926-929) | h1 "Salão" na barra e h2 20px "Cardápio"; frase própria; sem ação | `PageHeader` [V]; "Novo produto" usa `POST /cardapio/produtos` [V] |
| Abas | "Produtos / Categorias" sublinhadas, 42px, 14px/600, traço 3px `--brand` (`.tabs`, l. 207-210, 1654-1655) | não existe | variante `underline` de `Tabs` [V] |
| Indicadores | 4 cartões, gap 12, padding 16/18/14, raio 16, rótulo 13px, valor 32px/600, nota 12px (l. 932-937) | não existe | Ativos e Acabou calculáveis [V]; "Promoções ativas agora" é a alternativa do próprio protótipo para o 4º cartão [V]; "Sem ficha técnica" e "Margem média" [B] |
| Barra de filtros | busca 34px de até 360px com lupa; chips Todos/Disponíveis/Acabou/Inativos/Sem ficha com contagem; select de categoria; select de ordem (l. 4136-4139) | busca 48px de 1128px, sem chips nem selects | `.comandas-busca` com largura máxima, `Chip count`, `Select` [V]; chip "Sem ficha" [B] |
| "Importar por planilha" | não existe no protótipo | botão grande acima da busca | botão secundário nas ações do cabeçalho, ao lado de "Novo produto" [V] |
| Lista | tabela em cartão: Produto (selo 34px raio 12 `--brand-soft` com 2 letras, nome 600, "cód. N"), Categoria (sub + pai 12px), Preço à direita (promoção riscada embaixo), Situação (marcador + palavra), Pode produzir, Margem, botão "Acabou"/"Voltou". Linha 60px, th 40px 13px/500 muted, padding lateral 14 (22 na 1ª), (`.acc-u` l. 1562-1564, `.cd-th` l. 1946) | grupos por categoria com título e divisória; linha de ~112px; dois switches e botão "Preço" por linha | `DataTable`; categoria vira coluna; "Preço" e "Ativo" saem da linha (abrem na janela do produto); na linha fica só "Acabou/Voltou" (`btn--sm`, ghost quando disponível) [V]. Colunas "Pode produzir" e "Margem" [B]; detalhe "500 ml" [B] |
| Rodapé | paginação "Mostrando 1 a 25 de 40", por página, Anterior/números/Próxima (`.acc-pgb` l. 4107) | sem paginação | `Pagination` no cliente [V] |

Arquivos: `app/src/features/cardapio/CardapioPage.tsx`, `cardapio.css`.

### 3.2 Cardápio, janela do produto (71; `cdOpen`/`cdDlg` l. 4156-4172, `cdPBody` l. 4185)

Alto. O protótipo abre uma **janela central 820x760** (raio 16, borda `--line-strong`) com: cabeçalho (selo 44px, h2 22px, "Categoria > Sub · cód. · situação", "Fechar Esc"), abas Produto / Opções / Ficha técnica / Histórico, corpo fundo `--bg` (padding 20/24/28, gap 18) com seções em cartão (padding 16/18): dados em 2 colunas, Preço (campo "R$" 110px), Onde vende, Produto ativo; barra "Alterações não salvas · Descartar · Salvar" (`.cd-sb`, l. 1950) só quando há mudança.
O app abre um **painel lateral de 420px** só de preço (`FolhaDePreco.tsx`), com campos 48px e rodapé de dois botões grandes.

- [V] Janela `RecordDialog`, aba Produto (nome, categoria, código, preço, ativo, promoção atual) via `PUT /cardapio/produtos/{id}`; aba Opções via `/cardapio/grupos-opcao` e `/cardapio/produtos/{id}/grupos-opcao`; preço da unidade ativa via `PUT|DELETE /cardapio/produtos/{id}/preco-unidade` (hoje o app só avisa que existe).
- [B] Detalhe, praça, foto, descrição; preço/situação de todas as unidades e "Não vende aqui"; Ficha técnica, custo, margem; Histórico (sem rota de leitura de auditoria); motivo obrigatório na troca de preço; limite de variação de preço.
- [D] O app tem preço promocional por produto com início e fim; o protótipo não tem isso na janela (promoção vive na tela Promoções). Manter como seção da aba Produto ou remover.

### 3.3 Cardápio, categorias (`cdCatsHtml` l. 4144; captura `area-cpa/proto-cardapio-categorias.png`)

Tela ausente no app. Médio. Aba "Categorias": tabela Nome (categoria em 600 com etiqueta; subcategoria recuada 44px), Produtos, Situação, ações "Nova subcategoria / Renomear / Desativar"; "Nova categoria" no cabeçalho; modal de 440px. Rotas existem (`GET|POST /cardapio/categorias`, `PUT /cardapio/categorias/{id}`) [V]. Observação: na captura do protótipo as três ações quebram em coluna (defeito do protótipo); desenhar em uma linha.

### 3.4 Importação (72, 73)

Sem contrapartida no protótipo; deve usar as mesmas peças. Médio. Arquivos `ImportarPage.tsx`, `importacao.css`.
- `‹ Cardápio` é um link sem estilo (azul padrão do navegador, fora do token): `.imp-voltar a` não define cor. Trocar pela trilha.
- `.imp-acoes > .f4-btn { flex: 1 1 12rem }` estica cada botão a ~560px. Na web, largura natural, à direita do cabeçalho.
- h2 20px -> h1 28px do `PageHeader`.
- Contagens e erros em listas soltas (`ul` com marcador redondo) -> cartão com tabela (Linha, Coluna, Problema).
- A classe `imp-previa` não tem nenhuma regra CSS. [V] tudo.

### 3.5 Cardápio vazio (74)

Médio. App: parágrafo cinza. Protótipo: `.empty` (l. 272: borda tracejada `--line-strong`, raio 16, padding 56/24, centrado, fundo cartão; h3 20px/600, l. 1044) com botão. Criar `EmptyState`, com "Novo produto" e "Importar por planilha". Mesmo componente para busca sem resultado ("Nenhum produto encontrado" + "Limpar filtros", l. 4116). [V]

### 3.6 Pessoas / Usuários (75; `accUsersHtml` l. 2997, `accRows` l. 2990)

Alto.
- Nome: protótipo "Usuários" (grupo "Administração"), app "Pessoas" em `/salao/pessoas` (`router.tsx`). [D] (recomendo "Usuários", como o protótipo).
- Cabeçalho: "Quem acessa o sistema e o que cada pessoa pode fazer." + "Convidar pessoa". O app tem um link solto "Perfis e permissões" que não existe no protótipo (remover; o menu já leva).
- Indicadores: Usuários no plano [B], Convites pendentes [B: não há `GET /convites`], Contas operacionais [V], Sessões ativas [V: `GET /sessoes/todas`, só com a permissão].
- Filtros: busca 360px, chips Todos/Ativos/Pendentes/Desativados, select de perfil, select de tipo de conta. [V] (Pendentes [B]).
- Tabela: avatar 34px com iniciais; nome 600 + etiquetas "Dono"/"Você" (`.acc-tag`, l. 1579: 11px/600, pílula com borda); linha 2 "usuario · usuário e senha"; Perfil (nome 600 + unidades 12px); Situação (marcador + "Ativo"); Último acesso à direita [B]; chevron 22px `--faint`. Linha 60px.
- App: linhas de ~101px sem avatar; o **perfil aparece como selo de status** (`ToneBadge` com quadrado, "Dono" em verde), o que o protótipo reserva para situação.
- E-mail da conta não vem em `ContaDaListaDto` [B].

Arquivos `app/src/features/usuarios/PessoasPage.tsx`, `usuarios.css`.

### 3.7 Ficha da pessoa (76; `accDrawer` l. 3024, `accUserTab` l. 3036)

Alto. Protótipo: janela 820x760; avatar 40px, nome 22px, "Perfil · usuário X · situação"; ações "Redefinir acesso", "Deslogar de tudo", "Desativar" (perigo); abas Acesso / Permissões / Onde entrou / Avisos / Histórico; cartões "Perfil" (select + descrição + link), "Onde pode atuar" (radio + checkboxes), "Permissões extras" (select, Liberar/Bloquear, motivo, Adicionar).
App: painel lateral com 3 chips de perfil, "N ações permitidas" por perfil e "Pronto".
- [V] janela; Redefinir acesso (`POST /contas/{id}/redefinir-acesso`, mostrar a senha temporária uma vez, modelo `accReveal`); Onde entrou e Deslogar de tudo (`/sessoes/todas` filtrado por `contaId` + `/sessoes/{id}/revogar`); Permissões (matriz + `GET /contas/{id}/perfis`, com busca e segmentado Todas/Pode/Não pode, `accSim` l. 3067); Permissões extras (`PUT /contas/{id}/overrides`).
- [B] Desativar/reativar; mudar unidades; motivo nas mudanças; Avisos; Histórico; descrição do perfil.
- [D] O app permite vários perfis por pessoa; o protótipo, um. Manter múltiplos como lista de checkboxes no cartão "Perfil".

### 3.8 Convidar pessoa (`accInvite` l. 3269; `area-cpa/proto-usuarios-convidar.png`)

Ausente. Médio. Modal 440px (`dialog#amod`, l. 1678-1695): tipo de conta (radio), Nome, E-mail, Perfil, Escopo, Cancelar / Criar acesso. Convite por e-mail: `POST /convites` existe [V], mas não há tela de aceite (`/convites/aceitar` existe, sem tela no app e sem referência no protótipo). Conta "só usuário e senha" [B].

### 3.9 Perfis, por perfil (77; `accProfilesHtml` l. 3124, `accProfDetail` l. 3097; CSS l. 1587-1626)

Alto. A divisão 300px + detalhe já existe (`perfis.css`, acima de 1100px); o resto diverge.

| Peça | Protótipo | App | Correção |
|---|---|---|---|
| Visão | segmentado: borda `--line-strong` raio 14, padding 2, botões 28px raio 12, ativo `--brand` (l. 202-204) | dois chips pílula 44px | `SegmentedControl` [V] |
| Lista | cartão padding 8; itens 59px: avatar 28px, nome 600, "N pessoas · N permissões" 12px, etiqueta "Personalizado"; ativo `--brand-soft` + borda 40% brand (l. 1587-1593) | botões soltos com borda 44px, sem meta | contagens via `/contas` + matriz [V] |
| Detalhe | cartão padding 20, gap 14; h2 22px + etiqueta "Padrão"; descrição; "27 de 208 permissões · 4 pessoas usam"; "Duplicar" | sem cartão; h3 20px; "Personalizado · 19 de 82" | [V]; descrição [B]; Novo perfil, Duplicar, Renomear, Excluir [B] |
| Aviso | faixa `--brand-soft` borda 45% brand, 42px, cadeado | `Notice` | variante com ícone [V] |
| Busca | 34px/360px + chip "Só as concedidas" na mesma linha | busca 48px e chip em linhas separadas | [V] |
| Grupos | cada grupo é um cartão (borda, raio 14, summary 42px padding 11/14, chevron em CSS, "11 de 25" à direita 13px muted, gap 8) (l. 1600-1608) | `details` com triângulo nativo, "Comandas · 11 de 23" 16px/700, só linha inferior | `.perfis-grupo` [V] |
| Permissão | checkbox 20px raio 6 próprio; rótulo 14px + código 11.5px mono; à direita etiquetas "Auditada"/"Restrita" e limite inline 84x30 com sufixo | checkbox nativo; limites viram `TextField` de largura total abaixo | [V]; marca "Auditada" [B] |
| Salvar | barra fixa em cartão com sombra para cima: "N alterações / Afeta N pessoas", motivo obrigatório, Salvar, Descartar (l. 1618-1620) | faixa simples sem cartão | [V]; motivo [B] |
| Alterações do perfil | lista de histórico | não há | [B] |

Arquivos `PerfisPage.tsx`, `EditorDePerfil.tsx`, `perfis.css`.

### 3.10 Matriz comparativa (78; `accMatrix` l. 3118; CSS l. 1627-1638)

Médio/alto.
- Protótipo: busca 360px + legenda 13px na mesma linha; tabela dentro de cartão raio 16 com rolagem `max-height: calc(100vh - 330px)`; th 38px 13px/500 muted; 1ª coluna fixa min 300px fundo cartão; colunas centradas min 92px; linha de grupo fundo `--bg` 600; rótulo 14px/400; código 11.5px mono; linha ~44px; "–" apagado.
- App: busca de 1128px; legenda 16px em parágrafo; sem cartão; células à esquerda; linhas ~69px; rótulo e código em negrito (herdam `th scope="row"`); código cai na fonte mono padrão do navegador (Courier) em 14px.
- Correção em `perfis.css`: `.perfis-matriz tbody th[scope=row]{font-weight:400}`; `.perfis-matriz code{font-family:ui-monospace,SFMono-Regular,Menlo,monospace;font-size:.71875rem;font-weight:400}`; `td, thead th:not(:first-child){text-align:center;min-width:92px}`; cartão em volta; padding 6/14; 1ª coluna com `--f4-surface`.
- Não copiar `--faint` no código: contraste 2,9:1 reprovaria o axe do CI; usar `--f4-ink-muted`.
- "✕ bloqueada" só existe no app (manter). Ordem das colunas: o app mostra "Conta" primeiro; protótipo começa em Dono, Gerente, Caixa, Garçom [V/D].

### 3.11 Agenda (84; Configurações > Unidade > Horário de funcionamento, `cfAgendaHtml` l. 3978; CSS l. 1723-1735, 1914-1915, 1932-1937)

Alto.

| Peça | Protótipo | App | Correção |
|---|---|---|---|
| Lugar | dentro de Configurações, navegação interna 230px (gap 32) | item de menu "Agenda" próprio | [D]: criar a casca de Configurações (só os itens que existem) ou manter a rota e igualar o miolo |
| Título | "Unidade X · Horário de funcionamento" 28px + frase de herança | "Agenda de funcionamento" 20px + fuso | [V] |
| Largura | coluna 858px | `.agenda{max-width:720px}` | tirar o teto [V] |
| Hoje | cartão de uma linha: "Hoje, terça" / "Aberto das..." / "Estender hoje" `btn--sm` | seção com subtítulo, selo, frase e botão 44px | [V] |
| Semana | título 13px/600 maiúsculas muted ls .04em; cartão com linhas de 55px em grade `110px 130px auto 1fr`; dia de hoje em `--brand-soft`; campos 112x34 sem rótulo visível, "às" entre eles; "Horário próprio" | linhas de 112px com rótulos "Abre"/"Fecha" sobre campos 48px | `.agenda-dia` em grade [V]; "Usa o padrão: 17:00 às 02:00" [B] |
| Exceções | cartão: data + motivo em 12px, selo à direita ("Fechado" anel, horário em âmbar), "Remover" ghost, "Nova exceção" abre modal (`cfaExc` l. 4010) | linhas soltas e formulário sempre aberto de largura total | modal [V]; motivo por exceção na lista [B: `ExcecaoDto` não traz motivo] |
| Fora do horário | cartão: o que acontece, tolerância, liberar com permissão | não existe | [B] |
| Salvar | salva ao mudar (com histórico) | "Salvar semana" | [D]; se ficar, botão no rodapé do cartão |
| "Estender hoje" | abre o modal | formulário inline | modal [V] |

Arquivos `app/src/features/agenda/AgendaPage.tsx`, `agenda.css`. O comentário do app cita `ctab=op`; o id real da aba no protótipo é `agenda` (l. 3347).

### 3.12 Entrar (01, 02, 03; `renderEntry` l. 9810; CSS l. 2493-2532)

Alto (é a primeira tela). O protótipo **tem** entrada. Os botões saem cinza na captura porque o CSS `.btn` não é injetado fora dos iframes: é defeito dele; a intenção é `.btn--primary` + `.en__go`.

| Peça | Protótipo | App |
|---|---|---|
| Container | `.en__wrap--login` max 520px, padding 40/28/48 | `.entry-shell` max 480, padding 24/16 |
| Cartão | `.en__lc`: padding 26, borda `--line-strong`, raio 16, sombra `0 8px 28px` 8% | sem cartão |
| Identidade | avatar 44px `--brand` + título 17px/700 + subtítulo 13px muted | texto "Flow4Tech Salão" 14px muted + h1 24px |
| Rótulo | 13px/600, margem 12/0/2 | 14px/500 |
| Campo | 46px, borda 2px `--line-strong`, raio 12, fundo `--bg`, 15px/500; foco só borda brand | 48px, borda 1px, raio 14, fundo cartão, anel 3px |
| Botão | 50px, 16px/700, margem 16 | 52px, 17px/600 |
| Google | divisor "ou" + botão secundário | ausente (rota `/login/google` existe) |
| Esqueci a senha | link central 13px/600 sublinhado | ausente (rotas `/recuperacao/solicitar` e `/redefinir` existem; faltam as telas) |
| Rodapé | caixa de ajuda 12px, fundo `--bg`, raio 10, padding 10/12 | frase acima do formulário |

- [V] cartão, medidas, rodapé de ajuda. Google (só se houver provedor; a rota responde 404 sem ele) e "Esqueci minha senha" [V, exigem tela de redefinição].
- Não copiar: "Entrando como Dono", chips "Quem está entrando?" (listaria usuários sem login), tela "Entrar como..." (demonstração).
- O código da organização não existe no protótipo: manter, no mesmo estilo de campo [D].
- Erro, bloqueio e captcha não existem no protótipo: `Notice` dentro do cartão.
- Manter o anel de foco visível (acessibilidade).

Arquivos `app/src/Shell.tsx` (`EntryShell`), `app.css` (`.entry-*`), `features/entrar/EntrarPage.tsx`.

### 3.13 Trocar senha (04) e conta sem unidade (06)

Sem contrapartida (só a frase de primeiro acesso). Aplicar o mesmo cartão de entrada; "Sair" como link, não como segundo botão largo. Médio/baixo. [V]

### 3.14 Escolha de unidade (05; web `.cx-pop` l. 1707-1718 e 3413; celular `unitSheet` l. 8931)

Médio.
- App: tela cheia com botões 56px alinhados à esquerda. Protótipo: opção selecionável. Web: item padding 9/10, raio 14, check 18px brand, nome 600 + detalhe 12px, marcado `--brand-soft`. Celular: `.opt` 52px raio 14 borda `--line` fundo `--bg`; marcada com borda `--ink` dupla, 600 e check à direita.
- Na tela pós-login: cartão de entrada com lista de `.opt`. [V]
- O detalhe "Centro · 14 pessoas" [B: `UnidadeResponse` só tem id e nome].
- **Falta o seletor de unidade na casca** (bloco da organização no topo do menu; no celular, "Bar · Unidade v" sob o título). `POST /sessao/unidade-ativa` existe [V]. Pertence à casca. "Todas as unidades" [B].

### 3.15 Celular (390px)

O protótipo celular não tem Cardápio, Usuários nem Perfis: lista "Cardápio" em "Em breve no celular · Na versão web" e diz "Usuários, perfis e configurações ficam na versão web" (l. 8836, 8881-8889). O app põe "Cardápio" e "Pessoas" na barra inferior. [D] Se ficarem no celular, usar o sabor celular (linhas `.mlist`, chips 44px com ativo `--brand` cheio, folha inferior). A captura web espremida em 390px é referência fraca.

## 4. Por componente (design system e casca)

| Componente | Protótipo (linha) | App | Correção | Grav. |
|---|---|---|---|---|
| Densidade web | `--fl-*` l. 152-169; corpo l. 857 | um sabor só | variáveis de densidade por `data-faixa` computador em `design-system/src/styles.css`; novos tokens 12/22/28/32px | alta |
| Button | l. 179-193: 34px, pad 14, 14/500, borda `--line-strong`, raio 14; `sm` 30px 13px; `ghost` | 44/52px, 17/600; sem `sm` nem `ghost` | `size="sm"`, `variant="ghost"`, densidade web | alta |
| TextField / SearchField | l. 213-224: 34px, pad 10, borda `--line`; rótulo 12/500 muted mb 6 | 48px, borda forte, rótulo 14 ink | densidade web | alta |
| Select / Textarea | l. 213-217, 2950 | não existem | criar | alta |
| Checkbox / Radio | l. 238-245 | nativo com `accent-color` | criar | média |
| Switch | l. 246-252: trilho cheio `--line-strong`, bola 20px `--card` | contorno 2px `--ink-muted`, bola 16px cinza | ajustar `.f4-switch-*` (conferir contraste do trilho desligado) | média |
| Chip filtro | l. 196-199: 30px, raio 14, borda `--line`, texto muted; ativo cartão + borda forte; celular ativo `--brand` | 44px pílula; ativo `surface-2` + borda accent | ajustar nas duas faixas | alta |
| SegmentedControl | l. 202-204 | não existe | criar | média |
| Tabs | l. 207-210, 1654 | só pílula | variante sublinhada | média |
| DataTable | l. 975-992, 1562-1578 | `.central-tabela` básica | componente: cartão, th 40px, linha 60px, linha clicável, hover `--hover` | alta |
| Pagination | l. 323-324, 4107 | não existe | criar | baixa |
| StatCard | l. 932-937 | não existe | criar (grade 4 colunas, 2 abaixo de 1180) | alta |
| PageHeader + trilha | l. 909-916, 926-929 | h1 "Salão" + h2 20px | componente; a casca deixa de mostrar "Salão" como título | alta |
| RecordDialog | l. 1640-1675 | só `BottomSheet` | variante 820x760 com cabeçalho, abas, corpo, barra de salvar | alta |
| FormDialog | l. 305-308, 1678-1695 | `dialogo`/`janela` do BottomSheet (540px) | larguras 440/600, rodapé à direita | média |
| StatusBadge/ToneBadge | l. 255-264: sem fundo, 13/500, marcador 8px | pílula 28px com fundo suave, marcador 10px | na web, sem fundo | média |
| Avatar / Tag | l. 270-271, 1579-1581, 1946 | não existem | criar | média |
| EmptyState | l. 272-273, 1044-1045 | parágrafo | criar | média |
| Notice | l. 277-283: padding 10/14, raio 14 | raio 16, padding 12/16 | raio `md` | baixa |
| Menu lateral (casca) | l. 866-890: fundo `--sidebar` (=`--bg`), organização no topo, grupos Operação/Gestão/Administração, ativo cartão com borda | fundo branco, marca F4, lista única, ativo azul, "Promoções" com ícone ponto | ver relatório da casca; aqui: grupos, "Usuários", "Perfis e permissões", "Configurações" | alta |

Tokens: todas as variáveis `--f4-*` usadas nos CSS desta área existem. A única indefinida no front é `--f4-surface-sunken` (`app.css:1149`, com alternativa; fora desta área). Não há token com nome para `--sidebar` nem `--hl`; `--brand-soft` corresponde a `--f4-surface-2`.

## 5. Precisa de backend (não resolver só com visual)

- Produto: detalhe, praça, foto, descrição; ficha técnica, custo, margem, "pode produzir"; preço/situação por unidade para todas as unidades; "não vende aqui"; motivo e limite na troca de preço; histórico.
- Usuários: e-mail na lista, último acesso, plano e limite, lista/situação de convites, criar conta operacional, desativar/reativar, mudar unidades da pessoa, preferências de aviso, histórico.
- Perfis: criar, duplicar, renomear, excluir (só há `/perfis/modelos` e `PUT /perfis/{perfil}/regras`), descrição, marca "Auditada", motivo ao salvar, histórico.
- Agenda: horário padrão da unidade com herança, motivo por exceção na leitura, regra fora do horário/tolerância/liberação.
- Unidade: detalhe (local, nº de pessoas), visão "todas as unidades".
- Auditoria: não há rota de leitura para as abas "Histórico".

Onde o dado não existe, **omitir** o bloco ou a coluna; não inventar valor.

## 6. Ordem sugerida para os subagentes

1. Fundação (bloqueia o resto): densidade web e tokens; Button, campos, Chip, Switch, Badge. Atualizar DESIGN.md.
2. Peças novas: PageHeader, StatCard, DataTable, Pagination, SegmentedControl, Tabs sublinhadas, Select, Checkbox/Radio, Avatar/Tag, EmptyState, RecordDialog, FormDialog.
3. Em paralelo, um agente por tela: (a) cardápio lista + vazio + importação; (b) janela do produto + categorias; (c) usuários + ficha + convite; (d) perfis + matriz; (e) agenda; (f) entrada, senha, unidade.
4. Recapturar: `C/preview.sh stop && C/preview.sh build && C/preview.sh start && cd T && node capture.mjs 0 70- 71- 72- 73- 74- 75- 76- 77- 78- 84-` e atualizar `T/screens.mjs` onde rótulos ou papéis mudarem (e os testes e2e correspondentes). Observar o orçamento de bundle e o axe.

Perguntas ao dono: "Pessoas" ou "Usuários"; Cardápio e Pessoas no celular; Agenda dentro de Configurações; salvar a semana ao mudar ou por botão; vários perfis por pessoa; promoção dentro da janela do produto.
