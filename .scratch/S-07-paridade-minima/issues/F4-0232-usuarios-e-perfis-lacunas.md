# F4-0232: Usuários e perfis: lacunas contra o sistema antigo

**What to build:** Perfis padrão prontos, perfil com usuários não excluível nem desativável, último acesso e dispositivo, modelos que travam a edição, e distribuição explícita das permissões novas aos perfis existentes pelo dono. Histórias 64 a 69.

**Blocked by:** None (can start immediately)

**Touches:** backend/src/Permissoes/**, backend/src/Identidade/**, backend/migrations/**, frontend/app/src/features/usuarios/**

**Nature:** mixed

**tdd-scope:** required (seam: rota HTTP autenticada contra PostgreSQL real; regras puras em unitário)

**Status:** ready-for-agent

- [ ] Perfil com usuários recusa exclusão e desativação
- [ ] Usuário não altera as próprias permissões (HTTP)
- [ ] Distribuição de permissão nova nunca é automática e é auditada
- [ ] Rotas novas: sessão, permissão, auditoria na mesma unidade de trabalho e testes de permitido, negado e outra organização; contrato regenerado; catálogos de permissão e auditoria atualizados; tela conforme o protótipo, com axe
