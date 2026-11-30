# F4-0175: auditoria visual, área Clientes e Promoções

Referência única: `.scratch/S-00-novo-sistema/prototipos/index.html` ("P:linha" = linha do arquivo). Capturas 85 a 100 (1440x900 e 390x844, claro) do `manifest.json`, mais capturas novas do protótipo em `<scratchpad>/capturas/proto/cp-*.png` (resumo, dup, fiado-dlg, promo-editor, combo-pontual, priv-fim, novo). Valores do protótipo medidos por `getComputedStyle` no computador. Tema escuro e tablet 500 a 999 não foram comparados.

Legenda: **[V]** só visual/front; **[F]** front com dados que a API já entrega; **[B]** precisa de backend.

## 0. Resumo

Nenhuma tela desta área está igual. A causa principal é uma só: o design system tem apenas o "sabor celular" (fonte 16 px, botões 44/52 px, chips e abas em pílula, campos 48 px, painel lateral) e ele é usado no computador. O protótipo separa os dois sabores (P:127-178, `--fl-*`: padrão = web, `data-flavor=mobile` = celular). Faltam ainda os blocos de página da web: cabeçalho, cartões de número, barra de filtros, tabela em cartão, avatar, janela de ficha, diálogo largo e escolha de produtos.

Fora do escopo desta área, mas visível em todas as capturas (casca): o protótipo tem topo com recolher/busca/data, trilha "Operação › Clientes" / "Gestão › Promoções" (P:913-920), fundo da lateral `--bg`, grupos no menu, ícone coração em Clientes e etiqueta em Promoções. O app mostra "Salão" 24 px, menu branco sem grupos e um ponto como ícone de Promoções (`app/src/Shell.tsx`, `app.css`).

## 1. Divergências entre DESIGN.md e o protótipo (DESIGN.md registra; o dono decide)

| Tema | DESIGN.md registra | Protótipo web mostra |
|---|---|---|
| Escala | base 16 px | corpo 14 px / 1,45 (P:857) |
| Toque | alvo mínimo 44 px, primário 52 px | botão 34 px, pequeno 30 px, chip 30 px, campo 34 px (P:166-172) |
| Pílulas | chips, abas e selos em pílula | abas sublinhadas (P:207-210), selo sem fundo (P:255-264), chip raio 14 (P:196) |
| Listas | divisórias de 1 px em vez de cartões | tabelas dentro de cartão raio 16 (P:267, 1560) e cartões de número |
| Anti-referência | sem faixa de KPI no celular | `.sum` 4 colunas no computador (2 colunas até 1180 px) |
| Painéis | computador abre comanda em painel 420 px | editor e ficha desta área são diálogos centrados |
| Viewports | 1440x900 "não usado na primeira fatia" | é a referência destas telas |

Recomendação: aplicar o sabor web só em `min-width:1000px` (corte já existente, ADR-019); abaixo disso manter o atual. Atenção: os testes de 44 px (`e2e/promocoes.spec.ts:630`, `perfis.spec.ts:466`) estão dentro de `emCadaTela`, que inclui 1440x900 (`capturas.ts:14-19`); precisam passar a valer só abaixo de 1000 px. Registrar a decisão no DESIGN.md antes. Os cortes do protótipo 1180 (`.sum`) e 900 (`.pm-ed`) não estão entre os cortes do app; sugerido usar 1280 e 1000.

## 2. Tokens

Mapa: `--bg`→`--f4-bg`, `--card`→`--f4-surface`, `--line`→`--f4-border`, `--line-strong`→`--f4-border-strong`, `--ink`→`--f4-ink`, `--muted`→`--f4-ink-muted`, `--faint`→`--f4-ink-faint` (só decorativo; o protótipo usa em rodapé e trilha, no app não usar em texto), `--brand`→`--f4-accent`, `--brand-soft`→`--f4-surface-2`, `--hover`→`--f4-hover`, `--open`→`--f4-success`, `--wait`/`--wait-ink`→`--f4-warning`/`--f4-warning-ink`, `--alert`→`--f4-error`, `--paid`→`--f4-info`, raio 12/14/16→`--f4-radius-sm/md/lg`.

