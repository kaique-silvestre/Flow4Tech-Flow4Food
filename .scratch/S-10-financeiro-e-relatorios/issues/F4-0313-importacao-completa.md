# F4-0313: Importação completa: entidades novas, mapeamento salvo, modos e execução assíncrona

**What to build:** Entidades novas de F17: fornecedores, mesas, métodos de pagamento personalizados, saldos iniciais de estoque. Mapeamento livre salvo por organização e entidade; modos criar|criar-e-atualizar|só-atualizar pela chave natural; acima de 500 linhas roda em segundo plano com progresso e relatório de erros CSV (aviso pela central quando existir). Permissões `importacao:*` só onde não há permissão própria. Histórias 69 a 73 e 75.

**Blocked by:** F4-0298

**Touches:** motor de importação (novo lugar), backend/src/Compras/** (fornecedores), backend/src/Comandas/** ou Organizacao (mesas), backend/src/Pagamentos/** (métodos), backend/src/Estoque/** (saldos iniciais), backend/src/Api/**, backend/migrations (nova), frontend/app/src/features/importacao/**

**Nature:** mixed

**tdd-scope:** required

**Status:** ready-for-agent

- [ ] Cada entidade nova: prévia, aplicar, desfazer, com chave natural
- [ ] Mapeamento salvo reaparece na próxima importação
- [ ] Importação grande assíncrona com progresso; fechar a tela não perde
- [ ] Fórmula e tipo falso recusados/neutralizados; limites respeitados; outra organização isolada
