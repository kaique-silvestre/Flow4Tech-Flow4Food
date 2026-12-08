# F4-0158: G10 tela: fechamento da Fase 2 (checklist de aceite e aprovacao do dono)

**What to build:** block G of slice S-05 (see the spec, Solução e Decisões de implementação). Ticket de tela: só tela, sobre o backend já mergeado.
**Blocked by: F4-0157**
**Touches:** frontend/app/src/**, frontend/app/e2e/**
**Nature:** ui
**tdd-scope:** required
**Status:** ready-for-human

- [ ] Critérios: ver o item correspondente da spec (critérios 11 a 14 e 1 a 10 conforme o G).
- [ ] Toda rota nova declara RequireSession e RequirePermission, audita na mesma unidade de trabalho e tem teste de caso permitido, negado e de outra organização.

## Checklist de aceite (2026-12-08), critérios da spec S-05

| # | Critério | Situação |
|---|---|---|
| 1 | Lista com contexto, filtros e dados no cartão | atendido (e2e) |
| 2 | 390, 360, 820, 1440, dois temas | atendido (e2e; olhar por amostra) |
| 3 | Tablet lado a lado; atalhos | atendido (e2e). Ctrl+K agora abre a busca global |
| 4 | Teclado, foco, axe | parcial: trocar senha e escolha de unidade sem axe |
| 5 | Capturas aprovadas pelo design-reviewer | parcial: telas de F4-0191 a F4-0194 e F4-0197 sem revisão visual |
| 6 | Mudança na central em até 3 s | parcial: atende no ritmo normal, estoura sob saturação (F4-0157) |
| 7 a 12 | Estorno, clientes/fiado, promoção, horário, reserva, permissões | atendidos por testes (suíte completa verde antes do F4-0214) |
| 13 | Carga registrada e aprovação do cliente | carga registrada; APROVAÇÃO PENDENTE (dono) |
| 14 | Gates do CI e revisão independente | gates locais; revisão feita para F4-0188 a F4-0197 e F4-0211; CI a conferir no push |

Fora da spec, do critério de saída do roadmap: piloto em modo sombra e metas de toques e tempo em uso real (dono).

Achados da carga ainda abertos: F4-0215 (conexões esgotam) e F4-0216 (outbox sem consumidor).