- Falta: sombra de diálogo `0 16px 48px rgb(15 23 42 / .28)` (criar `--f4-dialog-shadow`) e tokens de densidade (altura de botão/campo/chip/aba, tamanho de fonte).
- Todos os `var(--f4-*)` usados nos CSS desta área existem. Único token inexistente no app: `--f4-surface-sunken` (`app.css:1149`, outra área, cai no fallback).
- Classe usada sem regra: `clientes-duplicidade` (`FormularioDoCliente.tsx:118`).

## 3. Componentes a criar ou ajustar no design system

| Componente | Protótipo (valores) | App hoje | Correção |
|---|---|---|---|
| Button (web) | h34, px14, 14/500, raio 14, borda line-strong; `sm` h30 px10 13 px; `ghost` sem borda, muted; `danger` texto alert com borda line-strong; hover primário brightness .93 (P:179-188) | primário 52 px, secundário 44, 17/600; danger com borda vermelha; sem `sm`/`ghost` | variantes `size="sm"`, `variant="ghost"`; densidade web >=1000 [V] |
| Chip (web) | h30, px10, 14/500, raio 14, fundo transparente, texto muted, borda line; marcado: fundo card, texto ink, borda line-strong; contagem 13 muted (P:196-199) | 44 px, pílula, marcado azul suave com borda accent e 600 (`styles.css:224-278`) | densidade web [V] |
| Tabs sublinhadas | contêiner `padding:0 16px`, borda inferior 1 px; aba 42 px, px10, 14/600 muted; ativa ink com borda inferior 3 px accent (P:207-210, 1654-1655) | pílulas 44 px (`styles.css:379-422`) | variante `line` em `Tabs.tsx` [V] |
| Selo (ToneBadge web) | sem fundo, gap 7, 13/500, marcador 8 px; ok: círculo verde com texto ink; atenção: quadrado âmbar; alerta: losango; encerrado: anel vazado (P:255-264) | pílula com fundo, 600, marcador 10 px; atenção é triângulo; neutro é quadrado cheio | variante `plain` e formas iguais (afeta outras áreas) [V] |
| Field / MoneyField (web) | rótulo 12/500 muted mb6; campo h34, px10, 14 px, borda line, raio 14; área mínimo 88 (P:213-223) | rótulo 14/500 ink; campo 48 px, borda strong, mb16 | densidade web [V] |
| SearchField (web) | h34, ícone 15 px, gap 8, largura `flex:1 1 260px; max 360px` (P:217-220, 1557) | 48 px, largura total, padding-left 48 | densidade web e limite de largura [V] |
| Select (novo) | h34, min 150, raio 14 (P:1558) | não existe; `select` solto em `movimento.css:154` | criar `Select` [V] |
| Switch (web) | trilho 44x26 preenchido `line-strong`, botão 20 px card (P:246-252) | trilho vazado com borda 2 px, botão 16 px | alinhar; linha com título 14/700, descrição 13 muted, controle à direita [V] |
| Radio, Checkbox, RadioCard (novo) | radio 20 px, marcado borda 6 px accent; cartão `.pm-opt` p12, borda strong, raio 14, marcado borda accent + brand-soft (P:238-245, 1922-1924) | chips | criar [V] |
| PageHeader (novo) | h1 28/600/1,15, tracking -.025em; p muted mt4; ações à direita, alinhadas ao fim, gap 8 (P:930-933); conteúdo com padding 24 28 40 e gap 20 (P:929) | `h2` 20 px (`central.css:2`, `app.css:138`), descrição 16 px | criar `PageHeader` [V] |
| StatGrid / StatCard (novo) | grade 4 colunas gap 12 (2 até 1180); cartão p16 18 14, raio 16; rótulo 13 muted; valor 32/600/1,1 mt6; nota 12 muted mt4; variante 24 px dentro da ficha (P:938-943, 1978) | não existe (`dl.caixa-valores`) | criar [V] |
| Toolbar (novo) | flex, gap 10, quebra linha, espaçador (P:1555-1559) | blocos empilhados `div-modos` | criar [V] |
| DataTable (novo) | cartão raio 16 `overflow:hidden`; th 40 px, 13/500 muted, px14, sem fundo; td 60 px, p6 14, 14 px; 1ª coluna pl22; última 44 px pr18; hover `--hover`; nome 700, sublinha 12 muted; linha desligada em muted; chevron "›" 22 px (P:986-990, 1560-1578) | `central-tabela` sem cartão, p12, 16 px, th em negrito; classes de cardápio em Promoções | criar `DataTable` [V] |
| Avatar de iniciais (novo) | 34 px raio 12, brand-soft/brand, 12/700; grande 44 px 14 px (P:1946-1947) | não existe | criar [F] |
| Tag (novo) | p1 8, borda strong, pílula, 11/600 muted (P:1579) | não existe | criar quando houver etiquetas [B] |
| Dialog (novo ou `BottomSheet` com tamanhos) | centrado; larguras 440 / 600 / 1040; raio 16, borda strong, sombra; cabeçalho p20 22 6, h2 19/600; corpo p10 22 4; rodapé p14 22 20 à direita, sem linha, botões de largura automática (P:1678-1688) | `janela` fixa 540 a 13vh; rodapé com linha e botões esticados `flex:1` (`styles.css:471-545`) | prop `largura: "sm"\|"md"\|"xl"\|"ficha"` válida >=1000 [V] |
| RecordWindow (novo) | 820 x min(760, 100vh-48) fixa; cabeçalho p20 24 12 com avatar, h2 22/600, sublinha 13 muted (tags, telefone, desde), botão sm "Fechar [Esc]" à direita; abas; corpo `--bg`, p20 24 28, gap 18, rola (P:1640, 1649-1656) | `BottomSheet janela` 540, altura muda por aba, rodapé "Fechar" cheio | criar [V] |
| SectionCard e LogList (novo) | cartão p16 18 raio 16, h3 15/600; itens p8 0 com divisória, `b` + `small` muted (P:1622-1625, 1639) | `agenda-subtitulo`, `agenda-lista`, `agenda-excecao` | criar [V] |
| Banner contorno | p10 14, raio 14, fundo card, borda wait, texto wait-ink (P:277-279) | `Notice warning` fundo âmbar suave, raio 16, mb16 | ajustar no web [V] |
| EmptyState | h3 20/600 + p muted + botão, centrado, p48 24 (P:272, 1044, 1584) | parágrafo solto | criar [V] |
| Toast simples | protótipo confirma ações com toast | `Notice info` em linha | criar toast sem desfazer (há `UndoToast`) [V] |
| `Kbd` | 11/500 muted, borda line, raio 4 (P:225) | não existe | criar [V] |

