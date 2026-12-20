# 025. Base de leitura dos relatórios

- Status: proposed
- Date: 2026-12-09

## Context
Os relatórios do dono (vendas do dia, histórico de comandas, depois DRE e CMV) não podem disputar tabelas com o salão nem mudar depois que o dia passou. Os números precisam ser reconstruíveis, porque nada é fonte de verdade fora das tabelas operacionais e do outbox.

## Decision
- **Módulo `Relatorios`** (depende só de `Comandas` e `Pagamentos`, pelos eventos): pré-agregados por dia e unidade em `relatorio_vendas_dia`, `relatorio_pagamentos` e `relatorio_comandas` (migração 0227), sob RLS, sem chave estrangeira para tabelas operacionais. As consultas leem só essas tabelas, em transação somente leitura com limite de 15 s.
- **Alimentação**: consumidores do outbox (`comanda.aberta|fechada|cancelada`, `pagamento.registrado|estornado`), com caixa de entrada por evento. Todo evento cai no dia operacional da unidade **em que ocorreu**: o estorno de um pagamento de ontem é número de hoje e o dia passado nunca muda.
- **Reconstrução** (`POST /relatorios/reconstruir`, `relatorio:reconstruir`, auditada): sob trava consultiva exclusiva da organização (os consumidores pegam a mesma trava compartilhada, antes da marca na caixa de entrada, para não haver impasse), apaga as três tabelas e reaplica `outbox_eventos` na ordem em que ocorreram, marcando cada evento como consumido.
- **Estorno sem o pagamento**: na entrega ao vivo é erro e o evento é reentregue (o pagamento pode estar a caminho); na reconstrução todos os eventos já existem, então é órfão: é ignorado, registrado no log técnico (`relatorios.evento-orfao-ignorado`) e contado em `Ignorados` na resposta e na auditoria, sem abortar a reconstrução.
- **Operador**: nas vendas é quem registrou o pagamento ou o estorno; no histórico, o garçom ou quem fechou/cancelou.

- **Caixa, perdas, cortesias e CMV (F4-0229, migração 0229)**: mais quatro tabelas na mesma base (`relatorio_turnos_caixa`, `relatorio_cortesias`, `relatorio_perdas`, `relatorio_itens_vendidos`), alimentadas por `caixa.*`, `comanda.item-cortesia|brinde|cancelado`, `estoque.movimentado` (só `saida-perda` e o estorno dela; a reconstrução filtra os outros em SQL) e `comanda.itens-vendidos`, evento novo publicado no fechamento com o custo congelado no lançamento. Arestas novas `Relatorios -> Caixa|Estoque` (contratos de Application). Custo é dado sensível: `relatorio:ver-custos` decide no servidor se custo, margem, CMV e valor da perda saem.

- **Histórico do sistema antigo (F4-0254, migração 0290)**: os totais por dia importados ficam em `relatorio_legado_dias` e `relatorio_legado_linhas`, fora das tabelas que a reconstrução apaga e reaplica, e nunca viram comanda, pagamento, evento de venda nem auditoria de venda. Os relatórios de vendas que cobrem o período os incluem e dizem a origem (`Origem`); os que o resumo antigo não alimenta (caixa, CMV, DRE, pico, histórico de comandas, perdas, dashboard) dizem que o período está incompleto. Um dia importado que também tem venda nova conta só a nova (`dia-em-conflito`), nunca a soma dos dois.

## Consequences
- F4-0229 limite conhecido: eventos antigos não têm `Tipo` em `estoque.movimentado` nem existe `comanda.itens-vendidos` para comandas fechadas antes deste ticket, então a reconstrução NÃO preenche perdas nem CMV do passado (só caixa e cortesias, que já tinham evento). Nota para a importação do legado (F4-0238) e a Fase 5.
- Um relatório pesado não bloqueia o salão; o custo é um atraso de poucos segundos entre o evento e o número.
- **Limite conhecido**: a reconstrução recalcula o dia de cada evento com a agenda atual da unidade (fuso e virada do dia operacional). Se a virada mudou depois, eventos próximos dela podem trocar de dia e um dia fechado pode divergir do que foi visto na época. Aceito até haver pedido de dono; a saída seria gravar o dia no próprio evento.
- Reconstruir bloqueia os consumidores da organização enquanto roda e relê todo o outbox.
- Filtros por categoria e unidade escolhida ficam para tickets seguintes (ver F4-0227).

## Alternatives considered
- Consultar as tabelas operacionais com índices: disputa travas com o salão e o dia passado mudaria com correções.
- Gravar o dia no evento: mudaria contratos de outros módulos neste ticket.
- Abortar a reconstrução em evento órfão: um dado ruim impediria todo o relatório.
