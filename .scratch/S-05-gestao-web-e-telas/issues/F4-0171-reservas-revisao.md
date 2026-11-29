# F4-0171: reservas, defeitos e revisao visual

**What to build:** corrigir em `/gestao/reservas` e no mapa de mesas os defeitos achados pelas capturas (F4-0165) e os bloqueios da revisao visual.
**Blocked by:** F4-0165, F4-0166
**Touches:** frontend/app/src/features/{reservas,mesas}/**, frontend/app/src/router.tsx, frontend/design-system/src/{components/Icon.tsx,styles.css}, frontend/app/e2e/{reservas,mesas}.spec.ts, docs/tickets.md, .scratch/S-05-gestao-web-e-telas/**
**Nature:** ui
**tdd-scope:** required
**Status:** done

## Critérios de aceite
- [x] Recusa do servidor ao criar fica acima do rodapé preso (390 e 360).
- [x] "Reservar" no formulário inválido leva o foco e a vista ao primeiro campo errado.
- [x] Erro de campo some quando o valor é corrigido (o do horário também ao mudar a data); recusa do servidor some ao mudar data, horário ou mesa, menos o aviso de conexão perdida.
- [x] Sem conexão e sem nada carregado: aviso de que as reservas aparecem quando a conexão voltar, sem esqueleto eterno.
- [x] Recusa de "Chegou" sob a linha vem para a vista.
- [x] Rodapé da folha quebra em vez de alargar a folha ("Marcar não compareceu" enviando, 360).
- [x] Mesas do mapa (livre, reservada, ocupada, aguardando conta): nome acessível com o que a linha mostra, na mesma ordem.
- [x] Ícone próprio para Reservas (`calendar`); confirmações irreversíveis com `variant="danger"`.

## Fora do escopo
A recusa "reserva já encerrada em outro aparelho" continua no aviso do topo da página (não rola até ele).

## Closeout
files: FolhaDeReserva.tsx, ReservasPage.tsx, MapaDeMesasPage.tsx, router.tsx, Icon.tsx, styles.css (+ testes), e2e/reservas.spec.ts, e2e/mesas.spec.ts
tests: vitest app 980 e design-system 123 passed; e2e reservas + foco-das-camadas + salao-quatro-resolucoes 411 passed na primeira rodada, os 16 casos do mapa corrigidos e repassados (32 passed)
proved: erros, offline, foco no campo errado, danger e ícone via component; rodapé, recusas à vista e axe do mapa via interaction
shots: .scratch/S-05-gestao-web-e-telas/shots/F4-0171/ (locais; 3 versionadas)
console: não verificado por script (screenshot.mjs ausente)
deviations from DESIGN.md: none
not covered: e2e/mesas.spec.ts (precisa da API real; só o regex do nome mudou)
lint/typecheck: clean (arch:front, dead:front ok; entrada 140.3/141, CSS 9.7/10 kB)
