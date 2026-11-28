# F4-0154: G8 tela: reservas at /gestao/reservas

**What to build:** block G of slice S-05 (see the spec, Solução e Decisões de implementação). Ticket de tela: só tela, sobre o backend já mergeado.
**Blocked by: F4-0153**
**Touches:** frontend/app/src/**, frontend/app/e2e/**
**Nature:** ui
**tdd-scope:** required
**Status:** done

- [ ] Critérios: ver o item correspondente da spec (critérios 11 a 14 e 1 a 10 conforme o G).
- [ ] Toda rota nova declara RequireSession e RequirePermission, audita na mesma unidade de trabalho e tem teste de caso permitido, negado e de outra organização.

## Critérios concretos (spec: história 21, critérios 2, 4 e 11; só tela, sobre a API do F4-0153)

Tela sem referência no protótipo (desenho autoral sobre o DESIGN.md e a identidade do `index.html`).

- [x] C1. `/gestao/reservas` lista as reservas do dia operacional de hoje (sem `dia`); outro dia por `?dia=AAAA-MM-DD`. Cada linha: hora, nome, pessoas, mesa, telefone, observação e estado em palavra (Aguardando, Chegou, Cancelada, Não compareceu); aguardando primeiro, por hora.
- [x] C2. Aba "Reservas" só com `reserva:ver`, no tablet e no computador (no celular a entrada é o link na tela Mesas); sem a permissão a rota diz que não há permissão.
- [x] C3. Estados: esqueleto, vazio, erro com "Tentar novamente", sem conexão, sem permissão.
- [x] C4. "Nova reserva" (`reserva:gerenciar`): nome, telefone, pessoas, data, hora, mesa (quando há mesas) e observação; formato conferido antes de enviar (nada é enviado com erro); instante enviado com fuso; a lista mostra o dia da reserva criada.
- [x] C5. Conflito (409 `sobreposta`) mantém a folha e os campos e diz a mesa e o horário; `fora-do-horario`, `mesas-desligadas`, 404, 400, 403 e falta de conexão têm texto próprio.
- [x] C6. "Chegou" (`reserva:chegou` e `comanda:abrir`) abre a comanda e leva até ela, mesmo com a lista de comandas já em memória; reserva a mais de 2 horas no futuro pede confirmação; `estado-invalido`, `fora-do-horario`, `mesa-indisponivel` e 404 têm texto próprio.
- [x] C7. "Cancelar" e "Não compareceu" (`reserva:gerenciar`) pedem confirmação e atualizam a lista; ação sem permissão fica ausente. A API não tem edição de reserva: não há "Editar".
- [x] C8. No mapa de mesas a mesa reservada aparece como "Reservada" com a hora (nunca "Livre"); tocar mostra a folha com "Ver reservas" e abrir comanda sem a reserva. Nova comanda em mesa reservada pergunta antes.
- [ ] C9. Foco visível, rótulos nos campos, 390 a 1440 px, dois temas (axe e capturas ficam para o passo de design review).

## Closeout
files: app/src/features/reservas/*, features/mesas/{SeloDaMesa,FolhaDaMesa,MapaDeMesasPage,TrocarMesaSheet,tipos}, features/comandas/{tipos,NovaComandaSheet}, router.tsx, vite.config.ts (fora do Touches: prefixo `reservas` no proxy de dev)
tests: app 50 arquivos, 764 verdes com --maxWorkers=4 (cobertura 90/86/91/90); design-system 115; api-client 1
proved: C1-C8 via unit e component (rede simulada); de C9 só o foco que volta no Esc e os rótulos (component)
shots: pendentes (passo de design review) | console: não verificado (app não foi iniciado)
states built: esqueleto, vazio, erro, sem conexão, sem permissão, conflito, confirmação, sucesso
refs applied: nenhuma imagem (desenho autoral); classes da agenda, central e mesas
deviations from DESIGN.md: selo "Reservada" neutro (o protótipo usa o tom de espera); ícone `check` na aba
not covered: Playwright e2e, axe, 390/360/820/1440 nos dois temas, API real; edição de reserva (a API não tem)
lint/typecheck: clean; arch:front e dead:front limpos; bundle JS 139,7/141 e 233,9/240 kB, CSS 9,3/9,5 kB
