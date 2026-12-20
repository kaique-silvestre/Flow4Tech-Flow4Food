# F4-0279: Administradores delegados e perfis da plataforma

**What to build:** Tela de administradores: criar com perfil de fábrica e escopo por organização, ver último login e IP, desativar (encerra sessões), matriz de permissões por perfil com marcas A e L; reautenticação por senha antes de mudar administradores; super admin único e protegido. Histórias 7 a 10.

**Blocked by:** F4-0275

**Touches:** backend/src/Plataforma/**, backend/src/Api/**, frontend/control/src/features/administradores/**

**Nature:** mixed

**Status:** ready-for-agent

- [ ] Administrador criado entra com credencial temporária e só vê o que o perfil permite
- [ ] Desativar encerra as sessões dele na próxima chamada
- [ ] Mudança sem reautenticação recente é recusada
- [ ] Ninguém remove nem rebaixa o super admin; "Novo administrador" não oferece o perfil super admin
