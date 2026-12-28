# F4-0361: Cachê, custos e couvert no evento

**What to build:** O evento do calendário ganha a aba "Financeiro", desligada por padrão: tipo, atração, custos previstos e reais, valor do couvert e o produto do cardápio que o representa. Evento que se repete herda os valores, e uma data pode ter os seus. Quem não tem permissão continua vendo o evento, sem nenhum valor. Histórias 27 a 31, 39, 97, 99.

**Blocked by:** None (can start immediately)

**Touches:** backend/src/Calendario/**, backend/src/Permissoes/**, backend/src/Plataforma/** (área), backend/src/Api/**, frontend/packages/api-client, backend/migrations, frontend/app/src/features/agenda/**

**Nature:** mixed

**tdd-scope:** required

**Migrações reservadas:** 0880..0889

**Status:** ready-for-agent

- [ ] Rotas separadas: a leitura comum do evento, a agenda iCal e os lembretes nunca levam esses valores
- [ ] Mudar uma ocorrência não muda a série; mudar a série não apaga o que foi mudado numa data
- [ ] Só evento com início, fim e unidade; a tela explica o que falta
- [ ] `evento:editar-financeiro` e `evento:ver-resultado`; permitido, negado, outra organização; axe limpo
