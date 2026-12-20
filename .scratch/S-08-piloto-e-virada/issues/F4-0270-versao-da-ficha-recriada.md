# F4-0270: Ficha removida e recriada volta para a versão 1

**What to build:** Quem abriu a ficha técnica de um produto antes de ela ser removida e recriada não consegue gravar por cima da ficha nova sem perceber. Achado da revisão do F4-0253, por leitura do código; falta reproduzir.

`Estoque/Application/GestaoDeFichas.cs` compara a versão lida com a atual, mas remover a ficha apaga a linha e a próxima ficha do mesmo produto nasce na versão 1 de novo. Uma tela aberta na versão 1 antiga passa na checagem e substitui a ficha recriada. O desfazer da importação já não tem o problema: compara também os itens (F4-0253). História 33.

**Blocked by:** F4-0253 (mesmos arquivos)

**Touches:** backend/src/Estoque/**, backend/migrations/**, backend/tests/**, docs/agents/salao.md

**Nature:** objective

**tdd-scope:** required (seam: rota HTTP autenticada contra PostgreSQL real)

**Status:** ready-for-agent

- [ ] Teste que falha antes: ler a versão 1, remover, recriar e gravar com a versão 1 antiga responde conflito e não muda a ficha
- [ ] A edição comum e a criação da primeira ficha seguem iguais
- [ ] A importação de fichas e o desfazer dela seguem passando
