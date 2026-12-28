# F4-0375: Limites de uso e consumo

**What to build:** O dono define mensagens por pessoa por dia (50 por padrão) e um teto mensal da casa, e vê o consumo por pessoa e unidade. Aos 80% do teto há aviso; aos 100%, o assistente explica e para até o mês virar ou o teto subir. Histórias 82, 83.

**Blocked by:** F4-0373

**Touches:** backend/src/Assistente/**, backend/src/Notificacoes/**, backend/src/Api/**, frontend/packages/api-client, backend/migrations, frontend/app/src/features/assistente/**

**Nature:** mixed

**tdd-scope:** required

**Migrações reservadas:** 1020..1029

**Status:** ready-for-agent

- [ ] Duas perguntas simultâneas no fim do teto não o ultrapassam pela reserva
- [ ] Falha do provedor devolve a reserva; resposta interrompida conta o que gastou
- [ ] Dia e mês no fuso da organização
- [ ] `ia:configurar-limites` e `ia:ver-consumo`; permitido, negado, outra organização
