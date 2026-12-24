# F4-0310: Calendário: visibilidade, convites com confirmação e arrastar para reagendar

**What to build:** Item ganha visibilidade pessoal|unidade|organização; itens de outros só com `calendario:ver-de-outros`; responsáveis com confirmação opcional (aceito|recusado|sem resposta); arrastar evento próprio reagenda pela edição existente com escopo (série, esta, esta e as seguintes); item do sistema não arrasta. Permissões novas `calendario:ver-de-outros`, `calendario:compartilhar`. Histórias 63 a 65.

**Blocked by:** None (can start immediately)

**Touches:** backend/src/Calendario/**, backend/src/Api/CalendarioEndpoints*, backend/migrations (nova), frontend/app/src/features/agenda/**

**Nature:** mixed

**tdd-scope:** required

**Status:** ready-for-agent

- [ ] Item pessoal de outra pessoa nunca sai do servidor sem a permissão
- [ ] Confirmar presença só pelo próprio responsável; auditado
- [ ] Arrastar com os três escopos conferido na recorrência
- [ ] axe e visual pelo protótipo (`#screen=calendario`)
