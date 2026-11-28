# F4-0149: G5 backend: fiado e vouchers com saldo por cliente (nunca negativo indevido)

**What to build:** block G of slice S-05 (see the spec, Solução e Decisões de implementação). Ticket de backend: backend primeiro, sem tela.
**Blocked by: F4-0147** (o dono aprovou fazer o backend antes da tela F4-0148, 2026-11-28)
**Touches:** backend/src/**, backend/migrations/**, backend/tests/**, backend/tools/E2eSeed, backend/modules.dependencies.json, contrato (openapi.json, api-client), docs/adr, docs/agents
**Nature:** backend
**tdd-scope:** required
**Status:** done

## Decisões do dono (2026-11-28)
- Limite de fiado por cliente, começando em zero: sem limite definido o cliente não compra fiado.
- Quem tem a permissão de vender fiado vende (decide o `IAuthorizationEngine`, nunca o nome do perfil).
- Validade do voucher é opcional (quem emite escolhe uma data ou nenhuma); uso parcial é permitido.
- Anonimizar um cliente que deve fiado é RECUSADO até a dívida ser quitada.

## Premissas aplicadas (a confirmar pelo dono)
- Modelos Caixa e Gerente recebem vender fiado; só o Gerente define limite e emite voucher. Caixa e Gerente também ganham ver fiado, receber fiado e ver vouchers.
- Quitar o fiado: valor entre 1 centavo e a dívida, por método ativo que não seja fiado nem voucher; dinheiro entra na gaveta do turno aberto.
- Estorno de um pagamento fiado abate a dívida; se a dívida atual for menor que o estorno, é recusado.

## Critérios de aceite
- [x] Os métodos `conta-credito` (fiado) e `vale` (voucher) podem ser ativados pela organização; seguem inativos por padrão.
- [x] Cliente sem limite definido não compra fiado; com limite, a dívida nunca passa do limite, também com vendas simultâneas (PostgreSQL real).
- [x] Vender fiado exige `fiado:vender` decidido pelo motor, com o valor da venda; sem ela 403 vazio, nada gravado, negação auditada.
- [x] Definir limite exige `fiado:definir-limite`; baixar o limite abaixo da dívida é aceito e só bloqueia venda nova.
- [x] Emitir voucher exige `voucher:emitir`; validade opcional (inclusive, pelo dia operacional da unidade); data passada é recusada.
- [x] Voucher usa em parte; nunca gasta mais que o saldo, também com usos simultâneos; vencido é recusado.
- [x] Cliente anonimizado ou com consentimento revogado não compra fiado, não usa nem recebe voucher; quitar dívida e estornar continuam possíveis.
- [x] Estorno (total, parcial e cancelamento de comanda paga) de fiado abate a dívida e de voucher devolve o saldo, na mesma unidade de trabalho; a dívida nunca fica negativa e o saldo nunca passa do emitido.
- [x] Quitar fiado grava lançamento imutável, move o caixa (dinheiro) e entra no esperado por método do turno; repetir o mesmo id não duplica.
- [x] Toda rota nova declara RequireSession e RequirePermission, audita (as de escrita) na mesma unidade de trabalho e tem teste de caso permitido, negado e de outra organização.
- [x] Propriedades (FsCheck): sequências de venda, quitação, estorno e mudança de limite nunca deixam dívida negativa nem venda acima do disponível; voucher fica entre zero e o emitido.
- [x] Contrato OpenAPI e cliente TypeScript regenerados.
- [x] Anonimizar quem deve responde 409 `fiado-em-aberto` com "Quite o fiado antes de anonimizar." e não grava nada (sem auditoria, como as outras recusas de regra); quitado ou estornado por inteiro, anonimiza; voucher com saldo e dívida zero não impede.
- [x] Venda fiada simultânea à anonimização nunca deixa cliente anonimizado devendo (PostgreSQL real); outra organização recebe 404 e não descobre a dívida.
