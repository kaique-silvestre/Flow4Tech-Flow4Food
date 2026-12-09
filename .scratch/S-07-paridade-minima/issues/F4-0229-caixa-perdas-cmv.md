# F4-0229: Caixa, perdas, cortesias e CMV por produto

**What to build:** Relatório de fechamento de caixa (esperado, informado, diferença por turno e operador), perdas e cortesias com motivo e responsável, e CMV por produto; CMV, lucro e margem ficam ocultos sem `relatorio:ver_custos`. Histórias 3, 5, 6 e 14.

**Blocked by:** F4-0227

**Touches:** backend/src/Relatorios/**, frontend/app/src/features/relatorios/**

**Nature:** mixed

**tdd-scope:** required (seam: rota HTTP autenticada contra PostgreSQL real; regras puras em unitário)

**Status:** done

- [ ] Diferença de caixa confere com o fechamento original
- [ ] CMV usa o custo congelado na venda
- [ ] Sem permissão de custos a resposta não contém custo (verificado na resposta HTTP)
- [ ] Rotas novas: sessão, permissão, auditoria na mesma unidade de trabalho e testes de permitido, negado e outra organização; contrato regenerado; catálogos de permissão e auditoria atualizados; tela conforme o protótipo, com axe

Nota: as rotas de leitura de relatório não gravam auditoria (consistente com F4-0227); só `relatorio:reconstruir` audita.
