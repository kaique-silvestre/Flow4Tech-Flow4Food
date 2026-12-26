# F4-0326: Ciclo do item e quadro da cozinha na web

**What to build:** Máquina de estados pura (etapas completa ou curta); rotas de transição por pedido e por item (Começar, Pronto, Entregue, Voltar) com id de ação do cliente, etapa de origem esperada (409 com a etapa atual), trava `FOR UPDATE`, transições append-only e auditoria. Permissões `cozinha:marcar-preparo`, `cozinha:marcar-pronto`, `cozinha:marcar-entregue` (decisão 3). Front `/gestao/cozinha`: quadro Novos, Em preparo, Prontos para servir, filtro de praça com contagem, atrasados por borda e palavra, estados "unidade sem fila" e "escolha uma unidade", atualização pelo fluxo. Histórias 24 a 33, 52, 54, 57, 58.

**Blocked by:** F4-0325

**Touches:** backend/src/Cozinha/** (máquina de estados, transições), backend/src/Api/**, backend/migrations (nova), backend/src/Permissoes/**, frontend/app/src/features/cozinha/** (novo), frontend/app/src/router.tsx, menu, frontend/packages/api-client

**Nature:** mixed

**tdd-scope:** required

**Migrações reservadas:** 0730..0739

**Status:** ready-for-agent

- [ ] Máquina de estados (FsCheck: nenhuma sequência válida sai das etapas; Voltar inverte Avançar)
- [ ] Dois toques simultâneos: um vence, o outro recebe 409; repetir o id da ação não repete o efeito
- [ ] Permitido, negado por etapa, outra organização; transições auditadas
- [ ] Área `cozinha` em `CatalogoDeFuncionalidades` e ícone próprio no menu
- [ ] Quadro com axe limpo; e2e garçom envia rodada → aparece → Começar → Pronto → Entregue
