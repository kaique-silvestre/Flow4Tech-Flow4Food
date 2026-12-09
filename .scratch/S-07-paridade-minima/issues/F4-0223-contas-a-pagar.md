# F4-0223: Contas a pagar

**What to build:** O financeiro cria conta avulsa com categoria e anexo, parcela, define recorrência mensal, paga total ou parcial com método e data, estorna pagamento e cancela com motivo; lista por situação e vencimento com totais. Nasce o módulo Financeiro. Histórias 31 a 35, 38 e 39.

**Blocked by:** None (can start immediately)

**Touches:** backend/src/Financeiro/**, backend/migrations/**, backend/modules.dependencies.json, frontend/app/src/features/financeiro/**, docs/adr/**

**Nature:** mixed

**tdd-scope:** required (seam: rota HTTP autenticada contra PostgreSQL real; regras puras em unitário)

**Status:** ready-for-agent

- [ ] Soma das parcelas é igual ao total (teste de propriedade); pagamento duplo simultâneo grava um só; limite cumulativo respeitado
- [ ] Pagamento nunca apagado, só estornado; cancelar exige motivo
- [ ] Quem edita não paga sem `conta_pagar:pagar`
- [ ] Rotas novas: sessão, permissão, auditoria na mesma unidade de trabalho e testes de permitido, negado e outra organização; contrato regenerado; catálogos de permissão e auditoria atualizados; tela conforme o protótipo, com axe
