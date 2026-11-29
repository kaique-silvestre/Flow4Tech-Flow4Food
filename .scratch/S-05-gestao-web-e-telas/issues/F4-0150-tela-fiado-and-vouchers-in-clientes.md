# F4-0150: G5 tela: fiado and vouchers in clientes

**What to build:** block G of slice S-05 (see the spec, Solução e Decisões de implementação). Ticket de tela: só tela, sobre o backend já mergeado.
**Blocked by: F4-0149**
**Touches:** frontend/app/src/**, frontend/app/e2e/**
**Nature:** ui
**tdd-scope:** required
**Status:** done-local (falta revisão independente e visual; ver Pendências)

Referência: protótipo `index.html#m=web&screen=clientes&ltab=fiado` e a aba Fiado da ficha. Spec história 18, critério 8 (fiado e voucher com saldo correto). Premissa não confirmada pelo dono: Caixa e Gerente vendem fiado, só o Gerente define limite e emite voucher. O servidor decide; a tela só esconde.

## Critérios de aceite
- [x] Aba "Fiado" só com `fiado:ver` (`?ltab=fiado`): limite, em aberto, disponível e situação (Em aberto, Acima do limite, Em dia), totais, busca por nome; esqueleto, vazio, sem resultado, erro com "Tentar novamente" e 403. Tabela no tablet e computador, cartões no celular.
- [x] Ficha, aba "Fiado": saldo, extrato (venda, recebimento, estorno; aviso de 100 lançamentos), sem limite ("Fiado não liberado"), dívida acima do limite, sem consentimento.
- [x] Liberar e alterar limite só com `fiado:definir-limite`; zero bloqueia vendas novas; recusa em palavras sem perder o digitado.
- [x] Receber (da ficha ou da linha) só com `fiado:receber` e `pagamento:ver`: de 1 centavo à dívida, formas ativas sem fiado nem voucher; o mesmo `recebimentoId` no reenvio (id novo só após `id-em-uso`); caixa fechado, excede a dívida, método desativado e falta de resposta em palavras.
- [x] Ficha, aba "Vouchers" só com `voucher:ver`: saldo, emitido, validade opcional, situação (Disponível, Usado em parte, Usado, Vencido). Emitir só com `voucher:emitir` e consentimento vigente; data digitada pela metade não vira voucher sem validade.
- [x] Quem deve não é anonimizado: a tela mostra "Quite o fiado antes de anonimizar." (resposta do servidor).
- [x] A tela não cria rota: as usadas são as do F4-0149 (sessão, permissão, auditoria e testes no backend).

## Pendências (fora desta tela)
- `GET /sessao/permissoes` não devolve `cliente:*` (`PermissoesDoUsuarioEndpoints.Prefixos`): contra a API real a aba e a tela `/gestao/clientes` respondem "sem permissão". Vale desde o F4-0148 (também `reserva:*`, `promocao:*`, `organizacao:configurar`). Precisa de ticket de backend.
- Fiado e voucher não são vendidos no recebimento da comanda. Se a organização ativar `conta-credito` ou `vale`, a folha "Fechar conta" os lista e o servidor responde 400 (a linha vai sem `clienteId`/`voucherId`). Os dois seguem inativos por padrão e não há tela que os ative.
- O voucher não tem código curto para o cliente apresentar; a escolha no recebimento fica com o ticket do recebimento.
- Do protótipo, sem backend: vencimento, "Vencido", prazo padrão, fiado ligado por unidade, motivo da troca de limite, nome de quem lançou.

## Revisão visual (2026-11-29)
Corrigido: janelas altas com "Fechar" na tela (F4-0173 incorporado, rodapé conferido no e2e); "Emitir voucher" some no 403; abas da ficha em uma linha com o anel de foco dentro da aba; no tablet o limite vai sob o nome na tabela do Fiado.

Notas aceitas e não feitas:
- Saldo da ficha (Limite, Em aberto, Disponível) e totais em lista, não em cartões como no protótipo.
- No celular o cartão do Fiado não tem "Receber": abre a ficha, onde está o recebimento.

## Closeout
files: frontend/app/src/features/clientes/ (credito, consultasDoCredito, DialogoDeCredito, DialogosDoFiado, FiadoTab, FiadoDoCliente, VouchersDoCliente, ClientesPage, ClienteSheet, clientes.css), src/router.tsx, e2e/fiado.spec.ts
tests: clientes/credito.test.ts, clientes/Fiado.test.tsx; app 1033 passed (58 files), design-system 118, api-client 1
proved: regras por unidade; permissões, estados, limite, recebimento, voucher e foco por componente; layout, sem corte lateral, axe e console no navegador (API simulada)
shots: .scratch/S-05-gestao-web-e-telas/shots/F4-0150/ (352 geradas: 1440, 820, 390 e 360, claro e escuro; recorte versionado; saem de `PW_PORT=4181 pnpm --filter @flow4tech/app exec playwright test fiado.spec.ts --project=phone-390x844`)
e2e: fiado.spec.ts 196 passed, 4 skipped; clientes.spec.ts (cópia temporária, sem tocar nas capturas do F4-0148) 96 passed; console clean
refs applied: protótipo clientes: abas Clientes e Fiado, resumo, busca e tabela Limite/Em aberto/Disponível/Situação com Receber; ficha com saldo, receber, alterar limite e extrato
deviations from DESIGN.md: none (autoral: vouchers, sem referência no protótipo)
not covered: API real (e2e com E2E_API); revisão visual; ver Pendências
lint/typecheck: clean; arch:front e dead:front limpos; bundle entrada 140,0/141, total 259,6/265, CSS 9,8/10 kB