## 4. Clientes: lista (85, 95; P:4800-4814, 4786-4797)

| Componente | Protótipo | App (arquivo) | Correção |
|---|---|---|---|
| Cabeçalho | h1 + descrição completa ("...o cadastro entra quando há motivo (fiado, nota com CPF, reserva).") + "Novo cliente" sm | `ClientesPage.tsx:203-217` título 20, botão 52 px, descrição abaixo das abas e mais curta (`:148`) | `PageHeader` com descrição por aba [V] |
| Abas | Clientes, Fiado (contador vermelho de vencidos), Possíveis duplicados (contador âmbar) | pílulas, 2 abas (`:225`) | variante `line` [V]; contador vencidos e duplicados [B] |
| Cartões | Cadastrados, Vieram em 30 dias, Aniversariantes, Fiado em aberto (valor âmbar) | ausentes | Fiado em aberto + nº clientes via `GET /clientes/fiado` [F]; demais [B] (a busca corta em 50, então o total não pode sair da lista) |
| Barra | busca 360 px "Buscar por nome, telefone, documento ou e-mail"; chips Todos, Com fiado, Aniversariantes, VIP, Sem vir há 60 dias; selects Etiqueta e Ordem | só busca de largura total | busca limitada [V]; chip "Com fiado em aberto" [F]; ordem por nome já é a do servidor; documento/e-mail, demais chips e ordens [B] |
| Tabela | Cliente (avatar+nome+tags), Contato, Última visita, Visitas, Gasto total, Situação, "›" | Cliente, Contato, Situação (`:43-88`), sem avatar nem cartão | `DataTable` + avatar; "Sem e-mail" some (protótipo só mostra o que existe) [V]; visitas/gasto/última [B] |
| Situação | só exceções: Anonimizado, "Fiado R$ x" (âmbar/vermelho), aniversário; vazia no normal | selo "Ativo" em toda linha (`:37-40`, `logica.ts` `situacaoDoCliente`) | não desenhar "Ativo"; manter "Consentimento retirado" e "Anonimizado"; somar "Fiado R$" [F]; vencido e aniversário [B] |
| Paginação | "Mostrando 1 a 10 de 16", por página, números (P:4779-4785) | frase "primeiros 50" (`:196`) | paginação no cliente sobre os 50 [F]; real [B] |
| Vazio | `empty` no cartão: h3 "Nenhum cliente encontrado" + texto + "Limpar filtros" (P:4788) | parágrafo (`:175-188`) | `EmptyState` (também para base vazia) [V] |

