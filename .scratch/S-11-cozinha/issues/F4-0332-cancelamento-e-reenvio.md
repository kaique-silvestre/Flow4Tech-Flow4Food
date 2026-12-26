# F4-0332: Cancelamento depois de enviado (Ciente) e reenvio à praça

**What to build:** Item cancelado depois de enviado fica riscado com "Cancelado" até Ciente (decisão 6), no quadro, na lista e no celular; Ciente auditado. Papel de cancelamento quando a praça imprime. Reenviar (`cozinha:reenviar-pedido`) reabre o pedido marcado "Reenvio" e gera trabalho "REENVIO"; auditado. Histórias 34, 35, 39, 40.

**Blocked by:** F4-0326, F4-0331

**Touches:** backend/src/Cozinha/**, backend/src/Api/**, backend/migrations (nova, se precisar), backend/src/Permissoes/**, frontend/app/src/features/cozinha/**, frontend/packages/api-client

**Nature:** mixed

**tdd-scope:** required

**Migrações reservadas:** 0790..0799

**Status:** done

- [x] Cancelamento pelo outbox marca o item; só some depois do Ciente
- [x] Reenvio gera exatamente um trabalho marcado REENVIO por pedido de reenvio
- [x] Permitido, negado, outra organização; auditoria na mesma unidade de trabalho

## Fechamento (2026-12-26)
- Ciente e Reenviar no quadro, na lista por comanda e no celular; migração 0790 (`reenviado_em` e `reenvios_de_preparo`, append-only).
- Papel no modo manual: "REENVIO" e "CANCELADO" só saem na impressora que já recebeu o pedido. No automático saem em toda impressora da praça.
- "REENVIO" não repete item pronto ou entregue. Rodada desfeita antes de começar some da tela, mas quem usa papel recebe "CANCELADO".
- Garçom e Caixa têm `cozinha:reenviar-pedido`; o botão fica na tela da cozinha, que pede `cozinha:ver-fila` (o Caixa modelo não tem). Botão na comanda fica para outro ticket, se fizer falta.
