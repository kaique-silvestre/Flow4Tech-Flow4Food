# F4-0224: Compra recebida gera conta a pagar

**What to build:** Ao receber uma compra, o Financeiro cria a conta com parcelas e vencimentos pelo evento (idempotente); cancelar ou estornar a compra cancela ou reduz a conta sem apagar histórico. Histórias 30 e 40.

**Blocked by:** F4-0223

**Touches:** backend/src/Financeiro/**, backend/src/Compras/** (só o evento), backend/modules.dependencies.json

**Nature:** objective

**tdd-scope:** required (seam: rota HTTP autenticada contra PostgreSQL real; regras puras em unitário)

**Status:** ready-for-agent

- [ ] Reentrega duplicada do evento não duplica a conta
- [ ] Estorno da compra reflete na conta
- [ ] Compra já paga estornada gera pendência visível, não apaga o pagamento
- [ ] Rotas novas: sessão, permissão, auditoria na mesma unidade de trabalho e testes de permitido, negado e outra organização; contrato regenerado; catálogos de permissão e auditoria atualizados; tela conforme o protótipo, com axe