## 5. Clientes: Fiado (86; P:4815-4833)

| Componente | Protótipo | App (`FiadoTab.tsx`) | Correção |
|---|---|---|---|
| Descrição | "Fiado é recurso opcional: só aparece na comanda das unidades em que está ligado..." | outro texto (`:155`) | mover para o cabeçalho; só usar o texto do protótipo quando existir a opção por unidade [B] |
| Aviso fiado desligado | banner contorno | ausente | [B] |
| Cartões | Em aberto, Vencido, Limite concedido, Prazo padrão "30 dias" | `dl` num cartão com 2 linhas (`:18-33`) | 2 cartões com `totaisDoFiado` [F]; Vencido e Prazo [B] |
| Busca | 360 px | largura total | [V] |
| Tabela | Cliente + telefone, Limite, Em aberto (vermelho se vencido), Disponível, Vencimento, Situação, ação em coluna própria | sem telefone; "Receber" 44 px dentro da célula Situação (`:89-105`) | coluna de ação à direita com botão `sm`; chevron nas demais [V]; telefone, vencimento, "Vencido há N dias" [B] |
| Contador da aba | vencidos | ausente | [B] |

## 6. Janela do cliente (88 a 92; P:4842-4894)

| Componente | Protótipo | App | Correção |
|---|---|---|---|
| Moldura | `RecordWindow` 820x760 | `ClienteSheet.tsx:310-322`, 540, rodapé "Fechar" | ver seção 3 [V] |
| Cabeçalho | avatar, nome, tags, telefone, "Cliente desde"; selo só se anonimizado | nome, desde, selo "Ativo" numa linha própria (`:246-248`) | mover para o cabeçalho; sem "Ativo" [V]; tags [B] |
| Abas | Resumo, Histórico, Fiado, Cadastro, Privacidade; abre em Resumo | Cadastro, Comandas, Fiado, Vouchers, Privacidade; abre em Cadastro (`:251-257`) | ordem Comandas, Fiado, Vouchers, Cadastro, Privacidade (manter abertura em Cadastro até existir Resumo) [V]; Resumo e Histórico [B] |
| Resumo (cp-resumo) | cartões Visitas, Gasto, Ticket médio, Fiado; "O que costuma pedir"; Observações | ausente | só o cartão de fiado seria [F]; o resto [B] |
| Histórico | SectionCard "Comandas do cliente": "Mesa 3 · Débito" + data · unidade, valor à direita, "Ver mais antigas" | ausente | [B] (não há comandas fechadas por cliente) |
| Comandas (só no app) | o vínculo no protótipo é feito dentro da comanda | linhas 52 px com botão 44 (`ComandasDoCliente.tsx:75-107`) | manter a função: SectionCard + LogList, texto à esquerda, botão `sm` à direita [V] |
| Cadastro | SectionCard com grade 2 col gap 16: Nome, Telefone, E-mail, CPF, Nascimento; cartão Etiquetas (chips); cartão Observações; salva ao sair do campo | `FormularioDoCliente.tsx:79-96` solto, rótulos "(opcional)", dica "Com DDD.", "Salvar cadastro" 52 px | cartão, rótulos curtos, placeholders "(00) 00000-0000" e "Opcional", botão `sm` [V] (autosave: decisão do dono; recomendo manter botão); Nascimento, Etiquetas, Observações [B] |
| Fiado | 3 cartões Limite (link "Alterar limite"), Em aberto (situação), Disponível (próximo vencimento); "Receber pagamento"; SectionCard "Extrato do fiado" com "Lançado na comanda · R$ 120,00" + data · comanda · vence; pagamento com "−" verde | `FiadoDoCliente.tsx:94-134` `dl` em linhas, selo solto, 2 botões grandes; extrato solto (`:10-31`) | 3 `StatCard`, link, cartão de extrato, pagamento em verde [F]; vencimento e número da comanda fechada [B] |
| Fiado não liberado | SectionCard com texto e botão primário | texto solto (`:79-92`) | cartão [V] |
| Vouchers (sem referência) | não existe | `VouchersDoCliente.tsx` | mesmos blocos: cartão "Saldo para usar", SectionCard com LogList (valor, selo, validade, motivo), botão `sm` [V] |
| Privacidade: consentimento | cartão "Consentimento (LGPD)" + explicação; Atendimento, Comunicação, Fidelidade com switch e data | frase + botão "Retirar consentimento" (`ClienteSheet.tsx:192-209`) | cartão com linha "Atendimento" + switch (desligar abre a confirmação; religar desabilitado) [V]; 3 finalidades e novo consentimento [B] |
| Registro de alterações | LogList com autor e data | ausente | [B] (há `registradoPor`/`quando` só do consentimento) |
| Direitos do titular | cartão com texto, "Exportar dados" e "Anonimizar cliente" danger | só botões | cartão [V]; exportação [B] |

