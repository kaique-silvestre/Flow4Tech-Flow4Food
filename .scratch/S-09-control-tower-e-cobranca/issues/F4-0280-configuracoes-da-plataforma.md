# F4-0280: Configurações da plataforma e lista de IP

**What to build:** Parâmetros globais versionados (contato de suporte, textos das telas informativas, limites padrão, padrões de assinatura como dados, lista de IP permitidos) com motivo, histórico de versões e barra de alterações não salvas; não deixa remover o próprio IP nem esvaziar a lista. História 62.

**Blocked by:** F4-0275

**Touches:** backend/src/Plataforma/**, backend/src/Api/**, frontend/control/src/features/configuracoes/**

**Nature:** mixed

**Status:** ready-for-agent

- [ ] Salvar exige motivo e cria versão; restaurar versão anterior funciona
- [ ] Remover o próprio IP ou esvaziar a lista é recusado no servidor
- [ ] Mudança na lista vale na requisição seguinte
- [ ] Exige `configuracao_plataforma:editar`
