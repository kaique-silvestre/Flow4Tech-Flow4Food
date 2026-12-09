# F4-0201: Fornecedores e compra à vista

**What to build:** O comprador cadastra fornecedores e registra uma compra à vista cujo recebimento dá entrada no estoque. Nasce o módulo Compras. Histórias 6 e 31 (à vista).

**Blocked by:** F4-0198

**Touches:** backend/src/Compras/**, backend/migrations/**, frontend/app/src/features/compras/**, backend/modules.dependencies.json

**Nature:** mixed

**Status:** done

- [x] Recebimento gera movimento e atualiza o custo médio na mesma unidade de trabalho
- [x] Evento de compra recebida publicado no outbox
- [x] Preço de compra oculto sem a permissão
- [x] Rotas novas: sessão, permissão, auditoria na mesma unidade de trabalho e testes de permitido, negado e outra organização; contrato regenerado; tela conforme o protótipo, com axe
