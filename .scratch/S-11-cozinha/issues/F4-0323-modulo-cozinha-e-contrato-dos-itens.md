# F4-0323: Módulo Cozinha e contrato de leitura dos itens da rodada (prefactor)

**What to build:** Cria o módulo `Cozinha` (Domain, Application, Infrastructure, Interface) registrado na API e nos testes de arquitetura, com as arestas `Cozinha -> Comandas, Cardapio, Notificacoes` em `modules.dependencies.json`. Em `Comandas`, contrato novo de Application que devolve os itens de uma rodada para preparo (id, produto, nome, quantidade, opções, observação, assento, tipo; número e identificação da comanda, mesa, garçom), sem preço, sob RLS; e o mesmo pela comanda inteira, para achar itens que uma transferência levou para a cópia da rodada. A categoria fica no contrato de `Cardapio`. Nenhum comportamento visível muda.

**Blocked by:** None (can start immediately)

**Touches:** backend/modules.dependencies.json, backend/Flow4Tech.sln, backend/src/Cozinha/** (esqueleto), backend/src/Comandas/Application/** e Infrastructure/** (contrato de leitura), backend/src/Api/** (registro), backend/tests/Architecture/**

**Nature:** objective

**tdd-scope:** required

**Migrações reservadas:** 0700..0709

**Status:** done

- [x] Arquitetura verde com o módulo novo e as arestas declaradas; nenhum ciclo
- [x] Contrato devolve os itens da rodada sem preço; teste contra PostgreSQL real com outra organização sem acesso
- [x] Nenhuma rota, migração aplicada ou comportamento existente muda
