# F4-0234: Camadas do sistema no calendário e lembretes

**What to build:** Camadas somente leitura de vencimentos de contas a pagar e entregas de compras agendadas com atalho para a origem, arrastar só para eventos próprios e lembrete pelo canal de avisos existente. Histórias 59, 60, 62 e 63.

**Blocked by:** F4-0224, F4-0233

**Touches:** backend/src/Calendario/**, frontend/app/src/features/agenda/**

**Nature:** mixed

**tdd-scope:** required (seam: rota HTTP autenticada contra PostgreSQL real; regras puras em unitário)

**Status:** done

- [ ] Camada de vencimentos some sem `conta-pagar:ver` e a de entregas some sem `fornecedor:ver` (não existe `financeiro:ver` nem permissão de leitura `compra:*`; `fornecedor:ver` cobre fornecedores e compras)
- [ ] Item do sistema não é reagendável no calendário
- [ ] Lembrete chega uma vez
- [ ] Rotas novas: sessão, permissão, auditoria na mesma unidade de trabalho e testes de permitido, negado e outra organização; contrato regenerado; catálogos de permissão e auditoria atualizados; tela conforme o protótipo, com axe
