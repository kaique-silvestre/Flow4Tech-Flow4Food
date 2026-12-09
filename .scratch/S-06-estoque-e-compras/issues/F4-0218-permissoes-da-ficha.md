# F4-0218: Permissões da ficha técnica ausentes na sessão

**What to build:** `GET /sessao/permissoes` devolve `cardapio:ficha-ver`, `cardapio:ficha-editar` e `cardapio:custo-ver`; sem elas o app escondia a aba da ficha e a coluna de custo.

**Blocked by:** F4-0199

**Nature:** objective

**Status:** done

- [x] Teste vermelho antes da correção, verde depois
- [x] Demais permissões que o front usa para esconder ações conferidas: nenhuma outra falta
