# F4-0332: Cancelamento depois de enviado (Ciente) e reenvio à praça

**What to build:** Item cancelado depois de enviado fica riscado com "Cancelado" até Ciente (decisão 6), no quadro, na lista e no celular; Ciente auditado. Papel de cancelamento quando a praça imprime. Reenviar (`cozinha:reenviar-pedido`) reabre o pedido marcado "Reenvio" e gera trabalho "REENVIO"; auditado. Histórias 34, 35, 39, 40.

**Blocked by:** F4-0326, F4-0331

**Touches:** backend/src/Cozinha/**, backend/src/Api/**, backend/migrations (nova, se precisar), backend/src/Permissoes/**, frontend/app/src/features/cozinha/**, frontend/packages/api-client

**Nature:** mixed

**tdd-scope:** required

**Migrações reservadas:** 0790..0799

**Status:** ready-for-agent

- [ ] Cancelamento pelo outbox marca o item; só some depois do Ciente
- [ ] Reenvio gera exatamente um trabalho marcado REENVIO por pedido de reenvio
- [ ] Permitido, negado, outra organização; auditoria na mesma unidade de trabalho
