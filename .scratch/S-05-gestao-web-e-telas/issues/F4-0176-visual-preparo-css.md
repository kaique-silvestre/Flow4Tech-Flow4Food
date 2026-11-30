# F4-0176: Visual parity 1.1: split app.css, design-system styles and ComandaPage with no visual change; raise bundle budget

**Status:** done
**Blocked by:** none

Package 1.1 of `.scratch/S-05-gestao-web-e-telas/visual-F4-0175/plano.md`: files, deliverables, e2e specs and acceptance captures are listed there.

## Entregue
- `frontend/app/src/app.css` e `frontend/design-system/src/styles.css` viraram índices de `@import`, na ordem original. Regras usadas por mais de uma feature estão em `app/src/styles/legado.css`; as da divisão de conta, em `comandas/recebimento.css`; as da grade de produtos, em `comandas/picker.css`. Nenhuma feature importa CSS de outra.
- `ComandaPage.tsx` dividido em `comandas/comanda/` e `comandas/conta/AbaConta.tsx` (`Cliente` e `AbaConta` vazios); `EntryShell` em `features/entrar/`.
- Capturas e2e: 1000px ou mais sem toque, abaixo com toque; o teste de 44px só roda nas larguras de toque.
- Ferramentas de captura em `visual-F4-0175/ferramentas/` (saída fora do repositório, em `F4V_OUT`; `recapture.sh` rodado do começo ao fim).
- ADR-022, `docs/design/DESIGN.md` e o orçamento de bundle (CSS 20 kB, entrada e maior arquivo 150 kB, total 310 kB).

## Prova de que nada mudou na tela
- CSS construído: as mesmas 2075 declarações e os mesmos `@keyframes`/`@font-face`; os pares que trocaram de ordem e poderiam atingir o mesmo elemento dão o mesmo resultado (conferidos um a um).
- 765 estados antes e depois, com o mesmo banco e relógio fixo (360x740, 390x844, 820x1180, 1100x800 e 1440x900; claro e escuro): caixas e estilos computados de todos os elementos iguais. 880 de 934 imagens idênticas byte a byte; as outras diferem em no máximo 2 níveis em cantos arredondados (ruído de suavização: nas 51 sem mudança de dados, repetir as capturas dá um par idêntico entre as duas versões).

