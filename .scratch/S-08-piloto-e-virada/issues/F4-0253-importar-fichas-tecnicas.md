# F4-0253: Importação de fichas técnicas

**What to build:** Planilha de produto, insumo, quantidade e unidade, no padrão dos importadores existentes (modelo, prévia, confirmação, reenvio sem duplicar), com tela. História 3.

**Blocked by:** None (can start immediately)

**Touches:** backend/src/Estoque/**, backend/src/Compras/**, backend/src/Cardapio/**, backend/src/Api/**, backend/migrations/0280_*, backend/*.catalog.txt, backend/tests/**, frontend/app/src/features/importacao/**, frontend/packages/api-client/**

**Nature:** mixed

**tdd-scope:** required (seam: rota HTTP autenticada ou linha de comando contra PostgreSQL real; regras puras em unitário)

**Status:** done (falta só a medição oficial do tempo de trava, com a máquina parada; nas rodadas com a máquina cheia ficou sempre abaixo de 1 s)

- [x] Nada é gravado antes da confirmação; erro mostra linha, coluna e motivo
- [x] Produto ou insumo inexistente e unidade incompatível são recusados
- [x] Reenviar a mesma planilha não muda nada
- [x] Venda após a importação baixa o estoque e calcula o CMV pela ficha
- [x] Rotas novas: sessão, permissão, auditoria na mesma unidade de trabalho e testes de permitido, negado e outra organização; contrato regenerado; catálogos de permissão e auditoria atualizados; tela no padrão das importações existentes, com axe
