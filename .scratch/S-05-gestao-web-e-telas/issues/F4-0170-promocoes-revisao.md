# F4-0170: promocoes, defeitos e revisao visual

**What to build:** corrigir em `/gestao/promocoes` os defeitos achados pelas capturas (F4-0165) e os bloqueios da revisao visual.
**Blocked by:** F4-0165, F4-0166
**Touches:** frontend/app/src/features/promocoes/**, frontend/app/e2e/promocoes.spec.ts, docs/tickets.md, .scratch/S-05-gestao-web-e-telas/**
**Nature:** ui
**tdd-scope:** required
**Status:** done

## Critérios de aceite
- [x] No 409 de quem salvou no fim do formulário, o aviso de conflito vem para a vista.
- [x] Fechar a folha devolve o foco a quem abriu (corrigido pelo F4-0166; `test.fail` retirado).
- [x] Erro de validação some quando o valor é corrigido; "Corrija os campos marcados." some junto.
- [x] No computador (acima de 1100) a lista tem colunas alinhadas e cabeçalho (protótipo `#m=web&screen=promocoes`).
- [x] Resumo do editor sem o ponto solto em "50% · de desconto".

## Fora do escopo
Coluna "Tipo" e cartões de resumo do protótipo. Não há confirmação irreversível nesta tela (desligar é reversível), então não há botão `danger`.

## Closeout
files: EditorDePromocao.tsx, PromocoesPage.tsx, promocoes.css, PromocoesPage.test.tsx, e2e/promocoes.spec.ts
tests: vitest app 976 passed; e2e promocoes (CAPTURAS=1) 330 passed, 6 skipped
proved: aviso do 409 vem para a vista via component + interaction; erros somem ao corrigir via component; colunas alinhadas e foco devolvido via interaction
shots: .scratch/S-05-gestao-web-e-telas/shots/F4-0170/ (locais; 3 versionadas)
console: não verificado por script (screenshot.mjs ausente)
deviations from DESIGN.md: none
not covered: coluna "Tipo" e cartões de resumo do protótipo
lint/typecheck: clean (arch:front, dead:front ok; entrada 140.2/141, CSS 9.8/10 kB)
