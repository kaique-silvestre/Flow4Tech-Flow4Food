# F4-0214: Correções da revisão independente (F4-0188 a F4-0197, F4-0211)

**Status:** ready-for-agent

- [ ] `GET /comandas` e `/comandas/central` não dão 500 se uma rodada for desfeita durante a leitura
- [ ] Insumo com nome ou código de barras repetido por concorrência responde 409, não 500
- [ ] `GET /sessao/permissoes` não grava (a unidade de trabalho é desfeita)
- [ ] Ativar insumo sem o campo `ativo` responde 400
- [ ] Resposta do PUT de opções devolve só grupos ativos
- [ ] "Liberar" permissão extra confirma quando substitui um bloqueio ou um limite, ou quando a permissão aceita limite, e a lista mostra os limites
- [ ] Renomear e desativar categoria usam a versão atual depois de um 409
- [ ] Trocar de aba no produto não perde opções marcadas e não salvas
- [ ] Falha ao carregar o catálogo mostra erro; falha no meio de "deslogar de tudo" atualiza a lista de sessões
- [ ] `CLAUDE.md` cita o módulo Estoque
