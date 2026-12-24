# F4-0305: Núcleo da central de avisos (sino, e-mail, destinatários por perfil)

**What to build:** Módulo `Notificacoes`: aviso por pessoa (tipo, área, gravidade, Ação|Aviso, chave de deduplicação para disparar na transição, link, lida/resolvida), resolução por evento, destinatários pela permissão de agir e escopo, ajuste por perfil (`notificacao:destinatarios-definir`, obrigatórios travados), canais central (SSE) e e-mail sem dado sensível (adaptador Resend por variável de ambiente; sem ela, o de desenvolvimento). Primeiros avisos: conta a pagar vence em N dias, hoje e atrasada (`02f`). Porta `IAvisos` para os outros módulos. Histórias 39, 42 a 46 (decisão 8). ADR novo da central.

**Blocked by:** None (can start immediately)

**Touches:** backend/src/Notificacoes/** (módulo novo), backend/modules.dependencies.json, backend/src/Identidade/Infrastructure/** (adaptador de e-mail Resend atrás de `IEnviadorDeEmail`), backend/src/Financeiro/** (avisos de vencimento), backend/src/Api/**, backend/migrations (nova), frontend/app/src/** (sino na barra, painel Ações/Avisos), frontend/design-system/** se preciso

**Nature:** mixed

**tdd-scope:** required

**Status:** ready-for-agent

- [ ] Vencimento dispara uma vez por transição; pagar a conta resolve a Ação para todos
- [ ] Quem não pode pagar não recebe a Ação
- [ ] E-mail sem valor nem nome de cliente (teste do corpo)
- [ ] Sino com contador, abas, marcar lida; axe sem violação; visual pelo protótipo
- [ ] Aviso de outra organização nunca aparece; RLS nas tabelas
- [ ] Produção: precisa da chave do Resend (ação do dono); testes usam o adaptador de desenvolvimento
