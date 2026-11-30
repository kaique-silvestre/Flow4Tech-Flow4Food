# 022. Densidade web, janelas e formato iguais ao protótipo

- Status: accepted (ticket F4-0176; decisões do dono em 2026-11-29, plano `.scratch/S-05-gestao-web-e-telas/visual-F4-0175/plano.md`, seção 10)
- Date: 2026-11-29

## Context
A auditoria visual (F4-0175) mediu o app contra o protótipo `.scratch/S-00-novo-sistema/prototipos/index.html` (`#m=web`, `#m=mobile`). O computador usa as medidas do celular (corpo 16px, botão 44 a 52px, campo 48px) onde o protótipo usa 14px e controles de 30 a 34px; de 500px para cima toda folha vira gaveta lateral, onde o protótipo usa janelas centralizadas; chips, abas e selos são pílulas, onde o protótipo não é. O `docs/design/DESIGN.md` registrava as medidas do celular como regra geral, e o ADR-019 deixava folhas, densidade e foco para ele.

## Decision
O protótipo vale também para a densidade e para o formato; o celular e o toque não perdem alvo.

- **Densidade.** Tipografia web a partir de 500px. Alturas web só em `(min-width: 500px) and (pointer: fine)`, definidas no `:root` (as folhas saem em portal). Toque e celular mantêm 44px de alvo mínimo e 52px no primário.

  | Controle | Celular e toque | Web com mouse |
  |---|---|---|
  | Botão | 52 | 34 |
  | Botão pequeno | 44 | 30 |
  | Campo | 48 | 34 |
  | Chip | 44 | 30 |
  | Aba | 46 | 42 |
  | Linha de lista ou tabela | 52 | 44 |
  | Anel de foco | 3 | 2 |

- **Janelas.** No celular, folha inferior (com alça e trilha). De 500px para cima, janela central: `sm` 440, `md` 600, `lg` 760, `xl` 1040 e `ficha` 820x760. A comanda no computador abre em janela de 1120x780 sobre a lista. No tablet continua o painel de 420px do ADR-019, só com uma comanda aberta e sobreposto à lista (hoje ele a esmaga).
- **Formato.** Chip com raio 14, aba sublinhada, selo sem pílula (continua palavra mais forma), tabelas e cartões no computador, sombra em janela, menu e popover.
- **Casca.** No computador, `/salao` e a Central viram uma tela só (`/gestao/comandas` redireciona; os filtros ficam no botão "Filtros"). Menu em grupos, com "Usuários" e "Perfis e permissões"; Reservas (Operação) e Horário de funcionamento (Administração) continuam itens. Abas do celular: Comandas, Mesas, Caixa e "Mais" (Cardápio, Pessoas e Sair); sem Agora, Calendário e Avisos.
- **Comportamento não muda.** Onde o protótipo agiria diferente (mesa livre, troca de mesa, mesa ocupada, fechar conta, repetir rodada, "Ligada" na promoção), fica o atual; a única mudança é Enter enviar no computador, já prevista no teclado do `DESIGN.md`. A bolinha "+" flutuante do web não entra.
- **Só visual.** Nenhuma tela, coluna, selo ou botão sem dado ou rota: omite-se. Os cortes continuam 500, 1000 e 1280 (ADR-019); os de 900, 1100 e 1180 do protótipo viram um deles ou uma container query. Axe WCAG 2.1 AA verde: `ink-faint` não entra em texto que informa, e os defeitos do protótipo não são copiados.
- **Orçamento de bundle** (gzip): CSS 20 kB, JS de entrada e maior arquivo 150 kB, JS total 310 kB, recalibrados para a medida real no fechamento (F4-0195). Nenhuma dependência de interface nova.

## Consequences
- O computador passa a ter alvos de 30 a 34px com mouse, abaixo dos 44px; os testes de 44px valem nas larguras de toque (abaixo de 1000px nos e2e).
- Um tablet com mouse recebe as alturas web; um computador com toque como ponteiro principal mantém as de toque.
- O design system ganha uns vinte componentes e o CSS cerca de dobra; o teto de CSS sobe.
- O CSS fica dividido por dono (F4-0176): `app.css` e `design-system/src/styles.css` são índices de `@import`, e a ordem deles é a cascata. O que mais de uma feature usa fica em `app/src/styles/legado.css`, congelado até o F4-0195.

## Alternatives considered
- Manter 44/52 também no computador: o app continuaria com outra cara que o protótipo; descartado pelo dono.
- Densidade pelo atributo de faixa em vez de media query: folhas em portal ficam fora de `.app-shell`, e a faixa não diz se o ponteiro é fino.
- Gaveta lateral no computador: o protótipo não a usa em nenhuma tela.
- Biblioteca de componentes para menu, seleção e controle segmentado: dependência e peso sem necessidade.
