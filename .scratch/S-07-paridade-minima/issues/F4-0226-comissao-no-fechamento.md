# F4-0226: Comissão no fechamento da comanda

**What to build:** Fechar a comanda cria o lançamento de comissão (idempotente, regra aplicada gravada, cortesia não comissiona); estorno ou cancelamento reverte; o gerente ajusta ou exclui com motivo; o financeiro paga as comissões em aberto gerando conta a pagar; o garçom vê só as próprias. Histórias 45 a 52.

**Blocked by:** F4-0223, F4-0225

**Touches:** backend/src/Equipe/**, backend/src/Comandas/** (só o evento), backend/modules.dependencies.json, frontend/app/src/features/equipe/**

**Nature:** mixed

**tdd-scope:** required (seam: rota HTTP autenticada contra PostgreSQL real; regras puras em unitário)

**Status:** ready-for-agent

- [ ] Valor da comissão confere em centavos para cortesia, desconto e taxa de serviço
- [ ] Reentrega do evento não duplica; reversão no estorno
- [ ] Pagar gera conta a pagar; garçom não vê comissão de outro (HTTP, outra organização)
- [ ] Rotas novas: sessão, permissão, auditoria na mesma unidade de trabalho e testes de permitido, negado e outra organização; contrato regenerado; catálogos de permissão e auditoria atualizados; tela conforme o protótipo, com axe