## 7. Diálogos de Clientes (87, 93, 94; P:4895-4950, 2955-2972)

| Diálogo | Protótipo | App | Correção |
|---|---|---|---|
| Novo cliente | 600 px; grade 2x2 gap 12 sem dicas; "O cliente autorizou" com 3 switches; "Cancelar" / "Criar cliente" | `NovoClienteSheet.tsx` 540; frase solta + 1 switch; "Voltar" / "Cadastrar cliente" | `largura="md"`, rótulo de grupo + linha de switch "Atendimento" com descrição, rótulos do protótipo [V]. Protótipo vem ligado; manter desligado (ADR-017). Outras finalidades [B] |
| Receber fiado | 440; "Valor recebido (R$)"; select "Forma" (Pix); "Cancelar" / "Registrar recebimento" | `DialogosDoFiado.tsx:64-108` chips 44 px, "Voltar" | `largura="sm"` + `Select` das formas da API; manter sem pré-seleção salvo decisão do dono [V]. Frase sobre abater o mais antigo: só se o servidor fizer |
| Alterar limite | "Novo limite (R$)" + "Motivo"; lead "Saldo atual: ..." | sem motivo (`:154-180`) | visual [V]; motivo [B] |
| Liberar fiado | pede telefone e documento se faltarem | pede só limite | exigência e gravação junto: [B]/decisão |
| Anonimizar | confirmação 440 com "Motivo" obrigatório, botão danger; bloqueia com fiado aberto ("Entendi") | `Confirmacao` (`ClienteSheet.tsx:119-153`) | visual [V]; motivo [B] |
| Emitir voucher | sem referência | `Dialogo` | herdar o diálogo `sm` [V] |
| Rodapé comum | direita, 34 px, "Cancelar" | `DialogoDeCredito.tsx:77-86` | resolver no componente [V] |
| Mesclar duplicados / aba (cp-dup; P:4834-4841, 4933) | tabela Cadastro A, B, Motivo, "Não são a mesma pessoa" + "Mesclar"; diálogo 600 | ausente | [B] |

