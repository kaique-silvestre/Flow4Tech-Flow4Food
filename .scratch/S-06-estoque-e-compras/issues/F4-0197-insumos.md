# F4-0197: Insumos

**What to build:** O estoquista cadastra, busca, edita e desativa insumos com unidade base, categoria, embalagens, conversões e código de barras. Nasce o módulo Estoque e o ADR de estoque e custo. Histórias 1 a 5, 44 e 45.

**Blocked by:** None (can start immediately)

**Touches:** backend/src/Estoque/**, backend/migrations/**, frontend/app/src/features/estoque/**, backend/modules.dependencies.json, docs/adr/**

**Nature:** mixed

**Status:** ready-for-agent

- [ ] Conversões vão e voltam sem perda (teste de propriedade), em decimal exato
- [ ] Insumo sem controle de estoque é aceito; desativado mantém o histórico
- [ ] Perfil estoquista de fábrica; custo oculto sem a permissão
- [ ] ADR de estoque e custo escrito
- [ ] Rotas novas: sessão, permissão, auditoria na mesma unidade de trabalho e testes de permitido, negado e outra organização; contrato regenerado; tela conforme o protótipo, com axe
