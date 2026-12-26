# F4-0326: Ciclo do item e quadro da cozinha na web

**What to build:** Máquina de estados pura (etapas completa ou curta); rotas de transição por pedido e por item (Começar, Pronto, Entregue, Voltar) com id de ação do cliente, etapa de origem esperada (409 com a etapa atual), trava `FOR UPDATE`, transições append-only e auditoria. Permissões `cozinha:marcar-preparo`, `cozinha:marcar-pronto`, `cozinha:marcar-entregue` (decisão 3). Front `/gestao/cozinha`: quadro Novos, Em preparo, Prontos para servir, filtro de praça com contagem, atrasados por borda e palavra, estados "unidade sem fila" e "escolha uma unidade", atualização pelo fluxo. Histórias 24 a 33, 52, 54, 57, 58.

**Blocked by:** F4-0325

**Touches:** backend/src/Cozinha/** (máquina de estados, transições), backend/src/Api/**, backend/migrations (nova), backend/src/Permissoes/**, frontend/app/src/features/cozinha/** (novo), frontend/app/src/router.tsx, menu, frontend/packages/api-client

**Nature:** mixed

**tdd-scope:** required

**Migrações reservadas:** 0730..0739

**Status:** done

- [x] Máquina de estados (FsCheck: nenhuma sequência válida sai das etapas; Voltar inverte Avançar)
- [x] Dois toques simultâneos: um vence, o outro recebe 409; repetir o id da ação não repete o efeito
- [x] Permitido, negado por etapa, outra organização; transições auditadas
- [x] Área `cozinha` em `CatalogoDeFuncionalidades` e ícone próprio no menu
- [x] Quadro com axe limpo; e2e garçom envia rodada → aparece → Começar → Pronto → Entregue

**Fechamento:**
- A tela de praças e opções (F4-0324) passou a se chamar "Praças e preparo" no menu, para "Cozinha e bar" ser só o quadro, como no protótipo.
- "Escolha uma unidade" (história 58) não precisou de estado próprio: o app sempre trabalha com uma unidade ativa.
- Tocar num item avança só ele quando o pedido tem mais de um; "Entregue" e o toque num item oferecem Desfazer por 8 segundos. A entrega pode ser desfeita no servidor por até 5 minutos.
- O item cancelado aparece riscado; o botão Ciente é do F4-0332. Até lá o pedido com item cancelado não sai do quadro.
- No celular a tela abre pelo endereço, mas ainda não está no Mais (F4-0328).
