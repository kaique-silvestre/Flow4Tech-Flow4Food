# F4-0356: Margem-alvo e lista do que dá pouco lucro

**What to build:** Aba "Lucro por produto" no Cardápio, desligada por padrão. Abre com uma frase ("4 produtos dão menos lucro do que deveriam") e a lista com custo, preço, margem, alvo e o insumo que mais pesou. O alvo vem do produto, da categoria (subindo ao pai) ou da casa, que é a configuração que já existe. Produtos sem ficha ou com custo incompleto ficam à parte. Tudo por unidade, calculado na leitura. Histórias 1 a 4, 8, 10, 11, 97, 99.

**Blocked by:** None (can start immediately)

**Touches:** backend/src/Estoque/**, backend/src/Permissoes/**, backend/src/Plataforma/** (área), backend/src/Api/**, frontend/packages/api-client, backend/migrations, frontend/app/src/features/cardapio/**

**Nature:** mixed

**tdd-scope:** required

**Migrações reservadas:** 0830..0839

**Status:** ready-for-agent

- [ ] Alvo resolvido por produto > categoria > pai > casa, em regra pura com FsCheck, e a tela diz de onde veio
- [ ] Funciona sem configurar nada, com a margem mínima que a casa já usa
- [ ] Custo incompleto nunca aparece como margem
- [ ] Permissões `margem:ver` e `margem:configurar-alvo` e área `margem` na Control Tower, desligada por padrão: sem ela, a aba e a rota não existem
- [ ] Permitido, negado, outra organização; axe limpo; imagens para o dono ver
