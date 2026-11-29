# F4-0173: undefined space token left tall windows without a height limit

**What to build:** `--f4-space-5` não existe: o `max-height` das janelas (`data-janela`, `data-dialogo`) ficava `none` e uma janela maior que a tela saía dela sem rolar (introduzido no F4-0164); o mesmo token zerava uma margem no caixa.
**Blocked by:** F4-0164
**Touches:** frontend/design-system/src/**, frontend/app/src/features/caixa/caixa.css
**Nature:** objective
**tdd-scope:** required
**Status:** done

- [x] Teste falha antes e passa depois: toda folha de estilo do front usa só tokens de espaço existentes.
- [x] As duas janelas têm altura máxima e rolam.
