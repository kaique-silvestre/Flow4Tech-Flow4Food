# F4-0380: Critério de saída e fechamento da Fase 8

**What to build:** Uma simulação de um mês (compras com aumento, eventos semanais, pedidos, orçamento e uso do assistente) confere margem, resultado do evento e gasto contra valores calculados à parte. O lançamento do garçom mantém a meta de tempo. As telas são conferidas juntas quanto à simplicidade. Histórias 97 a 101.

**Blocked by:** F4-0355 a F4-0379

**Touches:** backend/tests/**, backend/tools/Carga, docs/**, .scratch/S-12-gestao-avancada/**

**Nature:** mixed

**tdd-scope:** required

**Migrações reservadas:** 1070..1079

**Status:** done

- [x] Testes `R11_` da simulação passam: `CriterioDeSaidaR11EndpointsTests` (o mês contra valores calculados à parte; arquivar e voltar sem mudar resultado)
- [x] Envio da rodada dentro da meta com os consumidores novos ligados: p95 de 59 ms no pico, meta de 300 (`docs/runbooks/carga-relatorio-2026-12-28.md`; medido antes de F4-0376, F4-0377 e F4-0379)
- [x] Mês com evento e venda arquiva e volta; tabelas novas nos testes de isolamento: o teste de RLS e a varredura `DoisTenants` leem as tabelas do catálogo do banco
- [x] Com tudo desligado, os menus e as telas ficam como antes da fase: `shell/abas.test.ts` e `e2e/agenda-funcionamento.spec.ts`
- [x] Suíte completa e CI verdes no `dev-v2`; guias de uso e `docs/agents` atualizados: https://github.com/kaique-silvestre/Flow4Tech-Flow4Food/actions/runs/52259203150 (ac710516)
- [x] Um mês de operação real registrado como pendência do piloto: ver "Pendências do piloto"

## Pendências do piloto
- Um mês de operação real de uma casa, conferindo margem, resultado do evento e gasto com o caderno do dono. A simulação `R11_` não substitui isso.
- O assistente só foi testado com provedor simulado; falta uma chave real.
- Compartilhar o pedido em PDF só foi testado com o compartilhamento do aparelho simulado no navegador; falta um celular de verdade.
