# F4-0177: Visual parity 1.2: design-system tokens, density and components

**Status:** done
**Blocked by:** F4-0176

Package 1.2 of `.scratch/S-05-gestao-web-e-telas/visual-F4-0175/plano.md`: files, deliverables, e2e specs and acceptance captures are listed there.

## Entregue
- Tokens: sete valores do escuro, `highlight`, `paid-ink`, `switch-off`, sombras de menu, popover e janela, escala de texto por faixa, densidade (`density` em `tokens.ts`), suavização de fonte e tracking. `--f4-surface-sunken` trocado por `--f4-bg`. O teste de tokens cobre todo `var(--f4-*)` do front, os dois temas, a densidade e os cortes 500, 1000 e 1280.
- Folha: no celular alça, trilha (`trail`) e rodapé sem linha; de 500px para cima janela central (`size` sm, md, lg, xl, ficha com `SheetBody`; `janela` continua a janela rápida a 13vh).
- Ajustados: `Button` (`size="sm"`, `ghost`, `iconOnly`), `Chip`, `Tabs`, campos, `Switch`, `StatusBadge`, `Notice` (ícone, botão pequeno, aviso em contorno, `onClick`), `Skeleton` (linha e cartão), `UndoToast`, `Keypad`, `ItemRow` (`code`, `meta`, `aside`) e `Stepper`, `RoundBar` (`repeat`, `done`), `Icon`.
- Novos: `PageHeader`, `StatCard`/`StatGrid`, `DataTable`/`Toolbar`, `Pagination`, `SegmentedControl`, `Select`, `Textarea`, `Checkbox`/`Radio`/`RadioCard`, `OptionList`, `Menu`, `EmptyState`, `Avatar`, `Tag`, `SectionCard`/`LogList`/`LogItem`, `KeyValue`/`Money`, `Toast`, `Kbd`.

## Diferenças conscientes
- Trilho do interruptor desligado mais escuro que o do protótipo (3:1, WCAG 1.4.11).
- Em toque, o texto dos campos fica em 16px também no tablet (o navegador não dá zoom no campo).
- Dentro de folha, a aba usa 14px também no celular (as abas da ficha cabem em 360px).
- Telas ainda não migradas herdam o desenho novo: no toque todo botão de tamanho padrão passa a 52px (o secundário media 44px).

## Prova
- Testes do design system (209) e do app (1057) com os pisos de cobertura; lint, typecheck, `arch:front`, `dead:front` e orçamento (CSS 13,3 kB, entrada 141,8 kB, total 265,7 kB gzip).
- e2e completo contra a API real: 1546 passaram e 4 falharam (contraste do preço dentro do chip marcado, corrigido; `salao-tablet` ainda pedia a gaveta de 420px, teste atualizado). Depois das correções, acessibilidade, foco das camadas, salão (tablet, computador, quatro resoluções), opções, desconto e recebimento passaram (91).
- Testes de tela ajustados pela decisão do ADR-022: `Dividido.test`, `salao-tablet.spec` (janela central) e `atalho-estorno.spec` (44px só no toque).

## Sobras da revisão (wave 1)
- Ficha no celular: o cabeçalho quebra linha; a coluna do título tem piso de 12rem e as ações descem (antes, com duas ações, o título ficava com 1px de largura a 360 e 31px a 390; agora 268px e 298px).
- Célula alinhada ao fim (valores) não quebra linha.
- Chip marcado de 500px para cima volta ao desenho do protótipo (borda forte); a moldura escura fica só dentro de folha (`DESIGN.md`).
- `Pagination` e `Toast` sem supressão de lint: chave pela própria página e um relógio com chave pela mensagem, mantendo a mesma região viva.

### Prova das sobras
- Lint, typecheck, `test:coverage` (1075 do app, 214 do design system), `arch:front`, `dead:front` e orçamento (entrada 145,8 kB, total 270,0 kB, CSS 14,2 kB gzip).
- Navegador, cada rodada sobre stack nova: com `CI=1`, 323 passaram (capturas puladas); com `CI=1 CAPTURAS=1`, 1558 passaram e 1402 puladas por projeto, nenhuma falha, acessibilidade incluída.
- O teste de Tab em reservas a 390 falha com a casca anterior e passa com a nova.
