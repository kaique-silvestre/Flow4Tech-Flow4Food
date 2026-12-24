# F4-0328: Cozinha e bar no celular

**What to build:** Mais › Telas › Cozinha e bar com selo de pedidos; chips de praça, abas Novos, Em preparo, Prontos com contagem, cartões grandes com botão de largura total, Ciente; perfil sem `comanda:ver` e com `cozinha:ver-fila` abre direto na fila (U7c). Ações pela fila do PWA com id do cliente (ADR-015). Histórias 61 a 64.

**Blocked by:** F4-0326

**Touches:** frontend/app/src/features/mais/**, frontend/app/src/features/cozinha/** (visão celular), frontend/app/src/features/fila/** (tipos de ação novos)

**Nature:** subjective

**tdd-scope:** required

**Migrações reservadas:** 0750..0759

**Status:** ready-for-agent

- [ ] Tela igual a `#m=mobile&tab=more&sub=kds`
- [ ] Ação repetida pela fila do PWA não repete o efeito
- [ ] Perfil Cozinha e bar abre na fila; axe limpo
