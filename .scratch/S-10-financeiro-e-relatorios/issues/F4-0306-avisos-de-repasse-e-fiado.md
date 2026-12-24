# F4-0306: Avisos de repasse atrasado, fiado vencido e conta paga ou recebida

**What to build:** Rotina diária e eventos geram, pela porta `IAvisos`: repasse de operadora atrasado (previsto e não baixado), fiado vencido, conta paga ou recebida (Aviso a quem registrou). Baixa ou quitação resolve a Ação. Histórias 40 e 41.

**Blocked by:** F4-0305, F4-0302

**Touches:** backend/src/Financeiro/Application/** (rotina dos avisos), backend/src/Notificacoes/** (tipos novos)

**Nature:** objective

**tdd-scope:** required

**Status:** ready-for-agent

- [ ] Cada aviso dispara uma vez na transição e some quando resolvido
- [ ] Destinatários pela permissão (`conta-receber:baixar`, `fiado:receber`)
- [ ] Rotina idempotente (rodar duas vezes não duplica)
