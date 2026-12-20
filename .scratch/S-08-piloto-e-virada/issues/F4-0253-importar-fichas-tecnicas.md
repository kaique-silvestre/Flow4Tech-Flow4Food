# F4-0253: Importação de fichas técnicas

**What to build:** Planilha de produto, insumo, quantidade e unidade, no padrão dos importadores existentes (modelo, prévia, confirmação, reenvio sem duplicar), com tela. História 3.

**Blocked by:** None (can start immediately)

**Touches:** backend/src/Estoque/**, backend/src/Compras/**, backend/src/Cardapio/**, backend/src/Api/**, backend/migrations/0280_*, backend/*.catalog.txt, backend/tests/**, frontend/app/src/features/importacao/**, frontend/packages/api-client/**

**Nature:** mixed

**tdd-scope:** required (seam: rota HTTP autenticada ou linha de comando contra PostgreSQL real; regras puras em unitário)

**Status:** ready-for-agent

- [ ] Nada é gravado antes da confirmação; erro mostra linha, coluna e motivo
- [ ] Produto ou insumo inexistente e unidade incompatível são recusados
- [ ] Reenviar a mesma planilha não muda nada
- [ ] Venda após a importação baixa o estoque e calcula o CMV pela ficha
- [ ] Rotas novas: sessão, permissão, auditoria na mesma unidade de trabalho e testes de permitido, negado e outra organização; contrato regenerado; catálogos de permissão e auditoria atualizados; tela no padrão das importações existentes, com axe
