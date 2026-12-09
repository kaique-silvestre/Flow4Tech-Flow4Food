# F4-0236: Resumo do dia

**What to build:** Ao fechar o dia operacional, o resumo (faturamento, ticket, comandas, CMV, caixa, formas de pagamento, estoque crítico) é gerado por job e entregue pela central e por e-mail, comparado com a semana anterior e a média de quatro semanas, sem dado pessoal de cliente. Histórias 28 e 29.

**Blocked by:** F4-0227, F4-0229

**Touches:** backend/src/Relatorios/**, backend/src/Infrastructure/Outbox/** (uso), frontend/app/src/features/central/**

**Nature:** mixed

**tdd-scope:** required (seam: rota HTTP autenticada contra PostgreSQL real; regras puras em unitário)

**Status:** ready-for-agent

- [ ] Gerado uma só vez por dia e unidade, mesmo com o job repetido
- [ ] Destinatários por permissão e preferência
- [ ] Corpo sem dado pessoal de cliente
- [ ] Rotas novas: sessão, permissão, auditoria na mesma unidade de trabalho e testes de permitido, negado e outra organização; contrato regenerado; catálogos de permissão e auditoria atualizados; tela conforme o protótipo, com axe
