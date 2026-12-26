# F4-0330: Selo da etapa e contadores no salão

**What to build:** Rota de resumo por comanda (menor etapa entre os itens não terminados) e evento de resumo no fluxo; front: selo no cartão, por item no detalhe e na mesa, ordenação "cozinha primeiro", contagem no menu Cozinha e bar, cartão "Pedidos na cozinha e bar" no Agora do celular e atrasados no painel de atenção, tudo atualizado pelo fluxo. Histórias 45 a 51.

**Blocked by:** F4-0326

**Touches:** backend/src/Cozinha/** (resumo), backend/src/Api/**, frontend/app/src/features/comandas/**, frontend/app/src/features/mesas/**, frontend/app/src/features/mais/**, frontend/app/src/features/dashboard/**, frontend/packages/api-client

**Nature:** mixed

**tdd-scope:** required

**Migrações reservadas:** 0770..0779

**Status:** done

- [x] Selo = menor etapa (FsCheck na regra pura)
- [x] Selo e contadores mudam sem recarregar quando a praça avança
- [x] Sem `cozinha:ver-fila` ou unidade sem fila, nada aparece; axe limpo

## Notas
- O evento de resumo é o `pedido` que o fluxo da cozinha já manda (versão e comanda): a tela lê `/cozinha/resumo` de novo quando fica para trás. Sem migração.
- "Cozinha primeiro" põe os prontos no topo (história 47: "para ver o que está pronto"); o protótipo começava pelos em preparo.
- O app não tem a tela "Agora" do protótipo do celular: o cartão fica no topo de Mais. O item "Cozinha e bar" em Mais é do F4-0328.