## 8. Promoções: lista (96, 100; P:4344-4356)

| Componente | Protótipo | App | Correção |
|---|---|---|---|
| Cabeçalho | h1 28; ações à direita: "Novo combo" depois "Nova promoção" (primário) | `PromocoesPage.tsx:240-255` ações abaixo, ordem invertida, 52 px | `PageHeader` [V]. Manter o texto "no lançamento" (correto pela ADR-020) |
| Cartões | Ativas agora, Agendadas, Fora da janela, Desativadas ou encerradas | ausentes | [F] mesmas contagens já calculadas (`naSituacao`) |
| Filtros | uma linha: tipo (com contagem) à esquerda, situação (sem contagem, "Desativadas") à direita | duas linhas, 44 px, com contagem (`:266-289`) | `Toolbar` com espaçador; tirar contagens da situação [V] |
| Tabela | cartão; Nome, Tipo, Oferta, Quando e onde, Situação, ações; linha 81 px | `ul` com `subgrid` (`promocoes.css:16-45`), sem coluna Tipo (prefixo em "Quando e onde"), 16 px | `DataTable` com coluna Tipo [V]. O protótipo estoura o cartão em 1440 (Situação e botões cortados): defeito, não copiar; deixar "Quando e onde" e produtos quebrarem linha |
| Ações | "Editar" `sm` + "Desativar/Ativar" `sm ghost` | dois botões 44 px com borda (`:119-132`) | [V] |
| Linha desligada | texto muted, anel vazado | cinza parcial, quadrado | [V] |
| Conflito (só no app) | não existe | banner + linha extra (`:134-139`, `:290-295`) | manter a regra: banner contorno acima da tabela; "Conflito com X" como `small` dentro da célula Situação [V] |
| Só leitura | `accNote` | `Notice info` | ok com banner novo [V] |
| Filtro vazio | linha única "Nada por aqui com esse filtro." p24 dentro da tabela | parágrafo + botão fora | [V] |
| Base vazia | sem estado próprio | parágrafo (`:260-264`) | `EmptyState` e manter cartões zerados [V] |

## 9. Promoções: editor (97, 98, 99; P:4360-4440, CSS 1920-1931)

| Componente | Protótipo | App (`EditorDePromocao.tsx`) | Correção |
|---|---|---|---|
| Moldura | diálogo 1040, 2 colunas gap 28 (1 coluna até 900); sem subtítulo; rodapé à direita | painel lateral 420 px, 1 coluna (`:280-301`) | `Dialog largura="xl"` + `.pm-ed`; produtos à direita [V] |
| Nome | placeholder "Ex.: Happy hour de chope" / "Ex.: Dobradinha de chope e batata" | sem placeholder | [V] |
| Desconto | grupo "Desconto": select "Tipo de desconto" + "Desconto" lado a lado (padrão 10); combo "Preço do combo" em 50% | chips + campo (`:339-365`) | `Select` + campo [V]; trocar tipo na edição [B] |
| Quando vale | 2 cartões de rádio, "Pontual" primeiro, com descrição | chips, "Recorrente" primeiro (`:367-375`) | `RadioCard` [V] |
| Dias | chips com checkbox "dom...sáb"; atalhos `sm ghost` | chips "Seg...Dom"; 3 botões 44 px (`:378-402`) | chips com marca, minúsculas; atalhos ghost [V] (ordem: app começa na segunda; protótipo no domingo) |
| Datas recorrentes | "Começa em (opcional)"; rádios "Termina: Continua, sem data final / Termina em uma data" + "Última data" 50% | 2 campos + dica (`:406-420`) | rádios [F] |
| Datas pontuais | rádios "Um dia específico / De uma data até outra"; De, Até lado a lado | "Dia", "Até (opcional)" | rádios [F] |
| Horário | rádios "O dia todo / Só em um horário"; Das, Às lado a lado | switch + campos empilhados (`:421-447`) | [V] (e2e usa o switch "Só em um horário": atualizar) |
| Onde vale | chips com checkbox por unidade | "Todas" ou "Só em X" (`:449-457`) | mesmo estilo [V]; escolher várias unidades [B] |
| "Ligada" | não existe (liga na lista) | switch (`:458`) | remover do formulário preservando o valor (decisão do dono) [V] |
| Escolha de produtos | caixa raio 14: busca + select de categoria; contador + "Marcar os que aparecem" e "Limpar"; linhas 38 px (checkbox, nome, preço), marcada em brand-soft com preço riscado e novo; combo com campo numérico 60 px; rolagem 52vh | busca 48 + linhas 52 px; `select` 0-20 no combo (`:83-171`, `movimento.css`) | novo `ProductPicker` na feature: categoria via `useCategorias`, marcar/limpar, prévia de preço [F] |
| Resumo | caixa brand-soft p12 14 abaixo dos produtos, 3 linhas (oferta/soma/economia, quando, onde), sempre visível | parágrafo em negrito no fim, só quando válido (`:482-486`) | [F] |
| Conflito e nota de relógio | não existem | aviso + parágrafo (`:487-492`) | manter aviso na coluna direita; nota como `small` muted [V] |
| Edição | mesmo editor com produtos editáveis | texto "Tipo e produtos não mudam" (`:461-466`) | coluna direita com a lista marcada somente leitura + a frase [V]; editar tipo/produtos [B] |

