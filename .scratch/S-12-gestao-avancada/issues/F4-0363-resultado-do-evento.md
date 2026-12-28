# F4-0363: Resultado do evento

**What to build:** Depois do evento, a aba mostra em uma frase se valeu ("Sobrou R$ 3.240") e abre em vendas, couvert, custo do que foi vendido e custos do evento, previsto contra real. Conta o que foi lançado durante o evento, mesmo depois da meia-noite. Fica provisório até as comandas fecharem e depois é congelado. Histórias 33, 34, 38.

**Blocked by:** F4-0361

**Touches:** backend/src/Relatorios/**, backend/src/Comandas/** (contrato de leitura), backend/src/Calendario/** (contrato), backend/modules.dependencies.json (Relatorios -> Calendario), backend/src/Api/**, frontend/packages/api-client, backend/migrations, frontend/app/src/features/agenda/**

**Nature:** mixed

**tdd-scope:** required

**Migrações reservadas:** 0900..0909

**Status:** ready-for-agent

- [ ] Janela no fuso da unidade, atravessando a meia-noite, em regra pura com FsCheck
- [ ] Desconto rateado; cancelados, taxa de serviço e gorjeta fora; couvert separado sem somar duas vezes
- [ ] Mês arquivado continua mostrando o resultado congelado; recalcular só com o mês quente
- [ ] Eventos na mesma hora mostram o aviso
- [ ] ADR-041; permitido, negado, outra organização; imagens para o dono ver
- [ ] O calendário aceita fim no dia seguinte para o tipo evento (hoje regra, CHECK da migração 0233, tela e iCal exigem fim maior que início no mesmo dia; achado do F4-0361), e a janela que vira o dia soma certo
