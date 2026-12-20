# F4-0264: Excluir perfil usado em convite responde 500

**What to build:** Excluir um perfil citado por um convite responde "perfil em uso" (409), como já acontece com perfil atribuído a alguém. Hoje a chave estrangeira do convite estoura e vira erro interno. Não há vazamento entre organizações. Achado do F4-0248, confirmado em código na revisão.

**Blocked by:** F4-0248 (tira a rota da lista de exceções do teste de isolamento)

**Touches:** backend/src/Permissoes/**, backend/tests/**

**Nature:** objective

**tdd-scope:** required (seam: rota HTTP autenticada contra PostgreSQL real)

**Status:** done

- [x] Perfil citado por convite pendente responde 409 e nada muda
- [x] Comportamento definido e testado para convite aceito, revogado ou vencido (não impede a exclusão; o convite fica sem o perfil, migração 0340)
- [x] A tela mostra o motivo em português