## 10. Celular (390x844)

O protótipo de celular não tem Clientes nem Promoções (`#m=mobile` lista "Clientes" como "Em breve", P:8837). As capturas web espremidas são referência fraca. Manter cartões e folha inferior (já no sabor celular) e só herdar os componentes: selo sem fundo com 600 e verde no "ok" (P:127-178), chips em uma linha com rolagem horizontal (em Promoções ocupam 5 linhas), abas sublinhadas, avatar no cartão do cliente, selo "Ativo" removido, promoção em cartão (nome, oferta, quando, selo, ações). Sem cartões de número no celular (anti-referência do DESIGN.md) salvo decisão do dono. "Receber" na lista de fiado continua pela ficha.

## 11. Precisa de backend

1. Cliente: nascimento, etiquetas, observações.
2. Cliente: visitas, última visita, gasto total, ticket médio, favoritos, totais da organização (lista corta em 50) e paginação real.
3. Histórico de comandas fechadas por cliente (com forma de pagamento e unidade).
4. Busca por documento/e-mail, filtros (aniversário, VIP, sem vir) e ordenações.
5. Possíveis duplicados (listar, ignorar, mesclar).
6. Consentimento por finalidade (Comunicação, Fidelidade) e registrar de novo após retirada.
7. Registro de alterações por cliente e exportação de dados do titular.
8. Fiado: vencimento/prazo, vencido, telefone na lista de devedores, número da comanda no extrato, opção de fiado por unidade.
9. Motivo em alterar limite e anonimizar; regra de identificação ao liberar fiado.
10. Promoções: várias unidades escolhidas; alterar tipo e produtos de regra criada.

## 12. Ordem sugerida (sem conflito de arquivos)

1. Design system, um agente só: tokens de densidade web; Button, Chip, Field, Search, Switch, Tabs, ToneBadge; Select, Radio/Checkbox, Dialog com larguras. Afeta todas as áreas.
2. Design system, componentes novos: PageHeader, StatCard, Toolbar, DataTable, Avatar, SectionCard/LogList, EmptyState, RecordWindow, Toast, Kbd.
3. Clientes: lista e Fiado; depois ficha e diálogos.
4. Promoções: lista; depois editor com ProductPicker.

Testes a atualizar junto: `ClientesPage.test.tsx`, `Fiado.test.tsx`, `PromocoesPage.test.tsx`, `e2e/{clientes,fiado,promocoes}.spec.ts` (rótulos "Voltar", "Cadastrar cliente", switch de horário, chips que viram rádios/select) e `tools/screens.mjs` das capturas.
