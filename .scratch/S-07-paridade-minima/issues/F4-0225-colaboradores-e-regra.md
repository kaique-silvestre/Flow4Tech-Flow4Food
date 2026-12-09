# F4-0225: Colaboradores e regra de comissão

**What to build:** O gerente cadastra colaboradores com ou sem usuário, vinculados a unidades, desativa sem perder histórico e define a regra de comissão em camadas (percentual, base de cálculo, exceção por garçom). Nasce o módulo Equipe. Histórias 41 a 44.

**Blocked by:** None (can start immediately)

**Touches:** backend/src/Equipe/**, backend/src/Organizacao/** (catálogo de configurações), backend/migrations/**, frontend/app/src/features/equipe/**

**Nature:** mixed

**tdd-scope:** required (seam: rota HTTP autenticada contra PostgreSQL real; regras puras em unitário)

**Status:** ready-for-agent

- [ ] Garçom da comanda referencia o colaborador
- [ ] Regra herda da organização para a unidade e aceita exceção por garçom
- [ ] Permissões `equipe:*` e `comissao:configurar` nos catálogos de permissão e auditoria
- [ ] Rotas novas: sessão, permissão, auditoria na mesma unidade de trabalho e testes de permitido, negado e outra organização; contrato regenerado; catálogos de permissão e auditoria atualizados; tela conforme o protótipo, com axe
