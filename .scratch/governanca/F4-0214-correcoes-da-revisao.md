# F4-0214: Correções da revisão independente (F4-0188 a F4-0197, F4-0211)

**Status:** done

- [x] `GET /comandas` e `/comandas/central` não dão 500 se uma rodada for desfeita durante a leitura
- [x] Insumo com nome ou código de barras repetido por concorrência responde 409, não 500
- [x] `GET /sessao/permissoes` não grava (a unidade de trabalho é desfeita)
- [x] Ativar insumo sem o campo `ativo` responde 400
- [x] Resposta do PUT de opções devolve só grupos ativos
- [x] "Liberar" permissão extra confirma quando substitui um bloqueio ou um limite, ou quando a permissão aceita limite, e a lista mostra os limites
- [x] Renomear e desativar categoria usam a versão atual depois de um 409
- [x] Trocar de aba no produto não perde opções marcadas e não salvas
- [x] Falha ao carregar o catálogo mostra erro; falha no meio de "deslogar de tudo" atualiza a lista de sessões
- [x] `CLAUDE.md` cita o módulo Estoque
