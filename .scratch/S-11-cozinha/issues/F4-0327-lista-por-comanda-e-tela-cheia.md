# F4-0327: Lista por comanda, tela cheia e som de pedido novo

**What to build:** Visão alternativa "lista por comanda" (opção A de `prototipos/cozinha-opcoes.html`: linha com botão que avança a comanda toda, painel para item a item), escolha lembrada no aparelho (decisão 5); modo tela cheia com letra maior para monitor; som curto de pedido novo, desligável no aparelho, respeitando movimento reduzido. Só front sobre as rotas do F4-0326. Histórias 53, 55, 56.

**Blocked by:** F4-0326

**Touches:** frontend/app/src/features/cozinha/**

**Nature:** subjective

**tdd-scope:** required

**Migrações reservadas:** 0740..0749

**Status:** done

- [x] Lista por comanda igual ao protótipo A, por toque
- [x] Tela cheia e som funcionam e são lembrados por aparelho
- [x] axe limpo; testes de componente das duas visões

**Fechamento:**
- No computador os itens abrem ao lado, como no protótipo; no tablet e no celular abrem numa janela, porque o lado não cabe.
- "Tudo pronto" passa por "Em preparo" os pedidos que ainda não tinham começado, então o histórico de etapas fica completo.
- A tela cheia cobre o app e aumenta as letras, e volta assim ao reabrir. O navegador só esconde as próprias barras depois de um toque.
- O navegador só deixa a página tocar som depois do primeiro toque; até lá o botão diz "Toque para ouvir o som".
