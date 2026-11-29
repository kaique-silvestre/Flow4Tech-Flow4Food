# F4-0166: focus returns to the opener when a BottomSheet closes

**What to build:** o `BottomSheet` do design system é um Radix Dialog controlado, sem `Trigger`, então ao fechar o foco caía no `body`. DESIGN.md ("focus"): `Esc` devolve o foco ao controle que abriu a camada. Corrigir no componente e retirar os contornos das telas.
**Blocked by:** F4-0146
**Touches:** frontend/design-system/src/components/BottomSheet.tsx (+ teste), frontend/app/src/features/{clientes/ClienteSheet.tsx,reservas/ReservasPage.tsx}, frontend/app/e2e/foco-das-camadas.spec.ts
**Nature:** ui
**tdd-scope:** required
**Status:** done

## Critérios de aceite
- [x] Fechar (Esc ou botão) devolve o foco a quem abriu, com a folha sempre montada ou montada só enquanto aberta.
- [x] Folha que substitui outra (menu "Mais" -> Renomear) devolve ao controle que começou a sequência, inclusive com campo `autoFocus`.
- [x] Confirmação sobre folha aberta devolve ao botão da folha de baixo; se ele sumiu, o foco fica nessa folha.
- [x] Foco que a tela pôs em outro lugar ao fechar é respeitado.
- [x] Contornos de `ClienteSheet` e `ReservasPage` removidos, testes deles passando.

## Closeout
files: BottomSheet.tsx, BottomSheet.test.tsx, ClienteSheet.tsx, ReservasPage.tsx, e2e/foco-das-camadas.spec.ts
proved: retorno do foco via component (vitest, 5 casos) e interaction (Playwright, 1440 e 390, claro e escuro, axe)
shots: .scratch/S-05-gestao-web-e-telas/shots/F4-0166/ (4 geradas, 2 versionadas)
deviations from DESIGN.md: none
not covered: Safari/Firefox no macOS não focam botão no clique, então com o mouse não há "quem abriu" (com teclado funciona)
