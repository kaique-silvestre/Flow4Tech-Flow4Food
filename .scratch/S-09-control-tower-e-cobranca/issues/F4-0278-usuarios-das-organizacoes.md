# F4-0278: Usuários e perfis das organizações

**What to build:** Na ficha da organização: criar e editar usuários, redefinir acesso (credencial temporária nova mostrada uma vez), listar perfis e aplicar modelo de permissão, com a proteção de conta do app valendo. História 22 e 23.

**Blocked by:** F4-0277

**Touches:** backend/src/Plataforma/**, backend/src/Identidade/Application/**, backend/src/Permissoes/Application/**, backend/src/Api/**, frontend/control/src/features/organizacoes/usuarios/**

**Nature:** mixed

**Status:** ready-for-agent

- [ ] Usuário criado pela plataforma entra no app com troca obrigatória
- [ ] Redefinir acesso revoga sessões e emite credencial temporária que expira
- [ ] Rebaixar ou desativar o último dono é recusado
- [ ] Exige `usuario_organizacao:gerenciar`; ato atribuído ao administrador nas duas auditorias
