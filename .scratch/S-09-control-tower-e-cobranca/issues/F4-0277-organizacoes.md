# F4-0277: Organizações e unidades

**What to build:** Lista de organizações (paginada, busca, chips por situação) e ficha em página própria (resumo, unidades, usuários, histórico). Criar organização com unidade e dono reaproveitando `OperacaoDePlataforma` (idempotente), editar dados com motivo, suspender e reativar pela tela, criar unidades em nome da organização e definir limite próprio de unidades; o dono é recusado acima do limite no app. Escopo do administrador aplicado. Histórias 11, 15 a 21 e 24 (exclusão com retenção vira encerrada quando F4-0286 existir; aqui só marca e audita).

**Blocked by:** F4-0275

**Touches:** backend/src/Plataforma/**, backend/src/Organizacao/Application/** (limite de unidades), backend/src/Identidade/Application/** (reuso), backend/src/Api/**, backend/migrations/0360_*, frontend/control/src/features/organizacoes/**

**Nature:** mixed

**Status:** ready-for-agent

- [ ] Criar pela tela duas vezes com a mesma chave não duplica e o dono faz o primeiro login
- [ ] Suspender pela tela recusa o app na próxima requisição; reativar restaura
- [ ] Unidade acima do limite é recusada para o dono e para a plataforma, com a razão
- [ ] Administrador com escopo só vê e só age nas organizações atribuídas (404 nas outras)
- [ ] Cada ato grava a trilha da plataforma e a auditoria da organização
