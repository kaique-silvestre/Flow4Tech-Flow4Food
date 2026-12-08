# F4-0206: Inventário

**What to build:** Contagem às cegas pelo celular, comparação com o saldo e ajuste após aprovação. Histórias 38 e 39.

**Blocked by:** F4-0198

**Touches:** backend/src/Estoque/**, backend/migrations/**, frontend/app/src/features/estoque/**

**Nature:** mixed

**Status:** ready-for-agent

- [ ] Quem contou não aprova a própria contagem (salvo a configuração de autoaprovação)
- [ ] Ajuste respeita o limite de valor e considera movimentos feitos durante a contagem
- [ ] Rotas novas: sessão, permissão, auditoria na mesma unidade de trabalho e testes de permitido, negado e outra organização; contrato regenerado; tela conforme o protótipo, com axe
