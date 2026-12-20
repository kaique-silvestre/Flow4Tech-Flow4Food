# F4-0275: Entrada da Control Tower

**What to build:** Administrador da plataforma com identidade própria: o primeiro super admin nasce pelo console (`operar criar-super-admin`), entra em `/control` com login próprio (realm `control`, sessão curta com renovação, 5 tentativas, recusa fora da lista de IP, aviso de login), vê a barra com Produção e IP, o menu filtrado pelas 35 permissões da plataforma (perfis de fábrica de `02d` §4) e a tela "Seu perfil não vê esta tela". Inclui o módulo `Plataforma`, o papel de banco da plataforma, a trilha de auditoria da plataforma (escrita; a tela é F4-0276) e o front `control` com build, cabeçalhos e orçamento. Histórias 1 a 6, 9 e 12.

**Blocked by:** None (can start immediately)

**Touches:** backend/src/Plataforma/** (novo), backend/src/Identidade/** (realm control), backend/src/Infrastructure/Data/** (papel), backend/src/Infrastructure/Migrator/**, backend/src/Api/**, backend/migrations/0350_*, backend/modules.dependencies.json, backend/tests/**, frontend/control/**, pnpm-workspace, knip/dependency-cruiser, docs/agents/plataforma.md (novo)

**Nature:** mixed

**Status:** ready-for-agent

- [ ] Super admin criado pelo console entra em `/control` e recebe token do realm control
- [ ] Token do app é recusado em `/control` e token control é recusado no app
- [ ] Login fora da lista de IP e a sexta tentativa errada são recusados com a mesma resposta genérica
- [ ] Credencial da aplicação do app não lê nem grava as tabelas da plataforma
- [ ] Todo ato de administrador grava a trilha da plataforma encadeada na mesma unidade de trabalho
- [ ] Front `control` faz login, mostra barra e menu filtrado; rota sem permissão mostra a permissão que falta
