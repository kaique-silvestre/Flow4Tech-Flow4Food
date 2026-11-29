# F4-0172: perfis, defeitos e revisao visual

**What to build:** corrigir em `/gestao/perfis` os defeitos achados pelas capturas (F4-0165) e os bloqueios da revisao visual.
**Blocked by:** F4-0165, F4-0166
**Touches:** frontend/app/src/features/usuarios/{PerfisPage,EditorDePerfil}.tsx, perfis.css, frontend/app/e2e/perfis.spec.ts, docs/tickets.md, .scratch/S-05-gestao-web-e-telas/**
**Nature:** ui
**tdd-scope:** required
**Status:** done

## Critérios de aceite
- [x] "Perfil salvo" aparece no lugar da barra de salvar, onde a pessoa salvou.
- [x] A matriz rola dentro da própria região, sem alargar a página no celular.
- [x] Nomes dos perfis no topo da matriz com 44 px.
- [x] Códigos de permissão inteiros na matriz (360, 390, 820).
- [x] "Por perfil" acima de 1100: lista de perfis ao lado do detalhe (protótipo `#m=web&screen=perfis`); a busca fica dentro do detalhe em todo tamanho.

## Fora do escopo
Subtítulo de cada item da lista (pessoas e permissões) e selo "Personalizado" do protótipo. Não há confirmação irreversível nesta tela.

## Closeout
files: PerfisPage.tsx, EditorDePerfil.tsx, perfis.css, PerfisPage.test.tsx, e2e/perfis.spec.ts
tests: vitest app 975 passed; e2e perfis (CAPTURAS=1) 236 passed na rodada inteira, os 6 casos de código cortado corrigidos e a matriz repassada (56 passed)
proved: busca no detalhe e confirmação no lugar da barra via component; dois painéis, aviso à vista, matriz, códigos e 44 px via interaction
shots: .scratch/S-05-gestao-web-e-telas/shots/F4-0172/ (locais; 3 versionadas)
console: não verificado por script (screenshot.mjs ausente)
deviations from DESIGN.md: none
not covered: lista com mais perfis do que cabem na tela só mostra os últimos ao fim da rolagem (como no protótipo)
lint/typecheck: clean (arch:front, dead:front ok; entrada 140.2/141, CSS 9.8/10 kB)
