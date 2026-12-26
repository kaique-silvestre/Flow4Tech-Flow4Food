# F4-0328: Cozinha e bar no celular

**What to build:** Mais › Telas › Cozinha e bar com selo de pedidos; chips de praça, abas Novos, Em preparo, Prontos com contagem, cartões grandes com botão de largura total, Ciente; perfil sem `comanda:ver` e com `cozinha:ver-fila` abre direto na fila (U7c). Ações pela fila do PWA com id do cliente (ADR-015). Histórias 61 a 64.

**Blocked by:** F4-0326

**Touches:** frontend/app/src/features/mais/**, frontend/app/src/features/cozinha/** (visão celular), frontend/app/src/features/fila/** (tipos de ação novos)

**Nature:** subjective

**tdd-scope:** required

**Migrações reservadas:** 0750..0759

**Status:** done

- [x] Tela igual a `#m=mobile&tab=more&sub=kds`
- [x] Ação repetida pela fila do PWA não repete o efeito
- [x] Perfil Cozinha e bar abre na fila; axe limpo

**Fechamento:**
- O botão Ciente não entrou: a rota dele é do F4-0332, que o põe no quadro, na lista e no celular. Até lá o item cancelado aparece riscado.
- A tela abre em "Novos" (o protótipo abre em "Em preparo"), porque é a única aba de trabalho que existe também nas etapas curtas.
- "Por comanda" e "Tela cheia" ficam só no tablet e no computador; o botão do som continua no celular.
- Sem conexão, o passo aparece feito na hora e espera na fila de ações, com o mesmo id: a cozinha segue marcando e nada se repete. Recusa do servidor aparece na fila de ações, com o motivo.
- O cartão "Pedidos na cozinha e bar" do Agora é do F4-0330; aqui entrou só o selo da linha em Mais.
