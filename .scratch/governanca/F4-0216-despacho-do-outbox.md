# F4-0216: Despacho e varredura do outbox no host

**Status:** done

Origem: F4-0157, achado 3 (eventos pendentes para sempre). ADR-003. Sem mudança de esquema.

- [x] A API registra `OutboxDispatcher`, `OutboxSweeper` e um worker Quartz (`Flow4Tech__Outbox__IntervaloSegundos`, 15; 0 desliga)
- [x] Credencial da aplicação, um contexto de organização por vez (`OutboxWorkerIntegrationTests`, duas organizações)
- [x] Passivo antigo é drenado na primeira varredura, na ordem do registro de pendências
- [x] Linhas só são marcadas; o fluxo SSE continua entregando evento já marcado
- [x] Evento estacionado gera uma linha de erro `outbox.event-parked`; reprocesso manual em `docs/agents/dados-e-tenant.md`

Passivo e idempotência: os únicos consumidores são os quatro alertas de segurança, todos `IdempotentConsumer`. O único remetente de e-mail registrado hoje é o de desenvolvimento (memória e log), então o passivo não envia nada a ninguém. O e-mail é efeito externo: repetido se o commit falhar depois do envio.

Não feito (itens do ADR-003 fora deste ticket): retenção de 30 dias (precisa decidir como achar organizações sem pendência); adaptador Quartz de `IBackgroundJobs` (ninguém enfileira); métrica ou alerta além do log.
