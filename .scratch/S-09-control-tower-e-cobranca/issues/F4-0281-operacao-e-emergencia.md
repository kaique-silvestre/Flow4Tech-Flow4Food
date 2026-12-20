# F4-0281: Painel de operação e botões de emergência

**What to build:** Tela Operação: filas do outbox (pendentes, falhas), rotinas e verificação de auditoria com situação em palavra; zona de Emergência (só `seguranca:emergencia`): revogar sessões de uma organização, de um usuário, de todos e de todos os administradores, suspender organização agora, desligar toda impersonação (chave lida por F4-0288), roteiro de rotação de segredos; cada botão pede CONFIRMAR e motivo. Histórias 63 a 65.

**Blocked by:** F4-0277

**Touches:** backend/src/Plataforma/**, backend/src/Infrastructure/Outbox/** (leitura), backend/src/Api/**, frontend/control/src/features/operacao/**

**Nature:** mixed

**Status:** ready-for-agent

- [ ] Cada botão exercitado em teste: a sessão afetada é recusada na chamada seguinte
- [ ] Sem CONFIRMAR ou sem motivo, recusa
- [ ] Painel mostra pendência e falha do outbox criadas no teste
- [ ] Só o super admin vê a zona de emergência
