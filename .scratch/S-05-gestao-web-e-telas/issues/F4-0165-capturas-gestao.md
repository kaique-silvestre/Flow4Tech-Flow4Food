# F4-0165: capturas de gestao (promocoes, reservas, perfis)

**What to build:** specs Playwright de captura para `/gestao/promocoes` (F4-0152), `/gestao/reservas` (F4-0154) e `/gestao/perfis` (F4-0156), nunca vistas num navegador. API simulada conforme o `openapi.json`, no modelo de `e2e/clientes.spec.ts`. Sem correcao de tela: um revisor julga as capturas depois.
**Blocked by:** F4-0152, F4-0154, F4-0156
**Touches:** frontend/app/e2e/**, docs/tickets.md, .scratch/S-05-gestao-web-e-telas/**
**Nature:** ui
**tdd-scope:** none (so testes de navegador)
**Status:** in-review

## Critérios de aceite
- [x] Cada estado das tres telas capturado (carregando, vazio, erro, sem permissao, formularios, confirmacoes, recusas do servidor) em 1440x900, 820x1180, 390x844 e 360x740, claro e escuro.
- [x] axe wcag2a/aa estrito e sem rolagem lateral em cada captura; a falha conhecida de um estado e conferida num teste proprio marcado `test.fail` com arquivo e linha.
- [ ] Revisao visual das capturas (passo seguinte, fora deste ticket).

## Fora do escopo
Corrigir os defeitos encontrados (abaixo) e o que a revisao das capturas apontar.

## Defeitos de tela encontrados
1. Promocoes: no 409 vindo do fim do formulario o aviso de conflito fica fora da vista (`EditorDePromocao.tsx:228-243`, `287-304`).
2. Promocoes: fechar a folha nao devolve o foco a quem abriu (`PromocoesPage.tsx:331-355`).
3. Reservas, abaixo de 500 px: a recusa do servidor fica atras do rodape preso (`FolhaDeReserva.tsx:28`, `149`).
4. Reservas, 360: "Reservar" no fim do formulario invalido nao mostra o que falta (`FolhaDeReserva.tsx:54-61`).
5. Reservas, 360: "Marcar não compareceu" enviando alarga a folha (`ReservasPage.tsx:94`, `design-system/src/styles.css:483`).
6. Mapa de mesas (anterior ao F4-0154): nome acessivel da mesa livre omite "N lugares", axe `label-content-name-mismatch` (`MapaDeMesasPage.tsx:106`).
7. Perfis: a confirmacao "Perfil salvo" fica fora da vista de quem salvou mais abaixo (`EditorDePerfil.tsx:193`, `232-258`).
8. Perfis, abaixo de 500 px: a matriz alarga a pagina (`MatrizComparativa.tsx:61`, `central/central.css:29`).
9. Perfis: o nome do perfil no topo da matriz tem menos de 44 px de altura (`MatrizComparativa.tsx:34`, `central/central.css:55`).

## Rodar
`PW_PORT=4182 pnpm --filter @flow4tech/app e2e promocoes reservas perfis --project=phone-390x844`. No CI estes tres specs sao pulados sem `CAPTURAS=1`: o job `frontend-e2e` ja leva cerca de 16 dos 20 minutos.
