# F4-0250: Console de operação

**What to build:** Comandos de operador no servidor: criar organização com unidade e dono (credencial temporária), revogar sessões (usuário, organização, todos), suspender e reativar organização. Sem rota nem tela. Histórias 15, 16, 27 e 28.

**Blocked by:** None (can start immediately)

**Touches:** backend/src/Organizacao/**, backend/src/Identidade/**, backend/src/Infrastructure/** (console novo), backend/src/Api/**, backend/migrations/0270_*, backend/*.catalog.txt, Dockerfile, docs/runbooks/**, backend/tests/**

**Nature:** objective

**tdd-scope:** required (seam: rota HTTP autenticada ou linha de comando contra PostgreSQL real; regras puras em unitário)

**Status:** ready-for-agent

- [ ] Organização criada permite o primeiro login do dono, com troca obrigatória da credencial
- [ ] Repetir a criação não duplica nada
- [ ] Sessão revogada é recusada na chamada seguinte
- [ ] Organização suspensa é recusada no servidor em toda requisição, login e renovação, sem perder dados; reativar restaura
- [ ] Cada comando grava auditoria com o operador; nenhum segredo em log
- [ ] Credencial da aplicação web não ganha privilégio novo
