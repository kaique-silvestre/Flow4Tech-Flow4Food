# F4-0286: Ciclo da assinatura e telas informativas

**What to build:** Máquina de estados (em teste, ativa com tolerância, suspensa leitura/total, bloqueada, encerrada), ações com motivo e limites [L], agendamentos e rotinas (fim do teste, fim da tolerância, cancelamento), acesso derivado (total, leitura, nenhum) decidido no servidor a cada requisição do app, telas informativas no app e aviso ao dono. **Decisão 2 da spec aprovada em 2026-12-20** (adotada a recomendação: tabela de F12 com os padrões propostos). Histórias 29 a 42.

**Blocked by:** F4-0285, F4-0280; decisão (aprovada: recomendação, 2026-12-20) 2 do dono

**Touches:** backend/src/Plataforma/**, backend/src/Identidade/Application/** (sessão), backend/migrations/0400_*, backend/src/Api/**, frontend/control/src/features/organizacoes/assinatura/**, frontend/app/src/features/sessao/**

**Nature:** mixed

**Status:** ready-for-agent

- [ ] Toda transição fora da tabela é recusada (propriedade FsCheck)
- [ ] Cada estado bloqueia e libera no app conforme a tabela, decidido no servidor (teste por estado)
- [ ] Só leitura permite GET e exportação e recusa escrita
- [ ] Rotinas aplicam fim do teste e da tolerância no instante certo e repetidas não duplicam
- [ ] Bloqueada só o super admin libera
- [ ] Toda mudança grava histórico, as duas auditorias e avisa o dono
