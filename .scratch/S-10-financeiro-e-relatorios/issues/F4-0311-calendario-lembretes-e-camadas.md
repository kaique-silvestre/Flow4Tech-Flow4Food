# F4-0311: Calendário: lembretes entregues, camadas novas e avisos no calendário

**What to build:** Lembrete empurrado por job para a central e e-mail (idempotente por ocorrência e pessoa, reaproveita `calendario_lembretes`). Camadas novas: contas a receber, promoções, caixa e assinatura, cada uma com permissão (`calendario:ver-recebiveis`, `calendario:ver-promocoes`, ...). Chave por tipo de aviso "mostrar no calendário" (`calendario:configurar-notificacoes`, `calendario:configurar-camadas`). Histórias 60 a 62.

**Blocked by:** F4-0305, F4-0302, F4-0310

**Touches:** backend/src/Calendario/**, backend/src/Notificacoes/** (aviso de evento próximo, chave mostrar no calendário), backend/modules.dependencies.json (Calendario -> Cardapio, Caixa, Pagamentos conforme camadas), backend/src/Api/**, frontend/app/src/features/agenda/**

**Nature:** mixed

**tdd-scope:** required

**Status:** ready-for-agent

- [ ] Lembrete entregue uma vez por ocorrência e pessoa, mesmo sem tela aberta
- [ ] Cada camada só sai com a sua permissão
- [ ] Aviso com data marcado vira marcador; sem data não aparece
- [ ] Sem ciclo de módulos
