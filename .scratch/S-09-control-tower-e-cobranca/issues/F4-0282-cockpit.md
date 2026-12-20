# F4-0282: Cockpit da plataforma

**What to build:** Visão geral: organizações ativas, em teste acabando em 3 dias, comandas de hoje, gráfico de 14 dias, lista Precisa de atenção (palavra além da cor) e tabela de uso por organização paginada e filtrável, por caminho agregado próprio que não desliga a RLS. Receita e atraso entram quando F4-0287 existir. Histórias 60 e 61.

**Blocked by:** F4-0277

**Touches:** backend/src/Plataforma/**, backend/migrations/0370_*, backend/src/Api/**, frontend/control/src/features/visao-geral/**

**Nature:** mixed

**Status:** ready-for-agent

- [ ] Números batem com as organizações semeadas no teste
- [ ] A credencial da plataforma lê só agregados, nunca linha de organização
- [ ] Exige `plataforma:ver`
